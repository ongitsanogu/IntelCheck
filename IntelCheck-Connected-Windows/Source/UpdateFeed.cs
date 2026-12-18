using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("VerifyConnected")]

internal sealed class UpdateFeed {
    internal const string Releases = "https://github.com/ongitsanogu/IntelCheck/releases";
    const string Latest = "https://api.github.com/repos/ongitsanogu/IntelCheck/releases/latest";
    const string Installer = "IntelCheck-Setup.exe";
    const int MaxBytes = 64 * 1024 * 1024;
    internal static readonly Version Current = typeof(Studio).Assembly.GetName().Version;
    internal readonly string Tag, Digest;
    readonly int size;

    sealed class Release {
        public string tag_name { get; set; }
        public bool draft { get; set; }
        public bool prerelease { get; set; }
        public string body { get; set; }
        public Asset[] assets { get; set; }
    }
    sealed class Asset {
        public string name { get; set; }
        public string state { get; set; }
        public string digest { get; set; }
        public int size { get; set; }
    }
    UpdateFeed(string tag, string digest, int bytes) { Tag = tag; Digest = digest; size = bytes; }

    internal static bool Newer(string tag, Version installed) {
        Version version;
        return tag != null && Regex.IsMatch(tag, @"\Av[0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5}\z")
            && Version.TryParse(tag.Substring(1), out version) && tag == "v" + version.ToString(3)
            && version > installed;
    }

    internal static UpdateFeed Check(Version installed) {
        return Parse(Encoding.UTF8.GetString(Fetch(new Uri(Latest), 1024 * 1024)), installed);
    }
    internal static UpdateFeed Parse(string json, Version installed) {
        var r = new JavaScriptSerializer { RecursionLimit = 24 }.Deserialize<Release>(json);
        if (r == null || r.draft || r.prerelease || String.IsNullOrEmpty(r.tag_name)) throw new InvalidDataException();
        if (!Newer(r.tag_name, installed)) return null;
        var a = (r.assets ?? new Asset[0]).SingleOrDefault(x => x.name == Installer && x.state == "uploaded");
        var signature = Regex.Match(r.body ?? "", @"<!-- intelcheck-signature: ([A-Za-z0-9+/]{512}) -->");
        if (a == null || a.size <= 0 || a.size > MaxBytes || !signature.Success ||
            !Regex.IsMatch(a.digest ?? "", @"\Asha256:[0-9a-f]{64}\z")) throw new InvalidDataException();
        string digest = a.digest.Substring(7);
        byte[] message = Encoding.ASCII.GetBytes(Installer + "\n" + r.tag_name + "\n" + digest);
        using (var rsa = new RSACryptoServiceProvider())
        using (var reader = new StreamReader(typeof(Studio).Assembly.GetManifestResourceStream("UpdateKey.xml"))) {
            rsa.PersistKeyInCsp = false;
            rsa.FromXmlString(reader.ReadToEnd());
            if (!rsa.VerifyData(message, "SHA256", Convert.FromBase64String(signature.Groups[1].Value)))
                throw new InvalidDataException();
        }
        return new UpdateFeed(r.tag_name, digest, a.size);
    }
    internal void Verify(byte[] bytes) {
        using (var sha = SHA256.Create()) {
            if (bytes.Length != size || BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant() != Digest)
                throw new InvalidDataException();
        }
    }
    internal byte[] Download() {
        var bytes = Fetch(new Uri(Releases + "/download/" + Tag + "/" + Installer), size);
        Verify(bytes);
        return bytes;
    }
    internal static bool AssetHost(Uri uri) {
        return uri.IsAbsoluteUri && uri.Scheme == "https" && uri.IsDefaultPort && uri.UserInfo == "" &&
            (uri.Host == "release-assets.githubusercontent.com" || uri.Host == "objects.githubusercontent.com");
    }
    static byte[] Fetch(Uri uri, int limit) {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        for (int hop = 0; hop < 3; hop++) {
            var request = (HttpWebRequest)WebRequest.Create(uri);
            request.AllowAutoRedirect = false;
            request.UserAgent = "IntelCheck/" + Current.ToString(3);
            request.Timeout = request.ReadWriteTimeout = 15000;
            request.CachePolicy = new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
            using (var response = (HttpWebResponse)request.GetResponse()) {
                int status = (int)response.StatusCode;
                if (status == 302 || status == 307) {
                    Uri next;
                    if (uri.AbsoluteUri == Latest || !Uri.TryCreate(response.Headers["Location"], UriKind.Absolute, out next)
                        || !AssetHost(next)) throw new InvalidDataException();
                    uri = next;
                    continue;
                }
                if (status != 200 || response.ContentLength > limit) throw new InvalidDataException();
                using (var stream = response.GetResponseStream())
                using (var buffer = new MemoryStream()) {
                    byte[] block = new byte[32768];
                    int n;
                    while ((n = stream.Read(block, 0, block.Length)) > 0) {
                        if (buffer.Length + n > limit || clock.Elapsed.TotalSeconds > 90) throw new InvalidDataException();
                        buffer.Write(block, 0, n);
                    }
                    return buffer.ToArray();
                }
            }
        }
        throw new InvalidDataException();
    }
}
