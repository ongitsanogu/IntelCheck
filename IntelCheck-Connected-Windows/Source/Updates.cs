using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Controls;

public partial class Studio {
    StackPanel updatePanel;
    string updateStatus;
    bool updating;
    static readonly string UpdateFolder = Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData), "IntelCheck", "Updates");

    internal static bool UpdateDue(Profile profile, DateTime now) {
        long last = profile.UpdateTicks;
        return !profile.Offline && !profile.DisableUpdates &&
            (last <= 0 || last > now.Ticks || now.Ticks - last >= TimeSpan.TicksPerDay);
    }
    void InitUpdates() {
        if (!separateTray) return;
        ClearOldInstallers();
        IsVisibleChanged += delegate { AutoCheck(); };
        timer.Tick += delegate { AutoCheck(); };
    }
    async void AutoCheck() {
        if (separateTray && IsVisible && !locked && !quitting && !updating && UpdateDue(d, DateTime.UtcNow))
            await RunUpdate(false, true);
    }
    void UpdateCard() {
        if (updatePanel == null || tab != "Settings" || locked) return;
        var p = updatePanel;
        p.Children.Clear();
        p.Children.Add(T("IntelCheck " + UpdateFeed.Current.ToString(3), 18, White, true));
        bool available = UpdateFeed.Newer(d.UpdateTag, UpdateFeed.Current);
        p.Children.Add(T(d.Offline ? "Update checks are paused in Local files mode." :
            d.DisableUpdates ? "Automatic checks are off. You can check GitHub manually." :
            "Check GitHub daily while the window is open. You choose when to install.", 14, Grey));
        if (!d.Offline && available) p.Children.Add(T("IntelCheck " + d.UpdateTag + " is available.", 15, White, true));
        if (!d.Offline && updateStatus != null) p.Children.Add(T(updateStatus, 14, Grey));
        var buttons = new WrapPanel();
        if (!d.Offline && !updating) {
            if (available) buttons.Children.Add(Btn("Download and install", async () => await RunUpdate(true, false), true));
            AddBtn(buttons, "Check for updates", async () => await RunUpdate(false, false));
        }
        if (!updating) AddBtn(buttons, d.DisableUpdates ? "Enable automatic checks" : "Disable automatic checks", () => {
            if (!CanChange()) return;
            d.DisableUpdates = !d.DisableUpdates;
            Save(); UpdateCard(); AutoCheck();
        });
        AddBtn(buttons, "View releases", () => {
            try { Process.Start(UpdateFeed.Releases); }
            catch { System.Windows.MessageBox.Show(UpdateFeed.Releases, AppName); }
        });
        p.Children.Add(buttons);
    }
    async Task RunUpdate(bool install, bool automatic) {
        if (updating || d.Offline || locked || quitting || (install && !CanChange())) return;
        Profile owner = d;
        string wanted = d.UpdateTag;
        updating = true;
        updateStatus = "Checking GitHub…";
        UpdateCard();
        try {
            d.UpdateTicks = DateTime.UtcNow.Ticks;
            Save();
            var release = await Task.Run(() => UpdateFeed.Check(UpdateFeed.Current));
            if (quitting || d != owner || d.Offline) return;
            d.UpdateTag = release == null ? null : release.Tag;
            Save();
            updateStatus = release == null ? "You’re up to date." : null;
            if (release == null || locked || !IsVisible) return;
            if (!install || wanted != release.Tag) {
                if (automatic && !d.Quiet) NotifyAt("IntelCheck " + release.Tag + " is available", "Open Settings to install the update.", "Settings");
                return;
            }
            if (!CanChange() || !Confirm(this, "Update to " + release.Tag + "?",
                "IntelCheck will download and verify setup, close the app and tray, then open setup. Confirm in setup to finish. Your profile stays in place. Portable users will get a per-user installation.",
                "Download update")) return;
            if (quitting || d != owner || d.Offline || !CanChange()) return;
            updateStatus = "Downloading and verifying setup…";
            UpdateCard();
            byte[] bytes = await Task.Run(() => release.Download());
            if (quitting || d != owner || d.Offline || !IsVisible || !IsEnabled || !CanChange()) {
                updateStatus = "Installation paused. Choose Download and install to try again.";
                return;
            }
            OpenSetup(bytes, release);
            IntPtr trayWindow = FindWindow("IntelCheck.Personal.Tray.v1", null);
            if (trayWindow != IntPtr.Zero) PostMessage(trayWindow, 0x0010, IntPtr.Zero, IntPtr.Zero);
            ShutdownUi();
        } catch (InvalidDataException) {
            updateStatus = "Couldn’t verify this release. Nothing was installed.";
        } catch (Exception) {
            updateStatus = "Couldn’t complete the update request. Try again or view releases.";
        } finally {
            updating = false;
            if (d != owner || d.Offline) updateStatus = null;
            if (!quitting) UpdateCard();
        }
    }
    static void OpenSetup(byte[] bytes, UpdateFeed release) {
        string directory = Directory.CreateDirectory(Path.Combine(UpdateFolder, Guid.NewGuid().ToString("N"))).FullName;
        string exe = Path.Combine(directory, "IntelCheck-Setup.exe");
        using (var file = new FileStream(exe, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            file.Write(bytes, 0, bytes.Length);
        // Keep the verified file open against replacement through process creation.
        using (var file = File.Open(exe, FileMode.Open, FileAccess.Read, FileShare.Read)) {
            if (file.Length != bytes.Length) throw new InvalidDataException();
            using (var reader = new BinaryReader(file)) {
                release.Verify(reader.ReadBytes(bytes.Length));
                Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = directory }).Dispose();
            }
        }
    }
    static void ClearOldInstallers() {
        try {
            if (!Directory.Exists(UpdateFolder)) return;
            foreach (string dir in Directory.EnumerateDirectories(UpdateFolder)) {
                Guid id;
                if (!Guid.TryParseExact(Path.GetFileName(dir), "N", out id) ||
                    (File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0) continue;
                File.Delete(Path.Combine(dir, "IntelCheck-Setup.exe"));
                Directory.Delete(dir, false);
            }
        } catch (IOException) {} catch (UnauthorizedAccessException) {}
    }
}
