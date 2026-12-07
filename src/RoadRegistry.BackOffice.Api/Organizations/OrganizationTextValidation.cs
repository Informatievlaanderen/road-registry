namespace RoadRegistry.BackOffice.Api.Organizations;

using System.Collections.Generic;
using FluentValidation;
using FluentValidation.Results;

// What the API accepts as the code and the name of an organization. It is asked here rather than in the validators
// of the commands, because those also see the organizations that come in from the Organisatieregister, whose names
// are not ours to refuse.
internal static class OrganizationTextValidation
{
    public static void ThrowIfInvalid(string? code = null, string? name = null)
    {
        var failures = new List<ValidationFailure>();

        if (!string.IsNullOrEmpty(code) && !SafeText.IsIdentifier(code))
        {
            failures.Add(new ValidationFailure("Code", "Code mag enkel letters, cijfers, - en _ bevatten.")
            {
                ErrorCode = "CodeOngeldig"
            });
        }

        if (!string.IsNullOrEmpty(name) && !SafeText.IsFreeText(name))
        {
            failures.Add(new ValidationFailure("Name", "Naam mag enkel letters, cijfers, spaties en de leestekens - _ . , ( ) ' / : bevatten, en mag niet beginnen met = + - of @.")
            {
                ErrorCode = "NaamOngeldig"
            });
        }

        if (failures.Count > 0)
        {
            throw new ValidationException(failures);
        }
    }
}
