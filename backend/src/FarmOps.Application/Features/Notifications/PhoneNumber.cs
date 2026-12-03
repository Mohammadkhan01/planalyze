using System.Text.RegularExpressions;

namespace FarmOps.Application.Features.Notifications;

public static partial class PhoneNumber
{
    [GeneratedRegex(@"^\+[1-9]\d{7,14}$")]
    private static partial Regex E164();

    /// <summary>
    /// Turns what a person types into international form (+8801712345678), or null when it cannot be a phone number.
    /// A number starting with 0 gets the default country code; one starting with 00 is read as +.
    /// </summary>
    public static string? Normalize(string? raw, string? defaultCountryCode)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var kept = new string(raw.Where(c => char.IsAsciiDigit(c) || c == '+').ToArray());
        if (kept.Length == 0 || kept.LastIndexOf('+') > 0) return null;

        var code = new string((defaultCountryCode ?? "").Where(char.IsAsciiDigit).ToArray());
        if (kept.StartsWith("00", StringComparison.Ordinal)) kept = "+" + kept[2..];
        else if (!kept.StartsWith('+'))
        {
            if (code.Length == 0) return null;
            if (kept.StartsWith('0')) kept = "+" + code + kept[1..];
            else if (kept.StartsWith(code, StringComparison.Ordinal)) kept = "+" + kept;
            else return null;
        }
        return E164().IsMatch(kept) ? kept : null;
    }

    /// <summary>Hides all but the last four digits, for logs.</summary>
    public static string Mask(string phone) => phone.Length <= 4 ? "****" : new string('*', phone.Length - 4) + phone[^4..];
}
