namespace RoadRegistry.BackOffice.Api.Extracten;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Asp.Versioning;
using GeoJSON.Net.Geometry;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using RoadRegistry.BackOffice.Abstractions.Exceptions;
using RoadRegistry.BackOffice.Abstractions.Extracts.V2;
using RoadRegistry.BackOffice.Exceptions;
using RoadRegistry.BackOffice.Extensions;
using RoadRegistry.BackOffice.Api.Infrastructure.Extensions;
using Swashbuckle.AspNetCore.Annotations;
using RoadRegistry.Extensions;
using Version = Infrastructure.Version;

public partial class ExtractenController
{
    /// <summary>
    ///     Gets the extract details (v2).
    /// </summary>
    [ProducesResponseType(typeof(ExtractDetailsResponseBody), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status410Gone)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
    [SwaggerOperation]
    [MapToApiVersion(Version.V1)]
    [HttpGet("{downloadId}", Name = nameof(GetExtractDetails))]
    public Task<ActionResult> GetExtractDetails(
        [FromRoute] string downloadId,
        CancellationToken cancellationToken)
    {
        // The v1 endpoints work in Lambert 72. Contours are stored in Lambert 2008, so the one handed back is put back
        // into Lambert 72 and the contract stays what it was.
        return GetExtractDetails(downloadId, contour => contour.EnsureLambert72(), cancellationToken);
    }

    private async Task<ActionResult> GetExtractDetails(
        string downloadId,
        Func<ExtractGeometry, ExtractGeometry> inReferenceSystem,
        CancellationToken cancellationToken)
    {
        try
        {
            if (!DownloadId.TryParse(downloadId, out var parsedDownloadId))
            {
                throw new InvalidGuidValidationException("DownloadId");
            }

            var request = new ExtractDetailsRequest(parsedDownloadId);
            var response = await _mediator.Send(request, cancellationToken);
            var kwaliteitsrapporten = response.QualityReports.Select(x => new Kwaliteitsrapport
            {
                GeuploadOp = x.UploadedOn,
                Url = x.QualityReportUrl
            }).ToArray();
            var uploadStatus = response.UploadStatus.AsSeenBy(response.Approved, response.Closed, HttpContext);
            // The ticket follows the latest upload. Once the extract is approved that upload can be one Digitaal Vlaanderen
            // did to get it processed, and its progress and errors are not for the uploader to see.
            var ticketId = uploadStatus == ExtractUploadStatusExtensions.AcceptedPendingProcessing ? null : response.TicketId;

            return Ok(new ExtractDetailsResponseBody
            {
                DownloadId = response.DownloadId,
                Beschrijving = response.Description,
                ExterneId = response.ExternalExtractRequestId,
                Contour = ContourIn(response.Contour, inReferenceSystem).ToGeoJson(),
                AangevraagdOp = response.RequestedOn,
                Informatief = response.IsInformative,
                DownloadStatus = response.DownloadStatus,
                GedownloadOp = response.DownloadedOn,
                // The detail screen shows the same status as the list, so it answers the same way.
                UploadStatus = uploadStatus,
                UploadId = response.UploadId,
                TicketId = ticketId,
                Gesloten = response.Closed,
                Goedgekeurd = response.Approved,
                Kwaliteitsrapporten = kwaliteitsrapporten,
                HeeftUploadMetGeslaagdeAutomatischeControles = response.HasUploadThatPassedAutomaticValidation
            });
        }
        catch (ExtractRequestNotFoundException)
        {
            return NotFound();
        }
    }

    // A contour in neither Lambert 72 nor Lambert 2008, or an empty one, is handed back as it is, the way it was
    // before any converting started.
    private static NetTopologySuite.Geometries.MultiPolygon ContourIn(NetTopologySuite.Geometries.MultiPolygon contour, Func<ExtractGeometry, ExtractGeometry> inReferenceSystem)
    {
        if (contour.IsEmpty || contour.SRID is not (WellknownSrids.Lambert72 or WellknownSrids.Lambert08))
        {
            return contour;
        }

        return inReferenceSystem(contour.ToExtractGeometry()).Value;
    }
}

public record ExtractDetailsResponseBody
{
    public string DownloadId { get; init; }
    public string Beschrijving { get; init; }
    public string? ExterneId { get; init; }
    public MultiPolygon Contour { get; init; }
    public DateTimeOffset AangevraagdOp { get; init; }
    public bool Informatief { get; init; }
    public string DownloadStatus { get; init; }
    public DateTimeOffset? GedownloadOp { get; init; }
    public string? UploadStatus { get; init; }
    public string? UploadId { get; init; }
    public string? TicketId { get; init; }
    public bool Gesloten { get; init; }
    public bool? Goedgekeurd { get; init; }
    public IReadOnlyCollection<Kwaliteitsrapport> Kwaliteitsrapporten { get; init; }
    public bool HeeftUploadMetGeslaagdeAutomatischeControles { get; init; }
}

public record Kwaliteitsrapport
{
    public required DateTimeOffset GeuploadOp { get; init; }
    public required string Url { get; init; }
}
