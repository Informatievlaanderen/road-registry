namespace RoadRegistry.BackOffice.Api.Tests;

using FluentAssertions;

public class SafeTextTests
{
    [Theory]
    [InlineData("description")]
    [InlineData("Sint-Genesius-Rode referentie 12")]
    [InlineData("Café (Gent): fase 1/2, 's morgens_v2.")]
    [InlineData("a - b")]
    [InlineData("Cafe\u0301")]
    [InlineData("a\u0301\u0302b")]
    public void FreeTextAcceptsLettersDigitsAndPlainPunctuation(string value)
    {
        SafeText.IsFreeText(value).Should().BeTrue();
    }

    [Theory]
    [InlineData("\u0301abc")]
    [InlineData("a \u0301b")]
    [InlineData("1\u0301")]
    [InlineData("a.\u0301")]
    public void FreeTextRefusesAnAccentWithoutALetterBeforeIt(string value)
    {
        SafeText.IsFreeText(value).Should().BeFalse();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("<script>alert(1)</script>")]
    [InlineData("a > b")]
    [InlineData("a%20b")]
    [InlineData("%3Cscript%3E")]
    [InlineData("&lt;script&gt;")]
    [InlineData("a;b")]
    [InlineData("a\"b")]
    [InlineData("a\\b")]
    [InlineData("a\tb")]
    [InlineData("a\r\nb")]
    [InlineData("a=b")]
    [InlineData("＜script＞")]
    public void FreeTextRefusesMarkupEncodedFormsAndControlCharacters(string value)
    {
        SafeText.IsFreeText(value).Should().BeFalse();
    }

    [Theory]
    [InlineData("=1+1")]
    [InlineData("+1")]
    [InlineData("-1")]
    [InlineData("@SUM(A1)")]
    [InlineData("  -1")]
    public void FreeTextRefusesWhatASpreadsheetReadsAsAFormula(string value)
    {
        SafeText.IsFreeText(value).Should().BeFalse();
    }

    [Theory]
    [InlineData("external-request-id-1")]
    [InlineData("GRB_12345")]
    [InlineData("0d8a4b0d6f5c4a1e9b1d2c3e4f5a6b7c")]
    public void IdentifierAcceptsLettersDigitsHyphenAndUnderscore(string value)
    {
        SafeText.IsIdentifier(value).Should().BeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("a b")]
    [InlineData("a.b")]
    [InlineData("a/b")]
    [InlineData("<a>")]
    [InlineData("a%20b")]
    [InlineData("\u0301abc")]
    [InlineData("a\u0301bc")]
    public void IdentifierRefusesAnythingElse(string value)
    {
        SafeText.IsIdentifier(value).Should().BeFalse();
    }
}
