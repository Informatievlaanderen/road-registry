namespace RoadRegistry.ValueObjects;

using System.Globalization;
using System.Linq;

// What a caller may put in a text that is theirs to choose. Such a text is shown as it is in the portal, written to
// the dbase files of an extract and put in the subject of an email, and not every one of those escapes it. Naming
// what is allowed, rather than what is not, leaves out markup (< > &), encoded forms of it (% ;) and control
// characters without having to keep up with ways of writing them.
public static class SafeText
{
    private const string FreeTextPunctuation = " -_.,()'/:";
    private const string IdentifierPunctuation = "-_";

    // A spreadsheet reads a cell that starts with one of these as a formula, and the dbase files of an extract are
    // opened in one.
    private const string FormulaTriggers = "=+-@";

    public static bool IsFreeText(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        return value.All(character => IsLetterOrDigit(character) || FreeTextPunctuation.Contains(character))
               && !FormulaTriggers.Contains(value.TrimStart()[0]);
    }

    public static bool IsIdentifier(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return false;
        }

        return value.All(character => IsLetterOrDigit(character) || IdentifierPunctuation.Contains(character));
    }

    private static bool IsLetterOrDigit(char character)
    {
        // A letter with an accent can arrive as the letter followed by the accent on its own.
        return char.IsLetterOrDigit(character)
               || char.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark;
    }
}
