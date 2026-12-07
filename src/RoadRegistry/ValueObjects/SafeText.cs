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

        if (FormulaTriggers.Contains(value.TrimStart()[0]))
        {
            return false;
        }

        // A letter with an accent can arrive as the letter followed by the accent on its own. Anywhere else such a
        // mark has no letter to belong to, and would sit unseen on whatever comes before it.
        var followsLetter = false;
        foreach (var character in value)
        {
            if (char.IsLetter(character))
            {
                followsLetter = true;
            }
            else if (char.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark)
            {
                if (!followsLetter)
                {
                    return false;
                }
            }
            else if (char.IsDigit(character) || FreeTextPunctuation.Contains(character))
            {
                followsLetter = false;
            }
            else
            {
                return false;
            }
        }

        return true;
    }

    public static bool IsIdentifier(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return false;
        }

        return value.All(character => char.IsLetterOrDigit(character) || IdentifierPunctuation.Contains(character));
    }
}
