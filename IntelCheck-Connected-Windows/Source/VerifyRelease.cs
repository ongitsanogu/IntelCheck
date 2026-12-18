using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Reflection;
using System.Security.Cryptography;

partial class Verify {
    static async Task Until(Func<bool> done, [System.Runtime.CompilerServices.CallerLineNumber] int line=0) {
        for (int i = 0; i < 250 && !done(); i++) await Task.Delay(20);
        Expect(done(), "Timed out waiting for UI state at line "+line);
    }
    static void Press(DependencyObject root, string caption) {
        var b = Walk(root).OfType<Button>().FirstOrDefault(x => object.Equals(x.Content, caption));
        Expect(b != null && b.IsEnabled, "Expected clickable " + caption);
        b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }
    static void WindowShot(Window win, string path) {
        win.UpdateLayout();
        var v = (FrameworkElement)win.Content;
        var bmp = new RenderTargetBitmap((int)v.ActualWidth, (int)v.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(v);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bmp));
        using (var stream = File.Create(path)) encoder.Save(stream);
    }
    static void DialogCheck(string title, Action open, Action<Window> inspect) {
        Exception problem = null;
        var op = w.Dispatcher.BeginInvoke(new Action(delegate {
            var dialog = Application.Current.Windows.OfType<Window>().FirstOrDefault(x => x.Title == title);
            try {
                Expect(dialog != null, "Missing " + title);
                dialog.UpdateLayout(); inspect(dialog);
            } catch (Exception ex) { problem = ex; }
            finally { if (dialog != null && dialog.IsVisible) dialog.Close(); }
        }), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        open();
        if (problem != null) throw problem;
        Expect(op.Status == System.Windows.Threading.DispatcherOperationStatus.Completed, "No modal " + title);
    }
    static void UseFixture(string method) {
        var request = typeof(Studio).GetField("fetch", F);
        request.SetValue(w, Delegate.CreateDelegate(request.FieldType, typeof(Verify).GetMethod(method, BindingFlags.Static | BindingFlags.NonPublic)));
    }
    static int fixtureRequests;
    static string fixtureMode;
    static TaskCompletionSource<string> pendingEmail;
    static Task<string> Detailed(string url, bool pad, string key) {
        fixtureRequests++;
        Expect(url == "https://api.xposedornot.com/v1/check-email/owner%2Btest%40example.org?details=true", "Expected canonical email and escaped plus");
        if (fixtureMode == "empty") return Task.FromResult("{\"Error\":\"Not found\",\"email\":null}");
        if (fixtureMode == "broken") return Task.FromResult("{}");
        if (fixtureMode == "delayed") return pendingEmail.Task;
        if (fixtureMode == "failure-status") return Task.FromResult("{\"status\":\"error\",\"breaches\":[]}");
        if (fixtureMode == "wrong-address") return Task.FromResult("{\"email\":\"other@example.org\",\"breaches\":[]}");
        return Task.FromResult("{\"breaches\":[[\"Northstar\",\"Northstar\"]],\"breach_details\":[{\"name\":\"Northstar\",\"breach_date\":\"2025-03-16\",\"description\":\"In March 2025, the fictional Northstar service reported unauthorized access to a customer database.\",\"exposed_data\":[\"Email addresses\",\"Usernames\",\"Passwords\"]}]}");
    }
    static void ResetTest() {
        Call<object>("ResetProfile");
        d = (Profile)typeof(Studio).GetField("d", F).GetValue(w);
        d.Quiet = true; d.Offline = false;
        typeof(Studio).GetField("motionMode", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, "Reduced");
        Call<object>("RefreshBackdrop");
        Call<object>("Go", "Overview"); w.UpdateLayout();
    }
    static void ReloadTest() {
        var prior = w; w = new Studio();
        typeof(Studio).GetField("quitting", F).SetValue(prior, true); prior.Close();
        d = (Profile)typeof(Studio).GetField("d", F).GetValue(w);
        typeof(Studio).GetField("motionMode", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, "Reduced");
        w.Show(); w.UpdateLayout();
        UseFixture("Detailed");
    }
    static void VaultChecks() {
        var path = Path.Combine(data,"profile.dat");
        const string address = "private-alias@example.org", pass = "Only a synthetic example \u00e4\ud83c\udf31", key = "test-key-not-real";
        string hash;
        using (var sha=SHA1.Create()) hash=BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(pass))).Replace("-","");
        // Use the real password control to verify Unicode fingerprint compatibility and clearing.
        DialogCheck("Add password",()=>Call<object>("Edit","Password"),dialog=>{
            var box=Walk(dialog).OfType<PasswordBox>().Single();
            var label=Walk(dialog).OfType<TextBox>().Single();
            label.Text=pass;box.Password=pass;
            Press(dialog,"Save to watchlist");
            Expect(label.Text.Length==0 && !label.CanUndo && box.Password.Length==0 && d.Watches.Count==0,"Reject password as label");
            label.Text="Fixture";box.Password=pass;
            Press(dialog,"Save to watchlist");
            Expect(box.Password.Length==0,"Saved password control cleared");
        });
        Expect(d.Watches.Single().Value==hash,"Unicode password fingerprint");
        ResetTest();
        var serializer=new System.Web.Script.Serialization.JavaScriptSerializer();
        var old = new { Offline=false, Quiet=true, Pause=true, PhoneKey=key, Watches=new[]{
            new { Kind="Password", Value=hash,Label="Fixture" },new { Kind="Email", Value=address,Label="p•••@example.org" }
        }};
        File.WriteAllBytes(path,ProtectedData.Protect(Encoding.UTF8.GetBytes(serializer.Serialize(old)),null,DataProtectionScope.CurrentUser));
        ReloadTest();
        var first=File.ReadAllBytes(path);
        Expect(d.Watches.Count==2 && d.Watches[0].Value==hash && d.Watches[1].Value==address && d.PhoneKey==key && d.Pause && !d.Offline,"Preserve old watch data and provider preference");
        Expect(Encoding.ASCII.GetString(first,0,14)=="IntelCheck.GCM" && first[14]==1,"Immediate AES migration");
        var payload=serializer.Serialize(d);
        foreach (var value in new[]{pass,address,hash,key}) {
            Expect(!payload.Contains(value) && !Encoding.UTF8.GetString(first).Contains(value),"No bare secrets in serialized watch data or file");
        }
        Call<object>("Save");
        var second=File.ReadAllBytes(path);
        int header=15+4+BitConverter.ToInt32(second,15);
        Expect(!first.Skip(header).Take(12).SequenceEqual(second.Skip(header).Take(12)) &&
            !first.Skip(header+28).SequenceEqual(second.Skip(header+28)), "New nonce and ciphertext for identical profile");
        ReloadTest();
        Expect(d.Watches[0].Value==hash && d.Watches[1].Value==address && d.PhoneKey==key,"Reopen migrated AES profile");
        var load=typeof(Studio).Assembly.GetType("ProfileVault").GetMethod("Load",BindingFlags.NonPublic|BindingFlags.Static);
        string damaged=Path.Combine(data,"damaged.bin");
        foreach(int position in new[]{0,14,15,20,header,header+12,header+28,second.Length-1,-1,-2}){
            var bytes=position<0?second.Take(position==-1?second.Length-1:10).ToArray():(byte[])second.Clone();
            if(position>=0)bytes[position]^=1;
            File.WriteAllBytes(damaged,bytes);
            bool rejected=false;
            try { load.Invoke(null,new object[]{damaged,serializer,false}); }
            catch(TargetInvocationException ex){rejected=ex.InnerException is InvalidDataException;}
            Expect(rejected && File.ReadAllBytes(damaged).SequenceEqual(bytes),"Reject damaged profile without replacing it at "+position);
        }
        Expect(!File.Exists(path+".tmp"),"No profile staging file remains");
        ResetTest();
        Console.WriteLine("PASS: Unicode password input, guarded labels, DPAPI migration, protected fields, AES-GCM round trip, randomized saves and ten corruption cases.");
    }
    static async Task ReleaseChecks() {
        VaultChecks();
        string address, problem;
        const string invalid = "anfjwfcu@€kfn.vdsmkvw";
        string[] bad = { null, "", invalid, "a@€kfn.com", "a@kfn.vdsmkvw", "a@foo", "a@@test.org", "a b@example.org",
            ".a@example.org", "a.@example.org", "a..b@example.org", "a@_server.com", "a@example..org", "a@.example.com",
            "a@-example.com", "a@example-.com", "a@example.com.", "a@xn--.com", "a@1.2.3.4", "a@foo.invalid",
            "a@foo.example", "a@foo.test", "a@foo.local", "a@example.c", "a@😀.net", "a@foo.com\n", "a@\u200Bexample.org",
            "name <a@b.com>", "a@example.org,b@example.org", "a@exa mple.org", "a@see€me.com", "a@example.com/path",
            new string('a',65)+"@example.com", "a@"+new string('x',64)+".com",
            new string('a',64)+"@"+new string('x',63)+"."+new string('x',63)+"."+new string('x',59)+".com" };
        foreach (var value in bad) Expect(!EmailAddress.TryNormalize(value, out address, out problem) && problem != null && address == null, "Should reject " + value);
        foreach (var value in new[] { "My.name+tag@example.org", "me@EXAMPLE.DE", "a@post.co.uk", "one_two@sub-domain.museum",
                    "o'brien@a.io", "a@bücher.de", "a@xn--bcher-kva.de", "a@例子.中国", new string('x',64)+"@domain.com" })
            Expect(EmailAddress.TryNormalize(value, out address, out problem), "Should support " + value + " " + problem);
        Expect(EmailAddress.TryNormalize("  Name+work@BÜCHER.DE  ", out address, out problem) && address == "Name+work@xn--bcher-kva.de", "IDN canonicalization");
        Console.WriteLine("PASS: " + bad.Length + " invalid formats, supported punctuation, IDN, aliases and subdomains.");
        w.UpdateLayout(); Shot("first-scan.png"); UseFixture("Detailed");
        var input = Walk(w).OfType<TextBox>().Single();
        input.Text = invalid; Press(w, "Check my email"); w.UpdateLayout();
        Expect(Walk(w).OfType<TextBlock>().Any(x => x.Text.Contains("Check the domain")), "Inline domain validation");
        Shot("invalid-email.png");
        foreach (var title in new[] { "Add email", "Scan email once" }) {
            bool add = title == "Add email";
            DialogCheck(title, () => Call<object>(add ? "Edit" : "OneTimeDialog", "Email"), dialog => {
                var field = Walk(dialog).OfType<TextBox>().Single();
                foreach (var badInput in new[] { invalid, "a@foo.vdsmkvw", "bad..name@example.com", "a@€kfn.com" }) {
                    field.Text = badInput; Press(dialog, add ? "Save to watchlist" : "Scan once");
                    Expect(dialog.IsVisible && Walk(dialog).OfType<TextBlock>().Any(x => x.Text.Contains("Check the") || x.Text.Contains("Unrecognized domain")), "Dialog invalid address");
                }
            });
        }
        Expect(d.Watches.Count == 0 && d.Items.Count == 0 && d.History.Count == 0 && fixtureRequests == 0, "Invalid input stays local in all three forms");
        input.Text = "owner+test@EXAMPLE.ORG"; Press(w, "Check my email"); w.UpdateLayout();
        Expect(input.Text=="" && !input.CanUndo && !input.IsUndoEnabled, "Email cleared without undo history");
        Expect(ButtonNamed("Add to watchlist") != null && fixtureRequests == 1 && d.Watches.Count == 0 && d.Items.Count == 0 && d.History.Count == 0, "Quick scan is isolated");
        Shot("quick-result.png");
        input.Text = "invalid"; w.UpdateLayout();
        Expect(ButtonNamed("Add to watchlist") == null, "Changing the address clears the old result");
        var old = new Watch { Kind = "Email", Value = invalid, Label = "Legacy address" };
        d.Watches.Add(old); await Call<Task>("Scan");
        Expect(!old.Enabled && d.LastReport.Rows[0].State == "Invalid email" && d.LastReport.Checked == 0 && fixtureRequests == 1, "Invalid saved item skipped");
        old.Enabled = true; Call<object>("Save"); ReloadTest();
        Expect(!d.Watches[0].Enabled && fixtureRequests == 1, "Invalid legacy email disabled before scheduling");
        DialogCheck("Correct email", () => Call<object>("CorrectEmail", d.Watches[0]), dialog => {
            var field = Walk(dialog).OfType<TextBox>().Single();
            field.Text = "owner+test@EXAMPLE.ORG"; Press(dialog, "Save and enable");
        });
        Expect(d.Watches.Single().Enabled && d.Watches[0].Value == "owner+test@example.org", "Corrected address");
        Console.WriteLine("PASS: first scan, watchlist, one-time dialog, saved checks and migration all reject malformed emails before any request.");
        await Call<Task>("Scan");
        var f = d.Items.Single();
        Expect(f.IncidentName == "Northstar" && f.DataClasses.Length == 3 && f.BreachDate == "2025-03-16" && f.Subject == "o•••@example.org", "Incident details and masking");
        w.UpdateLayout(); Shot("dashboard.png");
        Call<object>("Go", "Findings"); w.UpdateLayout(); Shot("findings.png");
        DialogCheck("Incident details", () => Press(w,"View details"), dialog => {
            var checks = Walk(dialog).OfType<CheckBox>().ToList();
            Expect(checks.Count >= 3, "Checklist");
            checks[0].IsChecked = true; checks[0].RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            WindowShot(dialog, "incident.png");
        });
        ReloadTest();
        Expect(d.Items.Single().Completed.Count == 1, "Recovery state persisted");
        var now = DateTime.UtcNow;
        d.PhoneKey = "SYNTHETIC_KEY"; d.Items.Add(new Finding { Id = "private", Title = "private label", Details = "private notice", Seen = now, Kind = "Notice", Source = "Saved notice" });
        var report = Call<string>("ReportText");
        Expect(report.Contains("Northstar") && report.Contains("[x]") && !report.Contains("owner+test") && !report.Contains("SYNTHETIC_KEY") && !report.Contains("private label") && !report.Contains("private notice"), "Private export");
        Call<object>("Go", "Privacy Center");w.UpdateLayout();Shot("privacy.png");
        DialogCheck("Privacy notice", () => Press(w, "Privacy notice"), dialog => Expect(Walk(dialog).OfType<TextBlock>().Any(x => x.Text.Contains("RETENTION AND DELETION")), "Embedded privacy notice"));
        d.RetentionDays = 30;
        d.Items.Add(new Finding { Id="expired", Seen=now.AddDays(-40), ReviewedAt=now.AddDays(-32), Done=true });
        d.Items.Add(new Finding { Id="recent-review", Seen=now.AddDays(-40), ReviewedAt=now.AddDays(-1), Done=true });
        d.Items.Add(new Finding { Id="open", Seen=now.AddDays(-70) });
        d.History.Add(new ScanSummary { Finished=now.AddDays(-70) });
        Expect(Call<bool>("ApplyRetention", now) && !d.Items.Any(x=>x.Id=="expired") && d.Items.Any(x=>x.Id=="open") && d.Items.Any(x=>x.Id=="recent-review") && d.History.All(x=>x.Finished>=now.AddDays(-30)), "Retention");
        Call<object>("RemoveWatch", d.Watches.Single(), true);
        Expect(!d.Items.Any(x=>x.IncidentName=="Northstar") && d.Items.Any(x=>x.Id=="private") && d.LastReport==null, "Selective linked removal");
        Call<object>("ClearScanRecords");
        Expect(d.History.Count == 0 && d.Items.Count > 0, "Clear history preserves findings");
        d.HelloLock=true; Call<object>("Save"); ReloadTest();
        Expect(ButtonNamed("Unlock with Windows Hello")!=null && !Walk(w).OfType<TextBlock>().Any(x=>x.Text.Contains("private label")), "Lock on startup");
        Call<object>("Go","Findings"); w.UpdateLayout(); Expect(ButtonNamed("Unlock with Windows Hello")!=null, "Navigation preserves lock");
        var availability = await (Task<string>)typeof(Studio).GetMethod("HelloAvailability", BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,null);
        Console.WriteLine("Windows Hello status: "+(availability??"Available. No interactive challenge requested."));
        ResetTest(); Expect(d.History.Count==0 && d.Items.Count==0 && d.PhoneKey==null && d.Watches.Count==0 && !File.Exists(Path.Combine(data,"profile.dat")), "Reset clears profile");
        Console.WriteLine("PASS: incident details, checklist persistence, redacted export, bundled notice, retention, linked removal, lock and reset.");
        d.Watches.Add(new Watch{Kind="Email", Value="owner+test@example.org",Label="Demo"});
        foreach(string mode in new[]{"empty","broken","wrong-address","failure-status"}) {
            fixtureMode=mode; await Call<Task>("Scan");
            Expect(d.LastReport.Checked == (mode=="empty"?1:0) && d.Items.Count==0, "Correct coverage for "+mode);
            if(mode=="empty") {
                Expect(Call<string>("ResultHeading",d.LastReport).StartsWith("No exposure found"), "Clear summary is scoped to coverage");
                Shot("no-match.png");
            }
        }
        Console.WriteLine("PASS: missing, malformed and mismatched provider replies stay distinct from successful no-match checks.");
        ResetTest();
        fixtureMode=null;
        var newAddress=Walk(w).OfType<TextBox>().Single();
        newAddress.Text="owner+test@example.org";
        Press(w,"Check my email");
        await Until(()=>!(bool)typeof(Studio).GetField("quickRunning",F).GetValue(w));
        w.UpdateLayout();
        DialogCheck("Monitor this email?",()=>Press(w,"Add to watchlist"),dialog=>Press(dialog,"Cancel"));
        Expect(d.History.Count==0 && d.Watches.Count==0 && d.Items.Count==0,"Canceling monitoring saves nothing");
        DialogCheck("Monitor this email?",()=>Press(w,"Add to watchlist"),dialog=>Press(dialog,"Save and scan"));
        await Until(()=>!(bool)typeof(Studio).GetField("busy",F).GetValue(w));
        Expect(d.Watches.Count==1 && d.Items.Count==1 && d.History.Count==1,"Explicit monitoring consent saves and checks the address");
        Call<object>("Go","Privacy Center");w.UpdateLayout();
        DialogCheck("Clear scan history?",()=>Press(w,"Clear scan history"),dialog=>Press(dialog,"Cancel"));
        Expect(d.History.Count==1 && d.LastReport!=null,"Canceling history deletion");
        DialogCheck("Clear scan history?",()=>Press(w,"Clear scan history"),dialog=>Press(dialog,"Clear history"));
        Expect(d.History.Count==0 && d.Items.Count==1 && d.LastReport==null,"Clear scan history button");
        Call<object>("Go","Overview");w.UpdateLayout();
        fixtureMode="delayed";pendingEmail=new TaskCompletionSource<string>();
        d.Watches.Insert(0,new Watch{Kind="Phone",Value="+12025550123",Label="Example phone"});
        var runScan=Call<Task>("Scan");
        await Until(()=>Walk(w).OfType<TextBlock>().Any(x=>x.Text=="1 / 2 processed"));
        Shot("progress.png");
        Expect(!runScan.IsCompleted,"Progress shown during actual provider wait");
        pendingEmail.SetResult("{\"Error\":\"Not found\"}");
        await runScan;
        Expect(d.LastReport.Checked==1 && d.LastReport.Total==2,"Missing local coverage shown separately");
        w.Width=760; w.Height=500;
        await Until(()=>Math.Abs(w.ActualWidth-760)<2 && Math.Abs(w.ActualHeight-500)<2);
        w.UpdateLayout();
        Expect(Walk(w).OfType<TextBlock>().Any(x=>x.Text.StartsWith("Last attempt")),"Incomplete scan is an attempt");
        Shot("compact.png");
        w.Width=Math.Min(1100,SystemParameters.WorkArea.Width);w.Height=Math.Min(804,SystemParameters.WorkArea.Height);
        await Until(()=>Math.Abs(w.ActualWidth-w.Width)<2);
        Call<object>("Go","Watchlist"); w.UpdateLayout();
        DialogCheck("Remove watch item",()=>Press(w,"Remove"),dialog=>Press(dialog,"Cancel"));
        Expect(d.Watches.Count==2,"Canceling watch removal");
        Call<object>("Go","Privacy Center");w.UpdateLayout();
        DialogCheck("Delete all app data?",()=>Press(w,"Delete all app data"),dialog=>Press(dialog,"Cancel"));
        Expect(d.Watches.Count==2 && File.Exists(Path.Combine(data,"profile.dat")),"Canceling reset");
        DialogCheck("Delete all app data?",()=>Press(w,"Delete all app data"),dialog=>Press(dialog,"Permanently delete"));
        Expect(!File.Exists(Path.Combine(data,"profile.dat")),"Reset confirmation");
        ResetTest();
        Console.WriteLine("PASS: monitoring consent, cancellation, scan progress, missing coverage, clear history and full reset through the UI.");
        const string legacy = "{\"Watches\":[{\"Kind\":\"Email\",\"Value\":\"owner+test@example.org\",\"Label\":\"Local\"}],\"Quiet\":true}";
        File.WriteAllBytes(Path.Combine(data,"profile.dat"), ProtectedData.Protect(Encoding.UTF8.GetBytes(legacy),null,DataProtectionScope.CurrentUser));
        int before=fixtureRequests;
        ReloadTest();
        Expect(d.Offline && d.Watches.Single().Enabled, "Pre-source-selection profile must stay local");
        await Call<Task>("Scan");
        Expect(fixtureRequests==before && d.LastReport.Rows[0].State=="No coverage","Local migration must not send saved data");
        ResetTest();
        Console.WriteLine("PASS: an older local-only profile remains local across upgrade and scan.");
    }
    static async Task LiveChecks() {
        d.Quiet=true; d.Offline=false; d.Pause=true;
        var address = new Watch { Kind="Email", Value="test@example.com", Label="Test address" };
        d.Watches.Add(address);
        var noMatch = new Watch { Kind="Email", Value="intelcheck-"+Guid.NewGuid().ToString("N")+"@example.com", Label="Synthetic no-match" };
        d.Watches.Add(noMatch);
        d.Watches.Add(new Watch { Kind="Service", Value="dropbox.com", Label="Public catalog example" });
        d.Watches.Add(new Watch { Kind="Password", Value=Guid.NewGuid().ToString("N").ToUpperInvariant()+"ABCDEF01", Label="Random synthetic fingerprint" });
        await Call<Task>("Scan");
        foreach(var r in d.LastReport.Rows) Console.WriteLine(r.Source+" / "+r.State+" / "+r.Detail);
        Expect(d.LastReport.Checked==4 && d.LastReport.Rows.Single(x=>x.WatchId==noMatch.Id).Matches==0 &&
            d.Items.Any(f=>f.Kind=="Email" && f.DataClasses!=null && f.DataClasses.Length>0) && d.Items.Any(f=>f.Kind=="Service"),"Live provider contract");
        Console.WriteLine("PASS: live example email, no-match response, reported data types, public service catalog and padded range.");
        ResetTest();
    }
}
