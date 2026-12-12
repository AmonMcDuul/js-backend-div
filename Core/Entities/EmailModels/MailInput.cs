using System.Net.Mail;
using System.Text;

namespace Core.Entities.EmailModels
{
    /// <summary>
    /// Limits and cleaning for everything that ends up in an outgoing mail.
    /// The same rules are applied in model validation (400) and again right
    /// before sending, so a direct API call cannot get around them.
    /// </summary>
    public static class MailInput
    {
        public const int MaxSubjectLength = 300;
        public const int MaxBodyLength = 10_000;
        public const int MaxRequestBytes = 64 * 1024;

        private const int MaxAddressLength = 254;
        private const int MaxLocalPartLength = 64;
        private const string ForbiddenAddressChars = ",; <>()[]\"\\:";

        /// <summary>
        /// Accepts exactly one bare address (a@b.nl): no lists, display names,
        /// whitespace, control characters or dotless domains. The address as
        /// parsed by System.Net.Mail must equal the trimmed input.
        /// </summary>
        public static bool TryParseSingleAddress(string? input, out MailAddress? address)
        {
            address = null;
            if (string.IsNullOrWhiteSpace(input)) return false;

            var value = input.Trim();
            if (value.Length > MaxAddressLength) return false;
            if (value.Any(c => char.IsControl(c) || char.IsWhiteSpace(c) || ForbiddenAddressChars.Contains(c))) return false;

            var at = value.IndexOf('@');
            if (at <= 0 || at != value.LastIndexOf('@')) return false;
            if (at > MaxLocalPartLength) return false;

            var domain = value[(at + 1)..];
            if (!domain.Contains('.') || domain.StartsWith('.') || domain.EndsWith('.')) return false;

            if (!MailAddress.TryCreate(value, out var parsed)) return false;
            if (!string.Equals(parsed.Address, value, StringComparison.Ordinal)) return false;
            if (!string.IsNullOrEmpty(parsed.DisplayName)) return false;

            address = parsed;
            return true;
        }

        /// <summary>Subject: every control/line-break character becomes a space (no header injection).</summary>
        public static string CleanSubject(string subject)
        {
            var sb = new StringBuilder(subject.Length);
            foreach (var c in subject)
            {
                sb.Append(IsControlOrLineBreak(c) ? ' ' : c);
            }
            return sb.ToString().Trim();
        }

        /// <summary>Body: CRLF/CR become \n; of all control characters only \n and \t survive.</summary>
        public static string CleanBody(string body)
        {
            var normalized = body.Replace("\r\n", "\n").Replace('\r', '\n');
            var sb = new StringBuilder(normalized.Length);
            foreach (var c in normalized)
            {
                if (c == '\n' || c == '\t' || !IsControlOrLineBreak(c)) sb.Append(c);
            }
            return sb.ToString().Trim();
        }

        private static bool IsControlOrLineBreak(char c) =>
            char.IsControl(c) || c == (char)0x2028 || c == (char)0x2029 || c == (char)0x0085;
    }
}
