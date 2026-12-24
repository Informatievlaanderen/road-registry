namespace RoadRegistry.BackOffice.Api.Infrastructure.Extensions;

using Microsoft.AspNetCore.Http;
using RoadRegistry.Extracts.Schema;

public static class ExtractUploadStatusExtensions
{
    // An extract whose delivery was approved by Datavalidatie is one thing to Digitaal Vlaanderen and another to the
    // data-inwinner who uploaded it.
    //
    // Digitaal Vlaanderen is told what actually happened to the latest upload, because they are the ones who correct
    // it when the road network refuses its changes - the same mail that reaches them says so. The data-inwinner is
    // told what is true for them: their delivery passed, nothing is expected of them, and the extract stays open until
    // it is processed. That holds for as long as the extract is open, whatever happens to an upload that follows the
    // approval, so it is read from the extract and not from the upload. It is not served as a plain "Accepted" either,
    // because the changes are not in the road network yet.
    public const string AcceptedPendingProcessing = "AcceptedPendingProcessing";

    public static string? AsSeenBy(this string? uploadStatus, bool? extractApproved, bool extractClosed, HttpContext httpContext)
    {
        if (httpContext.IsDigitaalVlaanderen())
        {
            return uploadStatus;
        }

        if (extractApproved == true && !extractClosed)
        {
            return AcceptedPendingProcessing;
        }

        // An extract approved before the approval was kept on the extract does not carry it. Its upload does say so
        // once the road network refused the changes.
        if (uploadStatus == nameof(ExtractUploadStatus.ProcessingFailed))
        {
            return AcceptedPendingProcessing;
        }

        return uploadStatus;
    }
}
