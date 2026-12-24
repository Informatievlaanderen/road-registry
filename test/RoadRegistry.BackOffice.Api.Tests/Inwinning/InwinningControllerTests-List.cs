namespace RoadRegistry.BackOffice.Api.Tests.Inwinning;

using System.Security.Claims;
using Abstractions.Extracts.V2;
using Api.Infrastructure.Authentication;
using Api.Infrastructure.Extensions;
using Api.Inwinning;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Moq;
using RoadRegistry.Extracts.Schema;
using System.Linq;
using ExtractListItem = Abstractions.Extracts.V2.ExtractListItem;

public partial class InwinningControllerTests
{
    [Fact]
    public async Task WhenListingInwinningExtracten_ThenFilteredByOrganizationCode()
    {
        // Arrange
        Mediator
            .Setup(x => x.Send(new InwinningExtractListRequest(TestOrgCode), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExtractListResponse { Items = [new ExtractListItem()] });

        // Act
        var result = await Controller.ListInwinningExtracten();

        // Assert
        var okObjectResult = Assert.IsType<OkObjectResult>(result);
        var responseObject = Assert.IsType<InwinningExtractsListResponse>(okObjectResult.Value);

        responseObject.Items.Count.Should().Be(1);
    }

    [Fact]
    public async Task WhenListingInwinningExtractenAsDigitaalVlaanderenAdmin_ThenNoFilter()
    {
        // Arrange
        var controller = BuildController(
            new Claim("vo_orgcode", OrganizationOvoCode.DigitaalVlaanderen),
            new Claim(RoadRegistryClaim.ClaimType, RoadRegistryClaim.ConvertRoleToClaimValue(RoadRegistryRoles.Admin)));

        Mediator
            .Setup(x => x.Send(new InwinningExtractListRequest(null), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExtractListResponse { Items = [new ExtractListItem(), new ExtractListItem()] });

        // Act
        var result = await controller.ListInwinningExtracten();

        // Assert
        var okObjectResult = Assert.IsType<OkObjectResult>(result);
        var responseObject = Assert.IsType<InwinningExtractsListResponse>(okObjectResult.Value);

        responseObject.Items.Count.Should().Be(2);
    }

    [Fact]
    public async Task WhenListingInwinningExtractenAsDigitaalVlaanderenAdminByOvoCodeClaim_ThenNoFilter()
    {
        // Arrange
        // ACM/IDM hands the OVO-code over in 'vo_ovocode' for some clients and in 'vo_orgcode' for others.
        var controller = BuildController(
            new Claim("vo_ovocode", OrganizationOvoCode.DigitaalVlaanderen),
            new Claim("vo_orgcode", TestOrgCode),
            new Claim(RoadRegistryClaim.ClaimType, RoadRegistryClaim.ConvertRoleToClaimValue(RoadRegistryRoles.Admin)));

        Mediator
            .Setup(x => x.Send(new InwinningExtractListRequest(null), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExtractListResponse { Items = [new ExtractListItem(), new ExtractListItem()] });

        // Act
        var result = await controller.ListInwinningExtracten();

        // Assert
        var okObjectResult = Assert.IsType<OkObjectResult>(result);
        var responseObject = Assert.IsType<InwinningExtractsListResponse>(okObjectResult.Value);

        responseObject.Items.Count.Should().Be(2);
    }

    [Fact]
    public async Task WhenListingInwinningExtractenAsDigitaalVlaanderenEditor_ThenFilteredByOrganizationCode()
    {
        // Arrange
        var controller = BuildController(
            new Claim("vo_orgcode", OrganizationOvoCode.DigitaalVlaanderen),
            new Claim(RoadRegistryClaim.ClaimType, RoadRegistryClaim.ConvertRoleToClaimValue(RoadRegistryRoles.Editor)));

        Mediator
            .Setup(x => x.Send(new InwinningExtractListRequest(OrganizationOvoCode.DigitaalVlaanderen), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExtractListResponse { Items = [new ExtractListItem()] });

        // Act
        var result = await controller.ListInwinningExtracten();

        // Assert
        var okObjectResult = Assert.IsType<OkObjectResult>(result);
        var responseObject = Assert.IsType<InwinningExtractsListResponse>(okObjectResult.Value);

        responseObject.Items.Count.Should().Be(1);
    }

    [Fact]
    public async Task WhenListingInwinningExtractenAsAdminOfAnotherOrganization_ThenFilteredByOrganizationCode()
    {
        // Arrange
        var controller = BuildController(
            new Claim("vo_orgcode", TestOrgCode),
            new Claim(RoadRegistryClaim.ClaimType, RoadRegistryClaim.ConvertRoleToClaimValue(RoadRegistryRoles.Admin)));

        Mediator
            .Setup(x => x.Send(new InwinningExtractListRequest(TestOrgCode), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExtractListResponse { Items = [new ExtractListItem()] });

        // Act
        var result = await controller.ListInwinningExtracten();

        // Assert
        var okObjectResult = Assert.IsType<OkObjectResult>(result);
        var responseObject = Assert.IsType<InwinningExtractsListResponse>(okObjectResult.Value);

        responseObject.Items.Count.Should().Be(1);
    }

    // The delivery was approved and then refused by the road network. The uploader is not the one who corrects that,
    // so it stays 'approved' for them; Digitaal Vlaanderen, who is mailed about it and does correct it, is told it
    // was rejected.
    [Fact]
    public async Task WhenADeliveryFailedProcessing_ThenTheUploaderSeesItAsAcceptedPendingProcessing()
    {
        // Arrange
        Mediator
            .Setup(x => x.Send(new InwinningExtractListRequest(TestOrgCode), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExtractListResponse
            {
                Items = [new ExtractListItem { UploadStatus = nameof(ExtractUploadStatus.ProcessingFailed) }]
            });

        // Act
        var result = await Controller.ListInwinningExtracten();

        // Assert
        var responseObject = Assert.IsType<InwinningExtractsListResponse>(Assert.IsType<OkObjectResult>(result).Value);

        responseObject.Items.Single().UploadStatus.Should().Be(ExtractUploadStatusExtensions.AcceptedPendingProcessing);
    }

    [Fact]
    public async Task WhenADeliveryFailedProcessing_ThenDigitaalVlaanderenSeesItAsRejected()
    {
        // Arrange
        var controller = BuildController(
            new Claim("vo_orgcode", OrganizationOvoCode.DigitaalVlaanderen),
            new Claim(RoadRegistryClaim.ClaimType, RoadRegistryClaim.ConvertRoleToClaimValue(RoadRegistryRoles.Admin)));

        Mediator
            .Setup(x => x.Send(new InwinningExtractListRequest(null), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExtractListResponse
            {
                Items = [new ExtractListItem { UploadStatus = nameof(ExtractUploadStatus.ProcessingFailed) }]
            });

        // Act
        var result = await controller.ListInwinningExtracten();

        // Assert
        var responseObject = Assert.IsType<InwinningExtractsListResponse>(Assert.IsType<OkObjectResult>(result).Value);

        responseObject.Items.Single().UploadStatus.Should().Be(nameof(ExtractUploadStatus.ProcessingFailed));
    }

    // Not tied to the administrator role: everyone at Digitaal Vlaanderen sees the delivery for what it is.
    [Fact]
    public async Task WhenADeliveryFailedProcessing_ThenADigitaalVlaanderenEditorSeesItAsRejected()
    {
        // Arrange
        var controller = BuildController(
            new Claim("vo_orgcode", OrganizationOvoCode.DigitaalVlaanderen),
            new Claim(RoadRegistryClaim.ClaimType, RoadRegistryClaim.ConvertRoleToClaimValue(RoadRegistryRoles.Editor)));

        Mediator
            .Setup(x => x.Send(new InwinningExtractListRequest(OrganizationOvoCode.DigitaalVlaanderen), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExtractListResponse
            {
                Items = [new ExtractListItem { UploadStatus = nameof(ExtractUploadStatus.ProcessingFailed) }]
            });

        // Act
        var result = await controller.ListInwinningExtracten();

        // Assert
        var responseObject = Assert.IsType<InwinningExtractsListResponse>(Assert.IsType<OkObjectResult>(result).Value);

        responseObject.Items.Single().UploadStatus.Should().Be(nameof(ExtractUploadStatus.ProcessingFailed));
    }

    // Once Datavalidatie approved a delivery for the extract, the uploader has nothing left to do for it until it is
    // closed - whatever became of the upload that is the latest one now.
    [Theory]
    [InlineData(nameof(ExtractUploadStatus.Processing))]
    [InlineData(nameof(ExtractUploadStatus.AutomaticValidationFailed))]
    [InlineData(nameof(ExtractUploadStatus.AutomaticValidationSucceeded))]
    [InlineData(nameof(ExtractUploadStatus.ManualValidationFailed))]
    [InlineData(nameof(ExtractUploadStatus.ProcessingFailed))]
    public async Task WhenTheExtractIsApprovedAndOpen_ThenTheUploaderSeesItAsAcceptedPendingProcessing(string uploadStatus)
    {
        // Arrange
        Mediator
            .Setup(x => x.Send(new InwinningExtractListRequest(TestOrgCode), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExtractListResponse
            {
                Items = [new ExtractListItem { UploadStatus = uploadStatus, Approved = true, Closed = false }]
            });

        // Act
        var result = await Controller.ListInwinningExtracten();

        // Assert
        var responseObject = Assert.IsType<InwinningExtractsListResponse>(Assert.IsType<OkObjectResult>(result).Value);

        responseObject.Items.Single().UploadStatus.Should().Be(ExtractUploadStatusExtensions.AcceptedPendingProcessing);
        responseObject.Items.Single().Goedgekeurd.Should().BeTrue();
    }

    [Theory]
    [InlineData(nameof(ExtractUploadStatus.Accepted))]
    [InlineData(nameof(ExtractUploadStatus.AutomaticValidationFailed))]
    public async Task WhenTheExtractIsApprovedAndClosed_ThenTheUploaderSeesTheStatusAsItIs(string uploadStatus)
    {
        // Arrange
        Mediator
            .Setup(x => x.Send(new InwinningExtractListRequest(TestOrgCode), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExtractListResponse
            {
                Items = [new ExtractListItem { UploadStatus = uploadStatus, Approved = true, Closed = true }]
            });

        // Act
        var result = await Controller.ListInwinningExtracten();

        // Assert
        var responseObject = Assert.IsType<InwinningExtractsListResponse>(Assert.IsType<OkObjectResult>(result).Value);

        responseObject.Items.Single().UploadStatus.Should().Be(uploadStatus);
    }

    [Theory]
    [InlineData(nameof(ExtractUploadStatus.AutomaticValidationFailed))]
    [InlineData(nameof(ExtractUploadStatus.ProcessingFailed))]
    public async Task WhenTheExtractIsApprovedAndOpen_ThenDigitaalVlaanderenSeesTheStatusAsItIs(string uploadStatus)
    {
        // Arrange
        var controller = BuildController(
            new Claim("vo_orgcode", OrganizationOvoCode.DigitaalVlaanderen),
            new Claim(RoadRegistryClaim.ClaimType, RoadRegistryClaim.ConvertRoleToClaimValue(RoadRegistryRoles.Admin)));

        Mediator
            .Setup(x => x.Send(new InwinningExtractListRequest(null), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExtractListResponse
            {
                Items = [new ExtractListItem { UploadStatus = uploadStatus, Approved = true, Closed = false }]
            });

        // Act
        var result = await controller.ListInwinningExtracten();

        // Assert
        var responseObject = Assert.IsType<InwinningExtractsListResponse>(Assert.IsType<OkObjectResult>(result).Value);

        responseObject.Items.Single().UploadStatus.Should().Be(uploadStatus);
    }

    // Every other status reads the same to everyone.
    [Theory]
    [InlineData(nameof(ExtractUploadStatus.AutomaticValidationFailed))]
    [InlineData(nameof(ExtractUploadStatus.ManualValidationFailed))]
    [InlineData(nameof(ExtractUploadStatus.AutomaticValidationSucceeded))]
    [InlineData(nameof(ExtractUploadStatus.Accepted))]
    public async Task WhenListingInwinningExtracten_ThenEveryOtherStatusIsReportedAsItIs(string uploadStatus)
    {
        // Arrange
        Mediator
            .Setup(x => x.Send(new InwinningExtractListRequest(TestOrgCode), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExtractListResponse { Items = [new ExtractListItem { UploadStatus = uploadStatus }] });

        // Act
        var result = await Controller.ListInwinningExtracten();

        // Assert
        var responseObject = Assert.IsType<InwinningExtractsListResponse>(Assert.IsType<OkObjectResult>(result).Value);

        responseObject.Items.Single().UploadStatus.Should().Be(uploadStatus);
    }
}
