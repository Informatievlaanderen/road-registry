namespace RoadRegistry.BackOffice.Api.Extracten;

using FluentValidation;
using RoadRegistry.Infrastructure;
using ValueObjects.ProblemCodes;

public static class ExtractBeschrijvingValidation
{
    // The one place that says what the description of a new extract may be, for every way of requesting one. It is
    // deliberately not a rule of ExtractDescription itself: that type also carries the descriptions of extracts that
    // exist already and the one read back from an upload, and those were never held to this.
    public static IRuleBuilderOptions<T, string> ValidExtractBeschrijving<T>(this IRuleBuilderInitial<T, string> rule)
    {
        return rule
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .WithProblemCode(ProblemCode.Extract.BeschrijvingIsRequired)
            .MaximumLength(ExtractDescription.MaxLength)
            .WithProblemCode(ProblemCode.Extract.BeschrijvingTooLong)
            .Must(SafeText.IsFreeText)
            .WithProblemCode(ProblemCode.Extract.BeschrijvingInvalid);
    }
}
