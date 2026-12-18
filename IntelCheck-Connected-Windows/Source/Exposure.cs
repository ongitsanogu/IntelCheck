using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

public class Finding {
    public string Id, Title, Details, Kind, Source, Subject, IncidentName, BreachDate, Summary;
    public string[] DataClasses;
    public bool Done;
    public DateTime Seen, ReviewedAt;
    public List<string> Completed = new List<string>();
}
public class EmailResponse {
    public string[][] breaches;
    public string Error, status, email;
    public BreachDetails[] breach_details;
}
public class BreachDetails {
    public string name, description, breach_date;
    public string[] exposed_data;
}

public partial class Studio {
    const string Xon = "XposedOrNot", HIBP = "Have I Been Pwned", Pwned = "Pwned Passwords";
    const string Local = "Local files", Manual = "Saved notice";
    static string SourceFor(Watch w, Profile p) {
        if (p.Offline || (w.Kind == "Phone" && string.IsNullOrWhiteSpace(p.PhoneKey)))
            return w.Kind == "Password" ? "Local fingerprints" : "Local notices";
        if (w.Kind == "Email") return Xon;
        if (w.Kind == "Password") return Pwned;
        return w.Kind == "Phone" ? "HIBP legacy phone index" : "HIBP service catalog";
    }

    static string Clean(string value, int limit) {
        if (string.IsNullOrWhiteSpace(value)) return null;
        string s = Regex.Replace(value, @"[\s\p{C}]+", " ").Trim();
        return s.Length <= limit ? s : s.Substring(0, limit) + "…";
    }
    static string[] Classes(string[] fields) {
        return (fields ?? new string[0]).Select(v => Clean(v, 120)).Where(v => !string.IsNullOrWhiteSpace(v))
            .Distinct(StringComparer.OrdinalIgnoreCase).Take(64).ToArray();
    }
    static Finding Match(Watch w, string key, string title, string source, string details,
                         string incident = null, string date = null, string[] fields = null, string summary = null) {
        return new Finding {
            Id = w.Id + "|" + key, Kind = w.Kind, Title = title, Source = source, Subject = w.Label,
            Details = details, IncidentName = Clean(incident, 200), BreachDate = Clean(date, 48),
            DataClasses = Classes(fields), Summary = Clean(summary, 1800), Seen = DateTime.UtcNow
        };
    }

    void Hit(Finding finding) {
        var existing = d.Items.FirstOrDefault(x => x.Id == finding.Id);
        if (existing != null) {
            // Enrich older profiles without losing their first-seen date or recovery progress.
            existing.Title = finding.Title;
            existing.Kind = finding.Kind;
            existing.Subject = finding.Subject;
            existing.Source = finding.Source;
            existing.Details = finding.Details;
            existing.IncidentName = finding.IncidentName ?? existing.IncidentName;
            existing.BreachDate = finding.BreachDate ?? existing.BreachDate;
            if (finding.DataClasses.Length > 0) existing.DataClasses = finding.DataClasses;
            existing.Summary = finding.Summary ?? existing.Summary;
            return;
        }
        d.Items.Add(finding);
        if (active != null) active.FindingIds.Add(finding.Id);
    }

    readonly SemaphoreSlim emailGate = new SemaphoreSlim(1, 1);
    DateTime nextEmailRequest;
    async Task<EmailResponse> EmailLookup(string address) {
        await emailGate.WaitAsync();
        try {
            var delay = nextEmailRequest - DateTime.UtcNow;
            if (delay.TotalMilliseconds > 0) await Task.Delay((int)Math.Min(600, Math.Ceiling(delay.TotalMilliseconds)));
            nextEmailRequest = DateTime.UtcNow.AddMilliseconds(600);
            string body;
            try {
                body = await fetch("https://api.xposedornot.com/v1/check-email/" + Uri.EscapeDataString(address) + "?details=true");
            } catch (WebException e) {
                var response = e.Response as HttpWebResponse;
                if (response == null || response.StatusCode != HttpStatusCode.NotFound) throw;
                using (response)
                using (var reader = new StreamReader(response.GetResponseStream())) body = reader.ReadToEnd();
                var missing = json.Deserialize<EmailResponse>(body);
                if (missing == null || !string.Equals(missing.Error, "Not found", StringComparison.OrdinalIgnoreCase)) throw new FormatException();
                return missing;
            }
            var result = json.Deserialize<EmailResponse>(body);
            if (result == null || (result.breaches == null && !string.Equals(result.Error, "Not found", StringComparison.OrdinalIgnoreCase)) ||
                (result.breaches != null && !string.IsNullOrWhiteSpace(result.status) && !string.Equals(result.status,"success",StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrEmpty(result.Error) && result.breaches != null) ||
                (!string.IsNullOrEmpty(result.email) && !string.Equals(result.email, address, StringComparison.OrdinalIgnoreCase)))
                throw new FormatException();
            return result;
        } finally { emailGate.Release(); }
    }

    async Task CheckEmail(Watch w, Action<Finding> record) {
        var data = await EmailLookup(w.Value);
        var groups = data.breaches ?? new string[0][];
        if (groups.Any(g => g == null || g.Any(string.IsNullOrWhiteSpace))) throw new FormatException();
        var names = groups.SelectMany(g => g).Select(m => Clean(m, 200)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        foreach (var name in names) {
            var info = (data.breach_details ?? new BreachDetails[0]).FirstOrDefault(b => b != null && string.Equals(b.name, name, StringComparison.OrdinalIgnoreCase));
            record(Match(w, name, name + " · email address found", Xon,
                "XposedOrNot lists this email in the incident. The report describes the incident as a whole. It cannot confirm which other fields were exposed for you.",
                name, info == null ? null : info.breach_date, info == null ? null : info.exposed_data, info == null ? null : info.description));
        }
        w.Status = names.Length == 0 ? "No email match in XposedOrNot" : "Email found in " + names.Length + (names.Length == 1 ? " incident" : " incidents") + " · XposedOrNot";
    }

    async Task CheckPassword(Watch w, Action<Finding> record) {
        string prefix = w.Value.Substring(0, 5);
        string result = await fetch("https://api.pwnedpasswords.com/range/" + prefix, true);
        string suffix = w.Value.Substring(5);
        long count = 0;
        foreach (string row in result.Trim().Split('\n')) {
            var parts = row.Trim().Split(':');
            long hits;
            if (parts.Length != 2 || !Regex.IsMatch(parts[0], "^[0-9A-Fa-f]{35}$") || !long.TryParse(parts[1], out hits) || hits < 0)
                throw new FormatException();
            if (parts[0].Equals(suffix, StringComparison.OrdinalIgnoreCase)) count = hits;
        }
        if (count > 0) record(Match(w, "password", w.Label + " · leaked password match", Pwned,
            "This password appears in known leaked password data. The match does not identify a service, account or individual."));
        w.Status = count > 0 ? "Found in Pwned Passwords" : "No match in Pwned Passwords";
    }

    async Task CheckPhone(Watch w, Action<Finding> record) {
        Incident[] records;
        try {
            records = json.Deserialize<Incident[]>(await fetch("https://haveibeenpwned.com/api/v3/breachedaccount/" +
                Uri.EscapeDataString(w.Value) + "?truncateResponse=false&includeUnverified=false", false, d.PhoneKey));
        } catch (WebException e) {
            var r = e.Response as HttpWebResponse;
            if (r == null || r.StatusCode != HttpStatusCode.NotFound) throw;
            r.Close();
            records = new Incident[0];
        }
        if (records == null || records.Any(x => x == null || string.IsNullOrWhiteSpace(x.Name))) throw new FormatException();
        foreach (var b in records) record(Match(w, b.Name, w.Label + " · " + (b.Title ?? b.Name), HIBP,
            "This number appears in a historical phone record. Coverage is limited, and numbers can change owners.",
            b.Name, b.BreachDate, b.DataClasses));
        w.Status = records.Length + (records.Length == 1 ? " phone record" : " phone records") + " · limited HIBP legacy coverage";
    }

    async Task<int> Check(Watch w, Incident[] catalog, Action<Finding> output = null) {
        if (w.Kind == "Email") {
            string normalized, error;
            if (!EmailAddress.TryNormalize(w.Value, out normalized, out error)) throw new InvalidEmailException(error);
            if (w.Value != normalized) w.Value = normalized;
        }
        var findings = new List<Finding>();
        if (d.Offline || (w.Kind == "Phone" && string.IsNullOrWhiteSpace(d.PhoneKey))) await CheckLocal(w, findings.Add);
        else if (w.Kind == "Email") await CheckEmail(w, findings.Add);
        else if (w.Kind == "Password") await CheckPassword(w, findings.Add);
        else if (w.Kind == "Phone") await CheckPhone(w, findings.Add);
        else if (w.Kind == "Service") {
            if (catalog == null || catalog.Any(b => b == null || string.IsNullOrWhiteSpace(b.Name))) throw new FormatException();
            string domain = w.Value;
            var matches = catalog.Where(b => b.IsVerified && !b.IsSpamList && !b.IsFabricated &&
                string.Equals(b.Domain, domain, StringComparison.OrdinalIgnoreCase)).ToArray();
            foreach (var b in matches) findings.Add(Match(w, b.Name, (b.Title ?? b.Name) + " · service incident", HIBP,
                "The service reported a breach. A domain match alone does not establish that your account was affected.",
                b.Name, b.BreachDate, b.DataClasses));
            w.Status = matches.Length + (matches.Length == 1 ? " service report" : " service reports") + " · HIBP catalog only";
        } else throw new FormatException();
        if (w.Status != NoCoverage) w.Checked = DateTime.UtcNow;
        foreach (var finding in findings) {
            if (output == null) Hit(finding);
            else output(finding);
        }
        return findings.Count;
    }

    async Task CheckLocal(Watch w, Action<Finding> record) {
        var notices = w.Kind == "Password" ? new Finding[0] : RecordedNotices().ToArray();
        int files = 0;
        string folder = d.Folder;
        var hits = await Task.Run(() => SearchFiles(folder, w, out files));
        int matches = hits.Count;
        foreach (var f in hits) record(Match(w, f, w.Kind + " match · " + w.Label, Local,
            "Local source: " + f + (w.Kind == "Password" ? "\nA fingerprint matched. Check the source of the list." :
            "\nThis is a text mention. Review the original notice to see whether it describes an exposure.")));
        foreach (var n in notices) {
            if (!Mention(n.Title + "\n" + n.Details, w)) continue;
            matches++;
            record(Match(w, "saved:" + n.Id, w.Kind + " mentioned · " + w.Label, Manual,
                "Saved provider notice: " + n.Title + "\nA text mention alone cannot confirm exposure."));
        }
        int total = files + notices.Length;
        w.Status = total == 0 ? NoCoverage : matches + " matching sources · " + total +
            (w.Kind == "Password" ? " local fingerprints checked" : " local notices checked");
    }
}
