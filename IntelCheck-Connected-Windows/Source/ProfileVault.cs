using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Security.Cryptography;
using System.Web.Script.Serialization;
using Windows.Security.Cryptography;
using Windows.Security.Cryptography.Core;
using Windows.Storage.Streams;

// File layout: versioned magic, little-endian wrapped-key length, DPAPI-wrapped
// AES key, 96-bit nonce, 128-bit tag, ciphertext. Authenticate the full header.
// Every save gets a new 256-bit key, even when the profile has not changed.
internal static class ProfileVault {
    static readonly byte[] Magic = Encoding.ASCII.GetBytes("IntelCheck.GCM\x01");
    const int NonceLength = 12, TagLength = 16;
    static readonly Encoding Utf8 = new UTF8Encoding(false, true);

    static byte[] Copy(IBuffer buffer) {
        byte[] bytes;
        CryptographicBuffer.CopyToByteArray(buffer, out bytes);
        return bytes;
    }

    static byte[] ReadBytes(BinaryReader input, int count) {
        byte[] value = input.ReadBytes(count);
        if (value.Length != count) throw new InvalidDataException();
        return value;
    }

    static SymmetricKeyAlgorithmProvider Algorithm() {
        return SymmetricKeyAlgorithmProvider.OpenAlgorithm(SymmetricAlgorithmNames.AesGcm);
    }

    static byte[] Seal(byte[] clear) {
        var keyBuffer = CryptographicBuffer.GenerateRandom(32);
        var nonce = CryptographicBuffer.GenerateRandom(NonceLength);
        var key = Algorithm().CreateSymmetricKey(keyBuffer);
        byte[] raw = Copy(keyBuffer);
        byte[] wrapped;
        try { wrapped = ProtectedData.Protect(raw, Magic, DataProtectionScope.CurrentUser); }
        finally { Array.Clear(raw, 0, raw.Length); }
        using (var stream = new MemoryStream())
        using (var output = new BinaryWriter(stream)) {
            output.Write(Magic);
            output.Write(wrapped.Length);
            output.Write(wrapped);
            output.Write(Copy(nonce));
            var header = CryptographicBuffer.CreateFromByteArray(stream.ToArray());
            var result = CryptographicEngine.EncryptAndAuthenticate(key, CryptographicBuffer.CreateFromByteArray(clear), nonce, header);
            if (result.AuthenticationTag.Length != TagLength) throw new CryptographicException();
            output.Write(Copy(result.AuthenticationTag));
            output.Write(Copy(result.EncryptedData));
            return stream.ToArray();
        }
    }

    static byte[] Open(byte[] file) {
        using (var stream = new MemoryStream(file, false))
        using (var input = new BinaryReader(stream)) {
            if (!ReadBytes(input, Magic.Length).SequenceEqual(Magic)) throw new InvalidDataException();
            int size = input.ReadInt32();
            if (size < 1 || size > 65536 || stream.Length - stream.Position <= size + NonceLength + TagLength)
                throw new InvalidDataException();
            byte[] wrapped = ReadBytes(input, size);
            var nonce = CryptographicBuffer.CreateFromByteArray(ReadBytes(input, NonceLength));
            var header = CryptographicBuffer.CreateFromByteArray(file.Take((int)stream.Position).ToArray());
            var tag = CryptographicBuffer.CreateFromByteArray(ReadBytes(input, TagLength));
            var ciphertext = CryptographicBuffer.CreateFromByteArray(ReadBytes(input, (int)(stream.Length - stream.Position)));
            byte[] raw = ProtectedData.Unprotect(wrapped, Magic, DataProtectionScope.CurrentUser);
            try {
                if (raw.Length != 32) throw new CryptographicException();
                var key = Algorithm().CreateSymmetricKey(CryptographicBuffer.CreateFromByteArray(raw));
                return Copy(CryptographicEngine.DecryptAndAuthenticate(key, ciphertext, nonce, tag, header));
            } finally { Array.Clear(raw, 0, raw.Length); }
        }
    }

    sealed class OldProfile {
        public OldItem[] Watches { get; set; }
        public string PhoneKey { get; set; }
    }
    sealed class OldItem { public string Value { get; set; } }

    internal static Profile Load(string path, JavaScriptSerializer json, out bool legacy) {
        var bytes = File.ReadAllBytes(path);
        legacy = !bytes.Take(Magic.Length).SequenceEqual(Magic);
        byte[] clear = null;
        try {
            // Old profiles must independently pass Windows DPAPI authentication.
            clear = legacy ? ProtectedData.Unprotect(bytes, null, DataProtectionScope.CurrentUser) : Open(bytes);
            string payload = Utf8.GetString(clear);
            Profile data = json.Deserialize<Profile>(payload);
            if (data == null || data.Watches == null || data.Items == null) throw new InvalidDataException();
            if (legacy) {
                var old = json.Deserialize<OldProfile>(payload);
                if ((old.Watches == null ? 0 : old.Watches.Length) != data.Watches.Count) throw new InvalidDataException();
                for (int i = 0; i < data.Watches.Count; i++) data.Watches[i].Value = old.Watches[i].Value;
                data.PhoneKey = old.PhoneKey;
            }
            return data;
        } catch (Exception ex) {
            throw new InvalidDataException("IntelCheck could not authenticate or read this profile. Use the original Windows account and the latest app version. The saved file was left unchanged.", ex);
        } finally { if (clear != null) Array.Clear(clear, 0, clear.Length); }
    }

    internal static void Save(string path, Profile data, JavaScriptSerializer json) {
        var text = json.Serialize(data);
        var clear = Utf8.GetBytes(text);
        byte[] sealedBytes;
        try { sealedBytes = Seal(clear); }
        finally { Array.Clear(clear, 0, clear.Length); }
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        var pending = path + ".tmp";
        try {
            using (var stream = new FileStream(pending, FileMode.Create, FileAccess.Write, FileShare.None)) {
                stream.Write(sealedBytes, 0, sealedBytes.Length);
                stream.Flush(true);
            }
            if (File.Exists(path)) File.Replace(pending, path, null);
            else File.Move(pending, path);
        } finally { if (File.Exists(pending)) File.Delete(pending); }
    }
}

// Long-lived watch objects and profile JSON hold Windows-protected values, not
// bare email addresses, password fingerprints or provider keys.
internal static class PrivateValue {
    static readonly byte[] Context = Encoding.UTF8.GetBytes("IntelCheck.PrivateValue.v1");
    internal static string Protect(string value) {
        if (value == null) return null;
        var clear = Encoding.UTF8.GetBytes(value);
        try { return Convert.ToBase64String(ProtectedData.Protect(clear, Context, DataProtectionScope.CurrentUser)); }
        finally { Array.Clear(clear, 0, clear.Length); }
    }
    internal static string Read(string encoded) {
        if (encoded == null) return null;
        var clear = ProtectedData.Unprotect(Convert.FromBase64String(encoded), Context, DataProtectionScope.CurrentUser);
        try { return Encoding.UTF8.GetString(clear); }
        finally { Array.Clear(clear, 0, clear.Length); }
    }
}
