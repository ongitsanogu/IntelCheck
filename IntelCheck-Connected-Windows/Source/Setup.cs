using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using System.Collections.Generic;

// Standalone per-user installer. All payloads come from the installer itself.
public static class Setup {
    [DllImport("shell32.dll",CharSet=CharSet.Unicode)]
    static extern void SHChangeNotify(uint eventId, uint flags, [MarshalAs(UnmanagedType.LPWStr)] string item, IntPtr unused);

    static readonly Version Version = typeof(Setup).Assembly.GetName().Version;
    static readonly string[] Names = { "IntelCheck.Orbit.2.ico", "IntelCheck.Tray.exe", "Privacy.txt", "IntelCheck.exe" };
    sealed class InstallFile {
        public string Target, New, Backup;
        public bool Existing, Applied;
    }
    static bool Running(string name) {
        Mutex other;
        try {
            if (!Mutex.TryOpenExisting(name, out other)) return false;
            other.Dispose(); return true;
        } catch (UnauthorizedAccessException) { return true; }
    }

    static void CheckVersion(string exe) {
        if (!File.Exists(exe)) return;
        var current = AssemblyName.GetAssemblyName(exe);
        if (!string.Equals(current.Name, "IntelCheck", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The destination already contains a different program.");
        if (current.Version > Version) throw new InvalidOperationException("A newer IntelCheck version is already installed.");
    }

    static void WriteShortcut(string path, string exe, string icon) {
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        try {
            dynamic link = shell.CreateShortcut(path);
            try {
                link.TargetPath = exe;
                link.WorkingDirectory = Path.GetDirectoryName(exe);
                link.IconLocation = icon + ",0";
                link.Description = "IntelCheck";
                link.Save();
            } finally { Marshal.FinalReleaseComObject(link); }
        } finally { Marshal.FinalReleaseComObject(shell); }
    }

    public static void Install(string dest, string programs) {
        Directory.CreateDirectory(dest);
        Directory.CreateDirectory(programs);
        string exe = Path.Combine(dest, "IntelCheck.exe");
        string icon = Path.Combine(dest, "IntelCheck.Orbit.2.ico");
        CheckVersion(exe);
        string token = "." + Guid.NewGuid().ToString("N");
        var files = new List<InstallFile>();
        try {
            foreach (var name in Names) {
                string target = Path.Combine(dest, name);
                var file = new InstallFile { Target = target, New = target + token + ".tmp", Backup = target + token + ".bak" };
                files.Add(file);
                using (var payload = typeof(Setup).Assembly.GetManifestResourceStream(name)) {
                    if (payload == null || payload.Length == 0) throw new InvalidDataException("This installer is incomplete.");
                    using (var output = new FileStream(file.New, FileMode.CreateNew, FileAccess.Write)) payload.CopyTo(output);
                }
                if (name == "IntelCheck.exe" && AssemblyName.GetAssemblyName(file.New).Version != Version)
                    throw new InvalidDataException("The application version does not match the installer.");
            }
            var shortcut = new InstallFile { Target = Path.Combine(programs,"IntelCheck.lnk"),
                New = Path.Combine(programs,"IntelCheck" + token + ".lnk"), Backup = Path.Combine(programs,"IntelCheck" + token + ".bak") };
            files.Add(shortcut);
            WriteShortcut(shortcut.New, exe, icon);
            foreach (var file in files) {
                file.Existing = File.Exists(file.Target);
                if (file.Existing) File.Replace(file.New, file.Target, file.Backup);
                else File.Move(file.New, file.Target);
                file.Applied = true;
            }
        } catch {
            bool restored = true;
            foreach (var file in files.Where(f => f.Applied).Reverse()) {
                try {
                    if (file.Existing) File.Replace(file.Backup, file.Target, null);
                    else File.Delete(file.Target);
                } catch { restored = false; }
            }
            if (!restored) throw new IOException("Windows could not restore every previous file. Keep the .bak files, quit IntelCheck and rerun setup.");
            throw;
        } finally {
            foreach (var file in files) { try { File.Delete(file.New); } catch (IOException) {} catch (UnauthorizedAccessException) {} }
        }
        foreach (var file in files.Where(f => f.Existing)) {
            try { File.Delete(file.Backup); } catch (IOException) {} catch (UnauthorizedAccessException) {}
        }
        SHChangeNotify(0x2000,5,exe,IntPtr.Zero);
        SHChangeNotify(0x2000,5,Path.Combine(programs, "IntelCheck.lnk"),IntPtr.Zero);
    }

    [STAThread] public static void Main() {
        const string title = "IntelCheck setup";
        try {
            string dest = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","IntelCheck");
            string exe = Path.Combine(dest, "IntelCheck.exe");
            CheckVersion(exe);
            string action = File.Exists(exe) ? "Update" : "Install";
            if (MessageBox.Show(action + " IntelCheck " + Version.ToString(3) + " for this Windows account?\n\n" + dest +
                "\n\nYour existing watchlist and settings will be kept.", title, MessageBoxButtons.OKCancel, MessageBoxIcon.Information) != DialogResult.OK) return;
            // Give the previous UI and tray a moment to release their single-instance locks.
            for (int retry = 0; retry < 20 && (Running(@"Local\IntelCheck.Personal") ||
                Running(@"Local\IntelCheck.Personal.Tray.v1")); retry++) Thread.Sleep(100);
            while (Running(@"Local\IntelCheck.Personal") || Running(@"Local\IntelCheck.Personal.Tray.v1")) {
                if (MessageBox.Show("Choose Quit from the IntelCheck tray menu, then select Retry.", title,
                    MessageBoxButtons.RetryCancel, MessageBoxIcon.Information) != DialogResult.Retry) return;
            }
            bool first;
            using (var installLock = new Mutex(true, @"Local\IntelCheck.Personal.Setup", out first)) {
                if (!first) throw new InvalidOperationException("Another IntelCheck installer is already running.");
                Install(dest, Environment.GetFolderPath(Environment.SpecialFolder.Programs));
            }
            Process.Start(exe);
        } catch (Exception e) {
            MessageBox.Show("Setup could not finish.\n\n" + e.Message, title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            Environment.ExitCode = 1;
        }
    }
}
