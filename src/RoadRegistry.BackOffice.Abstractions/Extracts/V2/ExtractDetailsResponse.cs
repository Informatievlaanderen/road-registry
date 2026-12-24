namespace RoadRegistry.BackOffice.Abstractions.Extracts.V2;

using NetTopologySuite.Geometries;

public sealed record ExtractDetailsResponse : EndpointResponse
{
    public DownloadId DownloadId { get; init; }
    public ExtractDescription Description { get; init; }
    public MultiPolygon Contour { get; init; }
    public ExtractRequestId ExtractRequestId { get; init; }
    public ExternalExtractRequestId? ExternalExtractRequestId { get; init; }
    public DateTimeOffset RequestedOn { get; init; }
    public bool IsInformative { get; init; }
    public string DownloadStatus { get; init; }
    public DateTimeOffset? DownloadedOn { get; init; }
    public string? UploadStatus { get; init; }
    public UploadId? UploadId { get; init; }
    public TicketId? TicketId { get; init; }
    public bool Closed { get; init; }
    public bool? Approved { get; init; }
    public IReadOnlyCollection<QualityReport> QualityReports { get; init; } = [];

    // Whether any upload for this download ever got through the automatic checks, whatever became of it afterwards.
    // The latest upload does not say: a new upload after a manual rejection starts over at Processing.
    public bool HasUploadThatPassedAutomaticValidation { get; init; }
}

public class QualityReport
{
    public required DateTimeOffset UploadedOn { get; init; }
    public required string QualityReportUrl { get; init; }
}
