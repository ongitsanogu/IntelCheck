using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Automation;
using System.Diagnostics;

public partial class Studio {
    static bool Confirm(Window owner, string title, string body, string action) {
        var p = new StackPanel { Margin = new Thickness(23) };
        var dialog = Dialog(owner, title, p);
        p.Children.Add(T(title, 22, White, true));
        p.Children.Add(T(body, 15, Grey));
        var buttons = new WrapPanel { Margin = new Thickness(0, 14, 0, 0) };
        var cancel = Btn("Cancel", dialog.Close);
        cancel.IsCancel = true;
        buttons.Children.Add(cancel);
        buttons.Children.Add(Btn(action, () => dialog.DialogResult = true, true));
        p.Children.Add(buttons);
        return dialog.ShowDialog() == true;
    }

    bool CanChange() {
        if (locked) return false;
        if (!busy && !quickRunning) return true;
        MessageBox.Show("Wait for the current scan to finish.", AppName);
        return false;
    }

    void InitializePrivacy(bool legacy) {
        locked = d.HelloLock;
        bool changed = legacy;
        foreach (var f in d.Items) {
            if (f.Completed == null) f.Completed = new List<string>();
            if (!string.IsNullOrEmpty(f.Kind)) continue;
            var w = d.Watches.FirstOrDefault(x => Belongs(f, x));
            if (w != null) {
                f.Kind = w.Kind; f.Subject = w.Label;
                var text = f.Details ?? "";
                if (text.StartsWith("XposedOrNot")) f.Source = Xon;
                else if (text.StartsWith("Have I Been Pwned")) f.Source = HIBP;
                else if (text.StartsWith("Pwned Passwords")) f.Source = Pwned;
                else if (text.StartsWith("Local source")) f.Source = Local;
                else if (text.StartsWith("Saved provider notice")) f.Source = Manual;
                if (f.Source == Xon || f.Source == HIBP) f.IncidentName = f.Id.Substring(w.Id.Length + 1);
                if (f.Source == HIBP && w.Kind == "Service") f.Details += "\nA service report alone does not establish personal exposure.";
                changed = true;
            } else if ((f.Details ?? "").StartsWith("Manually recorded")) { f.Source = Manual; f.Kind = "Notice"; changed = true; }
        }
        foreach (var w in d.Watches.Where(x => x.Kind == "Email")) {
            string address, problem;
            if (!EmailAddress.TryNormalize(w.Value, out address, out problem)) {
                if (w.Enabled || w.Status != problem) { w.Enabled = false; w.Status = problem; changed = true; }
            } else if (address != w.Value) { w.Value = address; w.Label = Mask(address); changed = true; }
        }
        if (ApplyRetention(DateTime.UtcNow) || changed) Save();
    }

    static bool Belongs(Finding f, Watch w) {
        return f.Id != null && f.Id.StartsWith(w.Id + "|", StringComparison.Ordinal);
    }

    void ClearScanRecords() {
        d.History.Clear(); d.LastReport = null; showRows = showHistory = false;
        foreach (var w in d.Watches) { w.Checked = DateTime.MinValue; w.Status = "Awaiting next check"; }
        // Keep only the schedule anchor. Avoid triggering a new scan when deleting past results.
        if (d.Last != DateTime.MinValue) d.Last = DateTime.UtcNow;
    }

    void ForgetFindings(IEnumerable<Finding> removed) {
        var ids = new HashSet<string>(removed.Select(f => f.Id));
        if (ids.Count == 0) return;
        // A saved notice can also appear as a generated finding for several watch items.
        foreach (var f in d.Items) {
            int index = (f.Id ?? "").IndexOf("|saved:", StringComparison.Ordinal);
            if (index >= 0 && ids.Contains(f.Id.Substring(index + 7))) ids.Add(f.Id);
        }
        d.Items.RemoveAll(f => ids.Contains(f.Id));
        var r = d.LastReport;
        if (r != null && r.FindingIds != null) {
            r.FindingIds.RemoveAll(ids.Contains);
            r.NewFindings = r.FindingIds.Count;
        }
    }

    void RemoveWatch(Watch item, bool erase) {
        if (erase) {
            ForgetFindings(d.Items.Where(f => Belongs(f, item)));
            // Pre-v3 summaries lack watch identifiers. Drop those scans instead of guessing from a masked label.
            d.History.RemoveAll(h => h.WatchIds == null || h.WatchIds.Contains(item.Id));
            if (d.LastReport != null && d.LastReport.Rows.Any(r => r.WatchId == item.Id ||
                (string.IsNullOrEmpty(r.WatchId) && r.Kind == item.Kind && r.Label == item.Label))) d.LastReport = null;
        }
        d.Watches.Remove(item);
        if (!d.Watches.Any(w => w.Enabled)) d.Last = DateTime.MinValue;
    }

    void RemoveDialog(Watch item) {
        if (!CanChange()) return;
        var p = new StackPanel { Margin = new Thickness(24) };
        var dialog = Dialog(this, "Remove watch item", p);
        p.Children.Add(T("Stop monitoring " + item.Label + "?", 21, White, true));
        p.Children.Add(T("Removing the item stops future checks. Local source files and separately recorded notices stay on this device.", 14, Grey));
        var erase = new CheckBox { Content = T("Also delete linked findings and scans that included this item", 14, White), Padding = new Thickness(5, 0, 0, 0) };
        p.Children.Add(erase);
        p.Children.Add(T("This includes older scan summaries without item IDs. Deletion cannot be undone.", 13, Amber));
        var row = new WrapPanel();
        AddBtn(row, "Cancel", dialog.Close);
        AddBtn(row, "Remove item", () => {
            if (!CanChange()) return;
            RemoveWatch(item, erase.IsChecked == true);
            Save(); dialog.Close(); Draw(false);
        });
        p.Children.Add(row); dialog.ShowDialog();
    }

    void CorrectEmail(Watch w) {
        if (!CanChange()) return;
        var p = new StackPanel { Margin = new Thickness(24) };
        var dialog = Dialog(this, "Correct email", p);
        p.Children.Add(T("Correct a saved address", 21, White, true));
        p.Children.Add(T("The old address will be removed. Its past findings stay separate. " +
            (d.Offline ? "Local checks use your notices." : "Enabling this email sends it to XposedOrNot on each scan."), 14, Grey));
        var input = EmailInput(); input.Text = w.Value; p.Children.Add(input);
        dialog.Closed += delegate { input.Clear(); };
        var warning = T("", 14, Coral); p.Children.Add(warning);
        AddBtn(p, "Save and enable", () => {
            if (!CanChange()) return;
            string address, problem;
            if (!EmailAddress.TryNormalize(input.Text, out address, out problem)) { warning.Text = problem; return; }
            if (d.Watches.Any(x => x != w && x.Kind == "Email" && string.Equals(x.Value, address, StringComparison.OrdinalIgnoreCase))) {
                warning.Text = "Already on your watchlist."; return;
            }
            RemoveWatch(w, false);
            d.Watches.Add(new Watch { Kind = "Email", Value = address, Label = Mask(address) });
            Save(); dialog.Close(); Draw(false);
        });
        dialog.ShowDialog();
    }
    bool DeleteFinding(Window owner, Finding f) {
        if (!CanChange() || !Confirm(owner, "Delete this finding?", "This permanently removes the saved entry, its checklist and matches derived from this notice. A future scan can find it again. Past scan totals remain.", "Delete finding") || !CanChange()) return false;
        ForgetFindings(new[] { f }); Save(); Draw(false); return true;
    }

    bool ApplyRetention(DateTime now) {
        if (d.RetentionDays != 7 && d.RetentionDays != 30 && d.RetentionDays != 90) return false;
        var cutoff = now.AddDays(-d.RetentionDays);
        bool changed = d.History.RemoveAll(h => h.Finished < cutoff) > 0;
        if (d.LastReport != null && d.LastReport.Finished < cutoff) { d.LastReport = null; changed = true; }
        foreach (var w in d.Watches.Where(w => w.Checked != DateTime.MinValue && w.Checked < cutoff)) {
            w.Checked = DateTime.MinValue; w.Status = "Awaiting next check"; changed = true;
        }
        var expired = d.Items.Where(f => f.Done && (f.ReviewedAt == DateTime.MinValue ? f.Seen : f.ReviewedAt) < cutoff).ToArray();
        if (expired.Length > 0) { ForgetFindings(expired); changed = true; }
        return changed;
    }

    void ChangeRetention(int days) {
        if (d.RetentionDays == days || !CanChange()) return;
        if (days != 0 && (!Confirm(this, "Enable automatic deletion?", "Scan records and reviewed findings older than " + days +
            " days will be deleted now and on future cleanups. Older reviews use the first-seen date. Matches can return on a future scan.", "Enable deletion") || !CanChange())) return;
        d.RetentionDays = days;
        ApplyRetention(DateTime.UtcNow); Save(); Draw(false);
    }

    void SwitchSource(bool offline) {
        if (d.Offline == offline || !CanChange()) return;
        if (!offline && d.Watches.Count > 0 && !Confirm(this, "Use online providers?",
            "Each scan sends saved email addresses to XposedOrNot and five-character password hash prefixes to Pwned Passwords. Service domains are compared locally with the public catalog." +
            (string.IsNullOrWhiteSpace(d.PhoneKey) ? " Phones use local sources." : " Your saved phone key enables sending full numbers to Have I Been Pwned."), "Use online providers")) return;
        if (!CanChange()) return;
        d.Offline = offline; Save(); Draw(false);
    }

    void ResetProfile() {
        if (toast != null) toast.Close();
        d = new Profile { Offline = true };
        showRows = showHistory = showUnreviewed = locked = phoneScanPending = false;
        motionMode = "System"; nextTry = DateTime.MinValue;
        // Replace the encrypted profile first, so an interrupted reset cannot restore old data.
        Save();
        if (File.Exists(file)) File.Delete(file);
        WriteSchedule();
        RefreshBackdrop(); Go("Overview");
    }

    void PrivacyCenter() {
        var p = new StackPanel();
        p.Children.Add(T("On this PC", 18, White, true));
        p.Children.Add(T("AES-256-GCM encrypts your profile and checks its integrity. Windows protects the key for this account. It includes watch values, password fingerprints, provider keys, notices, results and settings. The tray reads a separate schedule with times and pause status.", 14, Grey));
        p.Children.Add(T(d.Watches.Count + (d.Watches.Count == 1 ? " watch item" : " watch items") + "   ·   " + d.Items.Count + (d.Items.Count == 1 ? " finding" : " findings") + "   ·   " + d.History.Count + (d.History.Count == 1 ? " scan" : " scans"), 14, Mint, true));
        p.Children.Add(T("One-time checks do not save results. Exported reports and files you select stay outside the profile.", 14, Grey));
        var actions = new WrapPanel();
        AddBtn(actions, "Export report", ExportReport);
        AddBtn(actions, "Clear scan history", () => {
            if (!CanChange() || !Confirm(this, "Clear scan history?", "Remove the last report, scan summaries and individual check statuses. Keep watch items, saved findings and recovery progress. The schedule restarts from now.", "Clear history") || !CanChange()) return;
            ClearScanRecords(); Save(); Draw(false);
        });
        AddBtn(actions, "Delete all findings", () => {
            if (!CanChange() || !Confirm(this, "Delete all findings?", "Erase findings, saved notices and recovery steps. Historical scan counts remain. Future scans can find the same matches.", "Delete all findings") || !CanChange()) return;
            ForgetFindings(d.Items); Save(); Draw(false);
        });
        p.Children.Add(actions);
        page.Children.Add(Box(p));
        var sources = new StackPanel();
        sources.Children.Add(T("What leaves this device", 18, White, true));
        sources.Children.Add(T(d.Offline ? "Local mode is on. Checks use files and saved notices only." : "Online providers are on. Each provider also receives normal connection information such as your IP address.", 14, Mint));
        sources.Children.Add(T("Email   /   XposedOrNot receives the full address.\nPassword   /   Pwned Passwords receives five characters of a hash. Comparison happens here.\nService   /   IntelCheck downloads the Have I Been Pwned catalog and matches the domain here.\nPhone   /   " +
            (string.IsNullOrWhiteSpace(d.PhoneKey) ? "Local notices only. No online key saved." : "Online mode sends the full number and key to Have I Been Pwned for limited historical coverage."), 14, Grey));
        var links = new WrapPanel();
        AddBtn(links, "Manage sources", () => Go("Settings"));
        AddBtn(links, "Privacy notice", PrivacyNotice);
        if (d.Folder != null) AddBtn(links, "Forget folder", () => { if (!CanChange()) return; d.Folder = null; Save(); Draw(false); });
        if (d.PhoneKey != null) AddBtn(links, "Remove phone key", () => {
            if (!CanChange() || !Confirm(this, "Remove phone key?", "Phone checks will only use local notices. You will need to re-enter the key for online checks.", "Remove key")) return;
            if (CanChange()) { d.PhoneKey = null; Save(); Draw(false); }
        });
        sources.Children.Add(links);
        page.Children.Add(Box(sources));
        HelloCard();
        var retention = new StackPanel();
        retention.Children.Add(T("Automatic deletion", 18, White, true));
        retention.Children.Add(T("Keep up to ten scan summaries. Optionally expire old scan records and reviewed findings, including reviewed notices. Open findings and watch items stay until you remove them.", 14, Grey));
        var options = new WrapPanel();
        foreach (int duration in new[] { 0, 7, 30, 90 }) {
            int days = duration;
            options.Children.Add(Btn(days == 0 ? "Off" : days + " days", () => ChangeRetention(days), d.RetentionDays == days));
        }
        retention.Children.Add(options); page.Children.Add(Box(retention));
        var reset = new StackPanel();
        reset.Children.Add(T("Delete all app data", 18, Coral, true));
        reset.Children.Add(T("Erase this Windows user’s IntelCheck profile, watchlist, findings, history, provider key and preferences. Your source files, exported reports, installation and Windows startup choice stay in place.", 14, Grey));
        AddBtn(reset, "Delete all app data", () => {
            if (!CanChange() || !Confirm(this, "Delete all app data?", "This permanently erases the entire IntelCheck profile, including saved notices, the phone key and app lock. Monitoring will stop. This cannot be undone.", "Permanently delete") || !CanChange()) return;
            try { ResetProfile(); }
            catch (Exception) { MessageBox.Show("Windows could not finish deleting the profile. Check folder permissions and try again.", AppName); }
        });
        page.Children.Add(Box(reset));
    }
    void PrivacyNotice() {
        var p = new StackPanel { Margin = new Thickness(24) };
        var win = Dialog(this, "Privacy notice", p);
        using (var stream = typeof(Studio).Assembly.GetManifestResourceStream("Privacy.txt"))
        using (var reader = new StreamReader(stream)) p.Children.Add(T(reader.ReadToEnd(), 14, White));
        Attribution(p); AddBtn(p, "Close notice", win.Close);
        win.ShowDialog();
    }
    void ReleaseInfo() {
        var p = new StackPanel();
        p.Children.Add(T("IntelCheck " + typeof(Studio).Assembly.GetName().Version.ToString(3), 18, White, true));
        p.Children.Add(T("To update, quit IntelCheck from the tray and run the new IntelCheck-Setup.exe. Setup keeps your profile and restores previous files if replacement fails.", 14, Grey));
        var buttons = new WrapPanel();
        AddBtn(buttons, "Privacy notice", PrivacyNotice);
        AddBtn(buttons, "Privacy Center", () => Go("Privacy Center"));
        p.Children.Add(buttons); Attribution(p);
        page.Children.Add(Box(p));
    }
}
