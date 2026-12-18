using System;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Controls;

public partial class Studio {
    static TextBox EmailInput() {
        var box = new TextBox { MaxLength = 1024, IsUndoEnabled = false, IsReadOnlyCaretVisible = false };
        SpellCheck.SetIsEnabled(box, false);
        return box;
    }

    // Only the compatibility fingerprint leaves this method. Do not fetch
    // PasswordBox.Password, which creates an immutable plaintext string.
    static string ReadFingerprint(PasswordBox box, string label, out string error) {
        error = null;
        using (var secret = box.SecurePassword) {
            box.Clear();
            if (secret.Length == 0) { error = "Enter a password."; return null; }
            IntPtr pointer = IntPtr.Zero;
            char[] chars = new char[secret.Length];
            byte[] utf8 = null, digest = null;
            try {
                pointer = Marshal.SecureStringToGlobalAllocUnicode(secret);
                Marshal.Copy(pointer, chars, 0, chars.Length);
                if (label != null && label.Length == chars.Length) {
                    bool same = true;
                    for (int i = 0; i < chars.Length; ++i)
                        same &= char.ToUpperInvariant(label[i]) == char.ToUpperInvariant(chars[i]);
                    if (same) { error = "Use a different label. It will be visible on your dashboard."; return null; }
                }
                utf8 = Encoding.UTF8.GetBytes(chars);
                // Required by Pwned Passwords and the existing local .sha1 file format.
                using (var sha = SHA1.Create()) digest = sha.ComputeHash(utf8);
                return BitConverter.ToString(digest).Replace("-", "");
            } finally {
                Array.Clear(chars, 0, chars.Length);
                if (pointer != IntPtr.Zero) {
                    Marshal.Copy(chars, 0, pointer, chars.Length);
                    Marshal.ZeroFreeGlobalAllocUnicode(pointer);
                }
                if (utf8 != null) Array.Clear(utf8, 0, utf8.Length);
                if (digest != null) Array.Clear(digest, 0, digest.Length);
            }
        }
    }
}
