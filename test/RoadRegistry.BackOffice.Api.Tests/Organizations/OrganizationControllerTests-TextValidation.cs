namespace RoadRegistry.BackOffice.Api.Tests.Organizations;

using Api.Organizations;
using Core;
using FluentAssertions;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;

public partial class OrganizationControllerTests
{
    [Theory]
    [InlineData("<script>alert(1)</script>")]
    [InlineData("Random%20Bedrijf")]
    [InlineData("=cmd")]
    public async Task WhenCreatingWithUnsafeName_ThenValidationException(string name)
    {
        var act = () => Controller.Create(
            new OrganizationCreateParameters("XYZ", name, null, null),
            new CreateOrganizationValidator(),
            CancellationToken.None);

        (await act.Should().ThrowAsync<ValidationException>())
            .Which.Errors.Should().ContainSingle(x => x.ErrorCode == "NaamOngeldig");
    }

    [Theory]
    [InlineData("<XYZ>")]
    [InlineData("X/Y")]
    public async Task WhenCreatingWithUnsafeCode_ThenValidationException(string code)
    {
        var act = () => Controller.Create(
            new OrganizationCreateParameters(code, "Random Bedrijf", null, null),
            new CreateOrganizationValidator(),
            CancellationToken.None);

        (await act.Should().ThrowAsync<ValidationException>())
            .Which.Errors.Should().ContainSingle(x => x.ErrorCode == "CodeOngeldig");
    }

    [Fact]
    public async Task WhenCreatingWithPlainCodeAndName_ThenAccepted()
    {
        var result = await Controller.Create(
            new OrganizationCreateParameters("XYZ-1", "Random Bedrijf (Gent), afd. 2", null, null),
            new CreateOrganizationValidator(),
            CancellationToken.None);

        Assert.IsType<AcceptedResult>(result);
    }

    [Fact]
    public async Task WhenRenamingToUnsafeName_ThenValidationException()
    {
        var act = () => Controller.Rename(
            new OrganizationRenameParameters("<b>Random</b>"),
            "ABC",
            new RenameOrganizationValidator(),
            CancellationToken.None);

        (await act.Should().ThrowAsync<ValidationException>())
            .Which.Errors.Should().ContainSingle(x => x.ErrorCode == "NaamOngeldig");
    }

    [Fact]
    public async Task WhenChangingToUnsafeName_ThenValidationException()
    {
        var act = () => Controller.Change(
            new OrganizationChangeParameters { Name = "Random & co" },
            "ABC",
            new ChangeOrganizationValidator(),
            CancellationToken.None);

        (await act.Should().ThrowAsync<ValidationException>())
            .Which.Errors.Should().ContainSingle(x => x.ErrorCode == "NaamOngeldig");
    }
}
