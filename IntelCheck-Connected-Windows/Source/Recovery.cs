using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Media;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

public partial class Studio {
    static bool IsUrgent(Finding f) {
        if (f.Source == Local || f.Source == Manual || f.Kind == "Service") return false;
        if (f.Kind == "Password" || (f.Details ?? "").StartsWith("Pwned Passwords", StringComparison.Ordinal)) return true;
        return (f.Kind == "Email" || f.Kind == "Phone") && (f.DataClasses ?? new string[0])
            .Any(c => Regex.IsMatch(c, "password|credit card|bank account|government issued|social security", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant));
    }
    static string Priority(Finding f) {
        if (f.Done) return "Reviewed";
        if (IsUrgent(f)) return "High priority";
        if (f.Source == Local || f.Source == Manual || f.Kind == "Service") return "Information";
        return "Review";
    }
    static Brush PriorityColor(Finding f) {
        return f.Done ? Mint : IsUrgent(f) ? Coral : Priority(f) == "Information" ? B("#B9D7ED") : Amber;
    }
    static string FirstSeen(Finding f) {
        return f.Seen == DateTime.MinValue ? "First seen date unavailable" : "First seen " + f.Seen.ToLocalTime().ToString("f");
    }
    static string[] Steps(Finding f) {
        var tasks = new List<string>();
        bool password = f.Kind == "Password";
        if (!password || f.Source == Local)
            tasks.Add(f.Source == Local || f.Source == Manual ? "Read the original notice and confirm what the match means." :
                f.Kind == "Service" ? "Check whether the service notified your account." : "Check the provider’s incident notice for your account.");
        if (f.Kind == "Phone") tasks.Add("Check whether you owned this number at the time.");
        tasks.Add(password ? "Replace this password everywhere you used it with unique passwords." :
            "Change any affected passwords, including copies used elsewhere.");
        tasks.Add("Turn on two-factor authentication where available.");
        tasks.Add("Review recent account activity and sign out unfamiliar sessions.");
        if ((f.DataClasses ?? new string[0]).Any(c => Regex.IsMatch(c, "credit card|bank account|payment card", RegexOptions.IgnoreCase)))
            tasks.Add("Check your statements and contact your bank about unfamiliar transactions.");
        return tasks.ToArray();
    }
    static string ReportUrl(Finding f) {
        if (f.Source == Pwned) return "https://haveibeenpwned.com/Passwords";
        if (string.IsNullOrWhiteSpace(f.IncidentName) || f.IncidentName == "." || f.IncidentName == "..") return null;
        if (f.Source == Xon) return "https://xposedornot.com/breach/" + Uri.EscapeDataString(f.IncidentName);
        if (f.Source == HIBP) return "https://haveibeenpwned.com/Breach/" + Uri.EscapeDataString(f.IncidentName);
        return null;
    }
    void ToggleReviewed(Finding f) {
        if (locked || !d.Items.Contains(f)) return;
        f.Done = !f.Done;
        f.ReviewedAt = f.Done ? DateTime.UtcNow : DateTime.MinValue;
        Save(); Draw(false);
    }
    void FindingDialog(Window owner, Finding f, bool once) {
        if (locked) return;
        var p = new StackPanel { Margin = new Thickness(24) };
        var dialog = Dialog(owner, "Incident details", p);
        dialog.Width = Math.Min(620, SystemParameters.WorkArea.Width);
        p.Children.Add(T(Priority(f).ToUpperInvariant() + "   /   " + (f.Source ?? "Earlier finding"), 13, PriorityColor(f), true));
        p.Children.Add(T(f.Title, 23, White, true));
        if (!string.IsNullOrEmpty(f.Subject)) p.Children.Add(T((once?"Checked  ·  ":"Watch item  ·  ") + f.Subject, 14, White));
        if (!once) p.Children.Add(T(FirstSeen(f), 13, Grey));
        if (f.IncidentName != null) p.Children.Add(T("Breach date  ·  " + (f.BreachDate ?? "Not supplied by the provider"), 14, Grey));
        p.Children.Add(T(f.Details, 15, White));
        if (f.IncidentName != null) {
            var data = new StackPanel();
            data.Children.Add(T("Reported across the incident", 16, White, true));
            data.Children.Add(T(f.DataClasses == null || f.DataClasses.Length == 0 ? "Data types unavailable" : string.Join("  ·  ", f.DataClasses), 14, Mint));
            if (!string.IsNullOrWhiteSpace(f.Summary)) data.Children.Add(T(f.Summary, 14, Grey));
            p.Children.Add(Box(data, 12));
        }
        var link = ReportUrl(f);
        if (link != null) p.Children.Add(LinkButton(f.Source == Pwned ? "About Pwned Passwords ↗" : "View report at " + f.Source + " ↗", () => Visit(link)));
        if (f.Source == HIBP) p.Children.Add(LinkButton("Have I Been Pwned ↗", () => Visit("https://haveibeenpwned.com/")));
        p.Children.Add(T("Recovery checklist", 18, White, true));
        if (once) p.Children.Add(T("These checkmarks are temporary and disappear when you close the results.", 13, Grey));
        else p.Children.Add(T("Changes save on this device. Marking a finding reviewed records your decision.", 13, Grey));
        if (f.Completed == null) f.Completed = new List<string>();
        foreach (var task in Steps(f)) {
            var step = task;
            var box = new CheckBox { Content = T(step, 14, White), IsChecked = f.Completed.Contains(step),
                VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 3, 0, 3), Padding = new Thickness(7, 0, 0, 0) };
            AutomationProperties.SetName(box, step);
            box.Click += delegate {
                if (locked) return;
                f.Completed.Remove(step);
                if (box.IsChecked == true) f.Completed.Add(step);
                if (!once && d.Items.Contains(f)) { Save(); Draw(false); }
            };
            p.Children.Add(box);
        }
        var buttons = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        if (!once) buttons.Children.Add(Btn(f.Done ? "Reopen" : "Mark reviewed", () => { ToggleReviewed(f); dialog.Close(); }, true));
        AddBtn(buttons, "Close report", dialog.Close);
        if (!once) AddBtn(buttons, "Delete finding", () => { if (DeleteFinding(dialog, f)) dialog.Close(); });
        p.Children.Add(buttons);
        dialog.ShowDialog();
    }

    void RecordNotice() {
        if (!CanChange()) return;
        var p = new StackPanel { Margin = new Thickness(24) };
        var dialog = Dialog(this, "Record provider notice", p);
        p.Children.Add(T("Service or provider", 16, White, true));
        var name = new TextBox { MaxLength = 120 }; p.Children.Add(name);
        p.Children.Add(T("Reported exposure and next steps", 14, Grey));
        var body = new TextBox { AcceptsReturn = true, Height = 122, MaxLength = 5000, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        p.Children.Add(body);
        p.Children.Add(T("Local checks search this text. Leave out passwords, keys and other secrets.", 13, Grey));
        var problem = T("", 13, Coral); p.Children.Add(problem);
        AddBtn(p, "Save", delegate {
            if (string.IsNullOrWhiteSpace(name.Text) || string.IsNullOrWhiteSpace(body.Text)) { problem.Text = "Enter a provider and a notice."; return; }
            if (!CanChange()) return;
            d.Items.Add(new Finding { Id = Guid.NewGuid().ToString(), Title = name.Text.Trim(), Kind = "Notice", Source = Manual,
                Details = "Manually recorded notice\n" + body.Text.Trim(), Seen = DateTime.UtcNow });
            Save(); dialog.Close(); Draw(false);
        });
        dialog.ShowDialog();
    }

    void Findings() {
        var buttons = new WrapPanel();
        if (showUnreviewed) AddBtn(buttons, "Show all findings", () => Go("Findings"));
        else {
            AddBtn(buttons, "Record provider notice", RecordNotice);
            if (OpenFindingCount > 0) AddBtn(buttons, "Needs review (" + OpenFindingCount + ")", () => Navigate("Findings", true));
        }
        if (d.LastReport != null || d.Items.Count > 0) AddBtn(buttons, "Export report", ExportReport);
        page.Children.Add(buttons);
        if (showUnreviewed && OpenFindingCount == 0) page.Children.Add(T("All findings reviewed.", 15, Mint));
        else if (d.Items.Count == 0) page.Children.Add(T("No findings recorded yet.", 15, Grey));
        if (d.Items.Any(f => f.Source == HIBP || f.Source == Xon || f.Source == Pwned || f.Source == null)) Attribution(page);
        string previous = null;
        foreach (var f in d.Items.Where(x => !showUnreviewed || !x.Done).OrderBy(x => x.Done).ThenByDescending(IsUrgent)
            .ThenBy(x => Priority(x) == "Information").ThenByDescending(x => x.Seen)) {
            string priority = Priority(f);
            if (priority != previous) {
                var group = T(priority, 17, PriorityColor(f), true);
                group.Margin = new Thickness(0, 14, 0, 4);
                page.Children.Add(group); previous = priority;
            }
            var p = new StackPanel();
            p.Children.Add(T(f.Title, 18, White, true));
            p.Children.Add(T(FirstSeen(f), 13, Grey));
            if (!string.IsNullOrEmpty(f.Source))
                p.Children.Add(T(f.Source + (f.Subject == null ? "" : "   ·   " + f.Subject) +
                    (f.BreachDate == null ? "" : "   ·   Breach date " + f.BreachDate), 14, Mint));
            p.Children.Add(T(f.Details, 14, Grey));
            var actions = new WrapPanel();
            var entry = f;
            actions.Children.Add(Btn("View details", () => FindingDialog(this, entry, false), true));
            AddBtn(actions, f.Done ? "Reopen" : "Mark reviewed", () => ToggleReviewed(entry));
            AddBtn(actions, "Delete", () => DeleteFinding(this, entry));
            p.Children.Add(actions);
            var steps = Steps(f);
            int completed = f.Completed == null ? 0 : steps.Count(f.Completed.Contains);
            if (completed > 0) p.Children.Add(T(completed + " of " + steps.Length + " steps completed", 13, Mint));
            page.Children.Add(Box(p));
        }
    }

    string ReportText() {
        var output = new StringBuilder();
        output.AppendLine("IntelCheck  /  Exposure report").AppendLine(DateTime.Now.ToString("F"));
        output.AppendLine("This summary excludes watch values, custom labels, local file names, private notes and provider keys.");
        output.AppendLine("It can still identify incidents. A service incident or text mention alone does not establish personal exposure.");
        var r = d.LastReport;
        if (r != null) {
            output.AppendLine().AppendLine("Last scan  /  " + r.Finished.ToLocalTime().ToString("G") + "  /  " + r.CountText);
            foreach (var row in r.Rows)
                output.AppendLine(row.Kind + "  /  " + (row.Source ?? "Earlier check") + "  /  " + row.State +
                    (row.State == "Checked" && row.Matches.HasValue ? "  /  Matches " + row.Matches.Value : ""));
        }
        output.AppendLine().AppendLine("Saved findings  /  " + d.Items.Count);
        foreach (var f in d.Items.OrderByDescending(x => x.Seen)) {
            output.AppendLine().AppendLine(Priority(f) + "  /  " + (f.Kind ?? "Earlier finding") + "  /  " + (f.Source ?? "Earlier source"));
            output.AppendLine(FirstSeen(f));
            if ((f.Source == Xon || f.Source == HIBP) && f.IncidentName != null) {
                output.AppendLine(f.IncidentName + "  /  " + (f.BreachDate ?? "Date unavailable"));
                if (f.DataClasses != null && f.DataClasses.Length > 0) output.AppendLine("Reported across incident  /  " + string.Join(", ", f.DataClasses));
            }
            foreach (var step in Steps(f)) output.AppendLine((f.Completed != null && f.Completed.Contains(step) ? "[x] " : "[ ] ") + step);
        }
        output.AppendLine().AppendLine("Source credits for online checks");
        output.AppendLine("XposedOrNot  https://xposedornot.com/");
        output.AppendLine("Have I Been Pwned  https://haveibeenpwned.com/  (breach data summarized under https://creativecommons.org/licenses/by/4.0/)");
        return output.ToString();
    }
    void ExportReport() {
        if (!CanChange()) return;
        if (!Confirm(this, "Export a summary?", "The unencrypted text file includes incident names, dates, source status and checklist progress. It excludes watch values, custom labels and your notes. Anyone who can read the file can see the incidents.", "Choose location")) return;
        var save = new Microsoft.Win32.SaveFileDialog { Filter = "Text report (*.txt)|*.txt", FileName = "IntelCheck-" + DateTime.Now.ToString("yyyy-MM-dd") + ".txt", OverwritePrompt = true };
        if (save.ShowDialog(this) != true || locked || !CanChange()) return;
        try {
            if (!string.Equals(Path.GetExtension(save.FileName), ".txt", StringComparison.OrdinalIgnoreCase)) throw new IOException();
            if (!string.IsNullOrEmpty(d.Folder) && string.Equals(Path.GetDirectoryName(save.FileName).TrimEnd('\\'), Path.GetFullPath(d.Folder).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) {
                MessageBox.Show("Choose a folder outside your local scan source to avoid scanning the report.", AppName); return;
            }
            File.WriteAllText(save.FileName, ReportText(), new UTF8Encoding(true));
            MessageBox.Show("Report saved. Keep it in a private location.", AppName);
        } catch (Exception) { MessageBox.Show("Cannot save the report. Choose a writable .txt file.", AppName); }
    }
}
