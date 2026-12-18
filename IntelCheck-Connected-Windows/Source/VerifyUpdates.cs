using System;
using System.IO;
using System.Linq;
using System.Windows.Controls;

partial class Verify {
    static void UpdateChecks() {
        var now = DateTime.UtcNow;
        var profile = new Profile();
        Expect(!Studio.UpdateDue(profile, now), "Local mode must skip updates");
        profile.Offline = false;
        Expect(Studio.UpdateDue(profile, now), "First online check");
        profile.UpdateTicks = now.Ticks;
        Expect(!Studio.UpdateDue(profile, now.AddHours(23)) && Studio.UpdateDue(profile, now.AddDays(1)), "Daily update interval");
        profile.DisableUpdates = true;
        Expect(!Studio.UpdateDue(profile, now.AddDays(2)), "Respect opt-out");

        var current = new Version(3, 2, 0, 0);
        foreach (var invalid in new[] { null, "v3.2.0", "v3.1.9", "v3.3.0-beta", "v3.3", "v03.3.0", "v3.3.0/extra" })
            Expect(!UpdateFeed.Newer(invalid, current), "Invalid or stale release " + invalid);
        Expect(UpdateFeed.Newer("v3.10.0", current), "Compare version numbers");
        foreach (var url in new[] { "http://release-assets.githubusercontent.com/", "https://release-assets.githubusercontent.com.example.org/",
            "https://user@objects.githubusercontent.com/", "https://example.org/", "https://objects.githubusercontent.com:9443/" })
            Expect(!UpdateFeed.AssetHost(new Uri(url)), "Blocked redirect " + url);
        Expect(UpdateFeed.AssetHost(new Uri("https://release-assets.githubusercontent.com/example")), "GitHub asset CDN");
        string release = "{\"tag_name\":\"v3.3.0\",\"assets\":[{\"name\":\"IntelCheck-Setup.exe\",\"state\":\"uploaded\",\"size\":1,\"digest\":\"sha256:" +
            new string('0', 64) + "\"}],\"body\":\"<!-- intelcheck-signature: " + new string('A',512) + " -->\"}";
        Expect(UpdateFeed.Parse(release, new Version(4,0,0)) == null, "Ignore older release");
        foreach (string bad in new[] { release, release.Replace("intelcheck-signature","missing"), release.Replace("Setup.exe","Other.exe"),
            release.Replace("\"size\":1","\"size\":999999999"),release.Replace("{\"tag_name\"", "{\"prerelease\":true,\"tag_name\"") }) {
            try { UpdateFeed.Parse(bad,current); throw new Exception("Accepted invalid update"); }
            catch (InvalidDataException) {}
        }
        Call<object>("Go","Settings"); w.UpdateLayout();
        Press(w, "Disable automatic checks");
        Expect(d.DisableUpdates, "Update preference disabled");
        Press(w, "Enable automatic checks"); w.UpdateLayout();
        Expect(!d.DisableUpdates && Walk(w).OfType<Button>().Any(b => Equals(b.Content,"Check for updates")) == !d.Offline,
            "Respect source selection");
        Call<object>("Go","Overview");
        Console.WriteLine("Update policy, signature rejection and Settings checks passed.");
    }

    // Simulate a pre-3.2 client. Never launch the downloaded file.
    static void VerifyPublishedUpdate() {
        System.Net.ServicePointManager.SecurityProtocol = System.Net.SecurityProtocolType.Tls12;
        var release = UpdateFeed.Check(new Version(3,1,0));
        Expect(release != null && release.Tag == "v" + UpdateFeed.Current.ToString(3), "Expected current release");
        byte[] bytes = release.Download();
        bytes[0] ^= 1;
        try { release.Verify(bytes); throw new Exception("Accepted altered setup"); }
        catch (InvalidDataException) {}
        Console.WriteLine("Verified public " + release.Tag + " and rejected a modified download. SHA256 " + release.Digest);
    }
}
