using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;

// Supported public mailbox syntax. Validation is local and does not assert ownership or delivery.
public static class EmailAddress {
    static readonly HashSet<string> Endings = LoadEndings();
    static HashSet<string> LoadEndings() {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using (var stream = typeof(EmailAddress).Assembly.GetManifestResourceStream("IanaTlds.txt"))
        using (var reader = new StreamReader(stream, Encoding.ASCII)) {
            string line;
            while ((line = reader.ReadLine()) != null)
                if (line.Length > 0 && line[0] != '#') set.Add(line.Trim());
        }
        if (!set.Contains("COM") || set.Count < 1000) throw new InvalidDataException("Incomplete domain list.");
        return set;
    }

    public static bool TryNormalize(string input, out string address, out string error) {
        address = null;
        error = "Enter an email address like name@example.com.";
        if (input == null || input.Length > 1024) return false;
        string value = input.Trim(' ');
        int at = value.IndexOf('@');
        if (at < 1 || at != value.LastIndexOf('@') || at == value.Length - 1) return false;
        string local = value.Substring(0, at);
        string domain = value.Substring(at + 1);
        error = "Check the part before @. Use up to 64 English letters, numbers or email punctuation. Dots must separate text.";
        if (local.Length > 64 || local.StartsWith(".") || local.EndsWith(".") || local.Contains("..") ||
            !Regex.IsMatch(local, @"\A[A-Za-z0-9.!#$%&'*+/=?^_`{|}~-]+\z")) return false;

        error = "Check the domain after @. Use a domain like example.com without spaces, symbols or empty sections.";
        var labels = domain.Split('.');
        if (labels.Length < 2) return false;
        var idn = new IdnMapping { UseStd3AsciiRules = true };
        try {
            for (int i = 0; i < labels.Length; i++) {
                string label = labels[i].Normalize(NormalizationForm.FormC);
                if (!ValidLabel(label)) return false;
                string encoded = idn.GetAscii(label).ToLowerInvariant();
                if (encoded.Length > 63 || !Regex.IsMatch(encoded, @"\A[a-z0-9-]+\z")) return false;
                // Validate existing A-labels too, including their decoded characters.
                if (encoded.StartsWith("xn--", StringComparison.Ordinal)) {
                    string decoded = idn.GetUnicode(encoded);
                    if (!ValidLabel(decoded) || !string.Equals(idn.GetAscii(decoded), encoded, StringComparison.OrdinalIgnoreCase)) return false;
                }
                labels[i] = encoded;
            }
        } catch (ArgumentException) { return false; }
        domain = string.Join(".", labels);
        if (domain.Length > 253 || at + 1 + domain.Length > 254) {
            error = "This email address is too long. Use up to 254 characters after domain conversion.";
            return false;
        }
        if (!Endings.Contains(labels[labels.Length - 1])) {
            error = "Unrecognized domain ending. Check the spelling after the last dot.";
            return false;
        }
        address = local + "@" + domain;
        error = null;
        return true;
    }

    static bool ValidLabel(string value) {
        return value.Length > 0 && value[0] != '-' && value[value.Length - 1] != '-' &&
            Regex.IsMatch(value, @"\A[\p{L}\p{Nd}][\p{L}\p{Nd}\p{M}-]*\z");
    }
}

public sealed class InvalidEmailException : FormatException {
    public InvalidEmailException(string message) : base(message) {}
}
