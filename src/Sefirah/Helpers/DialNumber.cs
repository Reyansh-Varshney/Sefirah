using System.Text;

namespace Sefirah.Helpers;

internal static class DialNumber
{
    public static string? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;

        text = text.Trim();
        if (text.StartsWith("tel:", StringComparison.OrdinalIgnoreCase))
        {
            // Preserve a literal dial-pad #, which Uri would treat as a fragment.
            text = Uri.UnescapeDataString(text[4..].Split(';', 2)[0]);
        }

        var number = new StringBuilder();
        foreach (var character in text)
        {
            if (char.IsAsciiDigit(character) || character is '*' or '#' ||
                (character == '+' && number.Length == 0))
                number.Append(character);
            else if (!(char.IsWhiteSpace(character) || character is '-' or '.' or '(' or ')'))
                return null;
        }

        return number.Length == 0 || (number.Length == 1 && number[0] == '+')
            ? null
            : number.ToString();
    }
}
