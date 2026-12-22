namespace RoadRegistry.BackOffice;

public static class WellKnownSchemas
{
    public const string CommandHostSchema = "RoadRegistryBackOfficeCommandHost";
    public const string EditorMetaSchema = "RoadRegistryEditorMeta";
    public const string EditorMetricsSchema = "RoadRegistryEditorMetrics";
    public const string EditorSchema = "RoadRegistryEditor";
    public const string IntegrationSchema = "integration_road";
    public const string IntegrationV1Schema = "integration_road_v1";
    public const string IntegrationV2Schema = "integration_road_v2";
    public const string IntegrationV1TempSchema = "integration_road_v1_temp";
    public const string IntegrationV2TempSchema = "integration_road_v2_temp";
    public const string ExtractsSchema = "RoadRegistryExtracts";
    public const string EventHostSchema = "RoadRegistryBackOfficeEventHost";
    public const string EventSchema = "RoadRegistry";
    public const string ProductMetaSchema = "RoadRegistryProductMeta";
    public const string ProductMetricsSchema = "RoadRegistryProductMetrics";
    public const string ProductSchema = "RoadRegistryProduct";
    public const string WmsMetaSchema = "RoadRegistryWmsMeta";
    public const string WmsSchema = "RoadRegistryWms";
    public const string WmsDataSchema = "RoadRegistryWmsData";
    public const string WfsMetaSchema = "RoadRegistryWfsMeta";
    public const string WfsSchema = "RoadRegistryWfs";
    public const string WfsDataSchema = "RoadRegistryWfsData";
    public const string PbsSchema = "RoadRegistryPbs";
    public const string WmsWfsV2Schema = "road";

    // The shadow copies of the two SQL Server read models: the same tables, in a schema of their own, so a
    // projection can be rebuilt from the start of the event stream while the live one keeps serving. Once the
    // shadow has got far enough it is promoted (POST projections/{id}/promote), which moves its tables into the live schema.
    public const string PbsTempSchema = "RoadRegistryPbsTemp";
    public const string WmsWfsV2TempSchema = "roadTemp";

    // What the V1 WMS and WFS leave out because it is ingewonnen; goes when there is no V1 data left.
    public const string WmsWfsV1InwinningSchema = "RoadRegistry";
    public const string StreetNameSchema = "RoadRegistryStreetName";
    public const string StreetNameEventSchema = "RoadRegistryStreetNameEvent";
    public const string StreetNameEventConsumerSchema = "RoadRegistryStreetNameEventConsumer";
    public const string StreetNameSnapshotConsumerSchema = "RoadRegistryStreetNameSnapshotConsumer";
    public const string OrganizationConsumerSchema = "RoadRegistryOrganizationConsumer";
    public const string MunicipalityEventConsumerSchema = "RoadRegistryMunicipalityEventConsumer";

    public const string RoadNodeProducerSnapshotMetaSchema = "RoadRegistryRoadNodeProducerSnapshotMeta";
    public const string RoadNodeProducerSnapshotSchema = "RoadRegistryRoadNodeProducerSnapshot";
    public const string RoadSegmentProducerSnapshotMetaSchema = "RoadRegistryRoadSegmentProducerSnapshotMeta";
    public const string RoadSegmentProducerSnapshotSchema = "RoadRegistryRoadSegmentProducerSnapshot";
    public const string NationalRoadProducerSnapshotMetaSchema = "RoadRegistryNationalRoadProducerSnapshotMetaSchema";
    public const string NationalRoadProducerSnapshotSchema = "RoadRegistryNationalRoadProducerSnapshotSchema";
    public const string GradeSeparatedJunctionProducerSnapshotMetaSchema = "RoadRegistryGradeSeparatedJunctionProducerSnapshotMetaSchema";
    public const string GradeSeparatedJunctionProducerSnapshotSchema = "RoadRegistryGradeSeparatedJunctionProducerSnapshotSchema";
    public const string RoadSegmentSurfaceProducerSnapshotMetaSchema = "RoadRegistryRoadSegmentSurfaceProducerSnapshotMetaSchema";
    public const string RoadSegmentSurfaceProducerSnapshotSchema = "RoadRegistryRoadSegmentSurfaceProducerSnapshotSchema";

    public const string MartenMigrationSchema = "RoadRegistryMartenMigration";
    public const string MartenEventStore = "eventstore";
    public const string MartenProjections = "projections";
}

public static class MigrationTables
{
    public const string Default = "__EFMigrationsHistory";

    public const string Product = "__EFMigrationsHistoryProduct";
    public const string Editor = "__EFMigrationsHistoryEditor";
    public const string Integration = "__EFMigrationsHistory";
    public const string Wms = "__EFMigrationsHistoryWms";
    public const string Wfs = "__EFMigrationsHistoryWfs";
    public const string Pbs = "__EFMigrationsHistoryPbs";
    public const string WmsWfsV2 = "__EFMigrationsHistoryWmsWfsV2";
    public const string WmsWfsV1Inwinning = "__EFMigrationsHistoryWmsWfsV1Inwinning";
    public const string StreetName = "__EFMigrationsHistoryStreetName";
    public const string StreetNameEvent = "__EFMigrationsHistoryStreetNameEvent";
    public const string StreetNameEventConsumer = "__EFMigrationsHistoryStreetNameEventConsumer";
    public const string StreetNameSnapshotConsumer = "__EFMigrationsHistoryStreetNameSnapshotConsumer";
    public const string OrganizationConsumer = "__EFMigrationsHistoryOrganizationConsumer";
    public const string MunicipalityEventConsumer = "__EFMigrationsHistoryMunicipalityEventConsumer";

    public const string RoadNodeProducerSnapshot = "__EFMigrationsHistoryRoadNodeProducerSnapshot";
    public const string RoadSegmentProducerSnapshot = "__EFMigrationsHistoryRoadSegmentProducerSnapshot";
    public const string NationalRoadProducerSnapshot = "__EFMigrationsHistoryNationalRoadProducerSnapshot";
    public const string GradeSeparatedJunctionProducerSnapshot = "__EFMigrationsHistoryGradeSeparatedJunctionProducerSnapshot";
    public const string RoadSegmentSurfaceProducerSnapshot = "__EFMigrationsHistoryRoadSegmentSurfaceProducerSnapshot";
}
