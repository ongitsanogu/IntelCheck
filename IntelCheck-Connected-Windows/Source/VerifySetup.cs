using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;

class VerifySetup {
    static void Expect(bool ok, string error) { if (!ok) throw new Exception(error); }
    static string Hash(string file) {
        using (var read = File.OpenRead(file))
        using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(read));
    }
    [STAThread] static void Main() {
        string root = Path.Combine(Path.GetTempPath(), "IntelCheck-install-" + Guid.NewGuid().ToString("N"));
        string dest = Path.Combine(root, "Mock Programs", "IntelCheck");
        string programs = Path.Combine(root, "Mock Start Menu");
        string exe = Path.Combine(dest, "IntelCheck.exe"), tray = Path.Combine(dest, "IntelCheck.Tray.exe");
        string profile = Path.Combine(dest, "profile.dat");
        Setup.Install(dest, programs);
        Expect(Hash(exe) == Hash("IntelCheck.exe") && Hash(tray) == Hash("IntelCheck.Tray.exe"), "Payload differs from build");
        Expect(File.Exists(Path.Combine(programs,"IntelCheck.lnk")) && File.Exists(Path.Combine(dest,"Privacy.txt")), "Missing shortcut or notice");
        Console.WriteLine("PASS: standalone installation in isolated folders, launcher, tray, notice and Start menu shortcut.");
        File.WriteAllText(profile, "fixture only");
        File.WriteAllText(tray, "previous tray");
        // Deny replacement of a later file so the earlier tray replacement must roll back.
        bool failed = false;
        using (var handle = File.Open(Path.Combine(dest, "Privacy.txt"), FileMode.Open, FileAccess.Read, FileShare.Read)) {
            try { Setup.Install(dest,programs); }
            catch (IOException) { failed = true; }
            catch (UnauthorizedAccessException) { failed = true; }
        }
        Expect(failed && File.ReadAllText(tray) == "previous tray" && Hash(exe) == Hash("IntelCheck.exe"), "Partial update was not rolled back");
        Setup.Install(dest, programs);
        Expect(Hash(tray) == Hash("IntelCheck.Tray.exe") && File.ReadAllText(profile) == "fixture only", "Update or profile preservation");
        Expect(!Directory.GetFiles(root,"*.tmp",SearchOption.AllDirectories).Any() && !Directory.GetFiles(root,"*.bak",SearchOption.AllDirectories).Any(), "Staging file cleanup");
        Console.WriteLine("PASS: interrupted update rollback, successful replacement and profile preservation.");
        string newer = Path.Combine(root,"IntelCheck.exe");
        var name = new AssemblyName("IntelCheck") { Version = new Version(100,0,0,0) };
        var assembly = AppDomain.CurrentDomain.DefineDynamicAssembly(name,System.Reflection.Emit.AssemblyBuilderAccess.Save,root);
        var module = assembly.DefineDynamicModule("app","IntelCheck.exe");
        module.DefineType("Dummy").CreateType(); assembly.Save("IntelCheck.exe");
        File.Copy(newer,exe,true);
        failed=false;
        try { Setup.Install(dest,programs); } catch (InvalidOperationException) { failed=true; }
        Expect(failed && Hash(exe)==Hash(newer), "Downgrade refusal");
        Console.WriteLine("PASS: newer-version protection.");
        foreach (var path in Directory.GetFiles(root,"*",SearchOption.AllDirectories)) File.Delete(path);
        Directory.Delete(programs); Directory.Delete(dest); Directory.Delete(Path.GetDirectoryName(dest)); Directory.Delete(root);
    }
}
