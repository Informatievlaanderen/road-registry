namespace RoadRegistry.BackOffice.Api.Tests;

using FluentAssertions;

public class SafeTextTests
{
    [Theory]
    [InlineData("description")]
    [InlineData("Sint-Genesius-Rode referentie 12")]
    [InlineData("Café (Gent): fase 1/2, 's morgens_v2.")]
    [InlineData("Café")]
    [InlineData("a - b")]
    public void FreeTextAcceptsLettersDigitsAndPlainPunctuation(string value)
    {
        SafeText.IsFreeText(value).Should().BeTrue();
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
    public void IdentifierRefusesAnythingElse(string value)
    {
        SafeText.IsIdentifier(value).Should().BeFalse();
    }
}
