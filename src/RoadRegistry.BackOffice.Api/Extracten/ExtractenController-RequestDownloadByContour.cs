namespace RoadRegistry.BackOffice.Api.Extracten;

using Asp.Versioning;
using System;
using System.Threading;
using System.Threading.Tasks;
using BackOffice.Handlers.Sqs.Extracts;
using Be.Vlaanderen.Basisregisters.CommandHandling.Idempotency;
using Be.Vlaanderen.Basisregisters.GrAr.CrsTransform;
using Be.Vlaanderen.Basisregisters.GrAr.Provenance;
using Be.Vlaanderen.Basisregisters.Sqs.Requests;
using FluentValidation;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NetTopologySuite.IO;
using RoadRegistry.Extensions;
using RoadRegistry.Extracts;
using RoadRegistry.Infrastructure;
using Swashbuckle.AspNetCore.Annotations;
using ValueObjects.ProblemCodes;
using Version = Infrastructure.Version;

public partial class ExtractenController
{
    /// <summary>
    ///     Requests the download by contour.
    /// </summary>
    /// <param name="body"></param>
    /// <param name="validator"></param>
    /// <param name="cancellationToken">
    ///     The cancellation token that can be used by other objects or threads to receive notice
    ///     of cancellation.
    /// </param>
    /// <returns>ActionResult.</returns>
    [ProducesResponseType(typeof(LocationResult), StatusCodes.Status202Accepted)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    [SwaggerOperation(OperationId = nameof(ExtractDownloadaanvraagPerContour))]
    [MapToApiVersion(Version.V1)]
    [HttpPost("downloadaanvragen/percontour", Name = nameof(ExtractDownloadaanvraagPerContour))]
    public async Task<IActionResult> ExtractDownloadaanvraagPerContour(
        [FromBody] ExtractDownloadaanvraagPerContourBody body,
        [FromServices] IValidator<ExtractDownloadaanvraagPerContourBody> validator,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await validator.ValidateAndThrowAsync(body, cancellationToken);

            var extractRequestId = ExtractRequestId.FromExternalRequestId(new ExternalExtractRequestId(body.ExterneId ?? Guid.NewGuid().ToString("N")));
            var downloadId = new DownloadId(Guid.NewGuid());
            // Stored in Lambert 2008 whichever datamodel the extract itself is in; the v1 assembler puts it back
            // into Lambert 72 when it goes looking for the data.
            var contour = new WKTReader().Read(body.Contour).ToMultiPolygon().EnsureLambert08();

            var result = await _mediator.Send(new RequestExtractSqsRequest
            {
                ProvenanceData = CreateProvenanceData(Modification.Insert),
                ExtractRequestId = extractRequestId,
                DownloadId = downloadId,
                Contour = contour.ToExtractGeometry(),
                Description = body.Beschrijving,
                IsInformative = body.Informatief,
                ExternalRequestId = body.ExterneId,
                ZipArchiveWriterVersion = WellKnownZipArchiveWriterVersions.DomainV1_2
            }, cancellationToken);

            return Accepted(result, new ExtractDownloadaanvraagResponse(downloadId));
        }
        catch (IdempotencyException)
        {
            return Accepted();
        }
    }
}

public record ExtractDownloadaanvraagPerContourBody(string Contour, string Beschrijving, bool Informatief, string? ExterneId);

public class ExtractDownloadaanvraagPerContourBodyValidator : AbstractValidator<ExtractDownloadaanvraagPerContourBody>
{
    public ExtractDownloadaanvraagPerContourBodyValidator()
    {
        RuleFor(x => x.Contour)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .WithProblemCode(ProblemCode.Extract.ContourIsRequired)
            .Must(x => new ExtractContourValidator().IsValid(x))
            .WithProblemCode(ProblemCode.Extract.ContourInvalid)
            ;

        RuleFor(c => c.Beschrijving)
            .ValidExtractBeschrijving();

        When(x => x.ExterneId is not null, () =>
        {
            RuleFor(x => x.ExterneId)
                .Cascade(CascadeMode.Stop)
                .NotEmpty()
                .WithProblemCode(ProblemCode.Extract.ExterneIdInvalid)
                .Must(ExternalExtractRequestId.AcceptsValue)
                .WithProblemCode(ProblemCode.Extract.ExterneIdInvalid)
                .Must(SafeText.IsIdentifier)
                .WithProblemCode(ProblemCode.Extract.ExterneIdInvalid)
                // An extract of the data-inwinning is recognised by this prefix, which only the server itself gives to
                // an ExterneId. A caller that could send it would have its extract taken for one of the inwinning.
                .Must(x => !x.StartsWith(ExternalExtractRequestId.InwinningPrefix, StringComparison.OrdinalIgnoreCase))
                .WithProblemCode(ProblemCode.Extract.ExterneIdInvalid);
        });
    }
}
