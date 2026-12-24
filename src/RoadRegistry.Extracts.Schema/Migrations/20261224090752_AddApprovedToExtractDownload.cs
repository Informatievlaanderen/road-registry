using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RoadRegistry.Extracts.Schema.Migrations
{
    /// <inheritdoc />
    public partial class AddApprovedToExtractDownload : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "Approved",
                schema: "RoadRegistryExtracts",
                table: "ExtractDownloads",
                type: "bit",
                nullable: true);

            // Whether Datavalidatie approved a delivery was not kept until now, so it is read from what followed: only
            // an approved delivery is handed to the road network, which then either takes the changes in (Accepted, 2)
            // or refuses them (ProcessingFailed, 5).
            migrationBuilder.Sql(@"
UPDATE d
SET d.[Approved] = 1
FROM [RoadRegistryExtracts].[ExtractDownloads] d
WHERE EXISTS (
        SELECT 1
        FROM [RoadRegistryExtracts].[ExtractRequests] r
        WHERE r.[ExtractRequestId] = d.[ExtractRequestId]
          AND r.[ExternalRequestId] LIKE 'INWINNING[_]%')
  AND EXISTS (
        SELECT 1
        FROM [RoadRegistryExtracts].[ExtractUploads] u
        WHERE u.[DownloadId] = d.[DownloadId]
          AND (u.[Status] IN (2, 5)
               OR EXISTS (
                    SELECT 1
                    FROM [RoadRegistryExtracts].[ExtractUploadStatusHistory] h
                    WHERE h.[UploadId] = u.[UploadId]
                      AND h.[Status] IN (2, 5))))
");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Approved",
                schema: "RoadRegistryExtracts",
                table: "ExtractDownloads");
        }
    }
}
