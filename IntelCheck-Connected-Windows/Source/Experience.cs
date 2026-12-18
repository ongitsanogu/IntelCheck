using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Automation;
using System.Threading.Tasks;
using System.Security.Cryptography;
using System.Text;

public partial class Studio {
    static readonly Brush Mint = B("#A1E3CE"), Coral = B("#FFAAA8"), Amber = B("#F2CA8D");
    bool quickRunning;
    static Button LinkButton(string caption, Action open) {
        var b = Btn(caption, open);
        b.Background = Brushes.Transparent;
        b.Foreground = Mint;
        b.BorderBrush = Brushes.Transparent;
        b.Padding = new Thickness(3, 5, 3, 5);
        b.HorizontalAlignment = HorizontalAlignment.Left;
        return b;
    }
    static void Visit(string url) {
        Uri uri;
        if (!Uri.TryCreate(url, UriKind.Absolute, out uri) || uri.Scheme != "https" ||
            !new[] { "xposedornot.com", "haveibeenpwned.com", "creativecommons.org", "data.iana.org" }.Contains(uri.Host)) return;
        try { Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true }); }
        catch { MessageBox.Show("Could not open your browser. Visit " + uri.AbsoluteUri, "IntelCheck"); }
    }

    void FirstScan() {
        var p = new StackPanel();
        p.Children.Add(T("ONE-TIME CHECK", 12, Mint, true));
        p.Children.Add(T("Has your email appeared in a breach?", 27, White, true));
        QuickForm(this, p, false, true);
        var card = Box(p, 24);
        card.Background = Blend("#10201F", "#0A0D11", 34);
        card.BorderBrush = B("#34544F");
        page.Children.Add(card);
    }

    void OneTimeDialog(string kind) {
        var p = new StackPanel { Margin = new Thickness(24) };
        var dialog = Dialog(this, "Scan " + kind.ToLowerInvariant() + " once", p);
        p.Children.Add(T(dialog.Title, 23, White, true));
        QuickForm(dialog, p, kind == "Password", false);
        dialog.ShowDialog();
    }

    void QuickForm(Window owner, StackPanel p, bool password, bool inline) {
        string disclosure = d.Offline ? "Search local files and saved notices on this device." :
            password ? "Pwned Passwords receives only the first five characters of a password hash." :
            "Use your own address. This check sends the full email address to XposedOrNot.";
        p.Children.Add(T(disclosure, 14, Grey));
        var email = EmailInput();
        var secret = new PasswordBox { MaxLength = 2048 };
        Control field = password ? (Control)secret : email;
        string label = password ? "Password" : "Your email address";
        AutomationProperties.SetName(field, label);
        p.Children.Add(T(label, 14, White, true));
        var row = new DockPanel { Margin = new Thickness(0, 3, 0, 5) };
        var feedback = T("", 15, White, true);
        feedback.Visibility = Visibility.Collapsed;
        var list = new StackPanel();
        var extras = new WrapPanel();
        var area = new ScrollViewer { MaxHeight = inline ? 220 : 198, Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        Action clear = delegate {
            list.Children.Clear(); extras.Children.Clear();
            feedback.Text = ""; feedback.Visibility = Visibility.Collapsed;
            field.ClearValue(Control.BorderBrushProperty);
        };
        Action<string, Brush> show = (message, color) => {
            feedback.Visibility = Visibility.Visible; feedback.Text = message; feedback.Foreground = color;
        };
        email.TextChanged += delegate { if (!quickRunning) clear(); };
        secret.PasswordChanged += delegate { if (!quickRunning) clear(); };
        Button run = null;
        run = Btn(inline ? "Check my email" : "Scan once", async delegate {
            if (busy || quickRunning) { show("Please wait for the other check to finish.", Amber); return; }
            clear();
            var item = new Watch { Kind = password ? "Password" : "Email", Label = password ? "Password" : "Email" };
            if (password) {
                string problem;
                string fingerprint = ReadFingerprint(secret, null, out problem);
                if (fingerprint == null) { show(problem, Coral); return; }
                item.Value = fingerprint;
            } else {
                string problem, address;
                if (!EmailAddress.TryNormalize(email.Text, out address, out problem)) {
                    field.BorderBrush = Coral; show(problem, Coral); field.Focus(); return;
                }
                item.Value = address;
                item.Label = Mask(address);
                email.Clear();
            }
            quickRunning = true; run.IsEnabled = field.IsEnabled = false;
            show("Checking " + SourceFor(item, d) + "…", Grey);
            try {
                var found = new List<Finding>();
                await Check(item, null, found.Add);
                if (!owner.IsVisible || locked || !p.IsLoaded) return;
                if (item.Status == NoCoverage) show("No local data to check. Choose a folder in Settings.", Amber);
                else if (found.Count == 0) show((password ? "" : item.Label + "   ·   ") + "No exposure found in the sources checked. " + item.Status + ".", Mint);
                else {
                    show((password ? "" : item.Label + "   ·   ") + item.Status, found.Any(IsUrgent) ? Coral : Amber);
                    foreach (var hit in found) {
                        var f = hit;
                        var detail = Btn("", () => FindingDialog(owner, f, true));
                        detail.Content = T(f.Title + "   →", 14, White, true);
                        AutomationProperties.SetName(detail, "View " + f.Title);
                        list.Children.Add(detail);
                    }
                    area.ScrollToTop();
                }
                if (!password && item.Status != NoCoverage) {
                    var protectedAddress = item.ProtectedValue;
                    string masked = item.Label;
                    if (!d.Watches.Any(w => w.Kind == "Email" && string.Equals(w.Value, item.Value, StringComparison.OrdinalIgnoreCase))) {
                        var monitor = Btn("Add to watchlist", async delegate {
                            if (!CanChange()) return;
                            if (!Confirm(owner, "Monitor this email?", masked + " will be saved in your encrypted profile. " +
                                (d.Offline ? "Future checks use local notices." : "Each online check sends this address to XposedOrNot.") +
                                (d.Pause ? " Scheduled checks are paused." : " Scheduled checks run every " + d.Hours + " hours.") +
                                " A new scan will save the results.", "Save and scan")) return;
                            if (busy || quickRunning || locked) return;
                            if (d.Watches.Any(w => w.Kind == "Email" && string.Equals(w.Value, PrivateValue.Read(protectedAddress), StringComparison.OrdinalIgnoreCase))) return;
                            d.Watches.Add(new Watch { Kind = "Email", Label = masked, ProtectedValue = protectedAddress });
                            Save(); if (!inline) owner.Close(); Go("Overview"); await Scan();
                        });
                        extras.Children.Add(monitor);
                    }
                }
            } catch (Exception ex) { show(Issue(ex), Amber); }
            finally {
                item.Value = null; quickRunning = false; run.IsEnabled = field.IsEnabled = true;
                if (autoExit && !IsVisible) EndQuickCheck();
                else if (!p.IsLoaded && IsVisible && !locked) Draw(false);
            }
        }, true);
        run.Background = Mint; run.BorderBrush = Mint;
        run.Padding = new Thickness(18, 9, 18, 9);
        if (inline) {
            DockPanel.SetDock(run, Dock.Right);
            run.Margin = new Thickness(10, 0, 0, 0);
            row.Children.Add(run);
            field.KeyDown += (sender, e) => { if (e.Key == Key.Enter && run.IsEnabled) { e.Handled = true; run.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); } };
        } else run.IsDefault = true;
        row.Children.Add(field); p.Children.Add(row);
        if (!inline) p.Children.Add(run);
        p.Children.Add(feedback); p.Children.Add(area); p.Children.Add(extras);
        p.Children.Add(T("One-time results stay out of your watchlist and scan history.", 13, Grey));
        if (inline) {
            var links = new WrapPanel();
            links.Children.Add(LinkButton("Check a password instead", () => OneTimeDialog("Password")));
            links.Children.Add(LinkButton(d.Offline ? "Manage local sources" : "Use local files", () => {
                if (!CanChange()) return;
                if (!d.Offline) SwitchSource(true);
                Go("Settings");
            }));
            p.Children.Add(links);
        } else owner.Loaded += delegate { field.Focus(); };
        p.Unloaded += delegate { secret.Clear(); email.Clear(); clear(); };
    }

    async void EndQuickCheck() { await ExitWhenIdle(); }
    string NextScanText() {
        if (d.Pause) return "Scheduled checks paused";
        if (!d.Watches.Any(w => w.Enabled)) return "No active watch items";
        if (busy) return "Scan in progress";
        if (d.Last == DateTime.MinValue || d.Last.AddHours(d.Hours) <= DateTime.UtcNow) return "Next scan due now";
        return "Next scan " + d.Last.AddHours(d.Hours).ToLocalTime().ToString("g");
    }

    void ScheduleBar() {
        var p = new WrapPanel { Margin = new Thickness(0, 8, 0, 3) };
        var next = T(NextScanText(), 14, White, true);
        next.Margin = new Thickness(0, 4, 20, 4); p.Children.Add(next);
        p.Children.Add(T(d.Offline ? "Local files only" : "Online providers", 14, Mint));
        page.Children.Add(p);
    }

    void SourceStrip(ScanReport report) {
        if (report == null || busy) return;
        var sources = new WrapPanel();
        foreach (var source in report.Rows.GroupBy(r => r.Source ?? "Earlier check")) {
            int ok = source.Count(r => r.State == "Checked");
            string status = ok == source.Count() ? "Checked" : ok > 0 ? ok + "/" + source.Count() + " checked" :
                source.All(r => r.State == "No coverage") ? "No coverage" : source.All(r => r.State == "Invalid email") ? "Invalid email" : "Unavailable";
            var label = T(source.Key + "  ·  " + status, 13, ok == source.Count() ? Mint : Amber, true);
            label.Margin = new Thickness(0, 3, 18, 3); sources.Children.Add(label);
        }
        page.Children.Add(sources);
    }

    void Attribution(Panel parent) {
        var credit = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        var intro = T("Data providers", 13, Grey);
        intro.VerticalAlignment = VerticalAlignment.Center; intro.Margin = new Thickness(0, 0, 10, 0);
        credit.Children.Add(intro);
        credit.Children.Add(LinkButton(Xon, () => Visit("https://xposedornot.com/")));
        credit.Children.Add(LinkButton(HIBP, () => Visit("https://haveibeenpwned.com/")));
        credit.Children.Add(LinkButton("CC BY 4.0", () => Visit("https://creativecommons.org/licenses/by/4.0/")));
        parent.Children.Add(credit);
    }
}
