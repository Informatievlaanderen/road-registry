namespace RoadRegistry.BackOffice
{
    public static class WellKnownProjectionStateNames
    {
        public const string RoadRegistryEditorRoadNetworkProjectionHost = "roadregistry-editor-projectionhost";
        public const string RoadRegistryEditorOrganizationV2ProjectionHost = "roadregistry-editor-organization-v2-projectionhost";
        public const string RoadRegistryEditorExtractRequestProjectionHost = "roadregistry-editor-extractrequest-projectionhost";
        public const string RoadRegistryProductRoadNetworkProjectionHost = "roadregistry-product-projectionhost";

        public const string RoadNetworkChangesExtractProjection = "RoadNetworkChangesExtractProjection:All";
        public const string RoadNetworkChangesReadProjection = "RoadNetworkChangesReadProjection:All";
        public const string RoadNetworkChangesPbsProjection = "RoadNetworkChangesPbsProjection:All";
        public const string RoadNetworkChangesWmsWfsV2Projection = "RoadNetworkChangesWmsWfsV2Projection:All";
        public const string RoadNetworkChangesWmsWfsV1InwinningProjection = "RoadNetworkChangesWmsWfsV1InwinningProjection:All";
        public const string RoadNetworkChangesIntegrationV1Projection = "RoadNetworkChangesIntegrationV1Projection:All";
        public const string RoadNetworkChangesIntegrationV2Projection = "RoadNetworkChangesIntegrationV2Projection:All";
        public const string RoadNetworkChangesIntegrationV1TempProjection = "RoadNetworkChangesIntegrationV1TempProjection:All";
        public const string RoadNetworkChangesIntegrationV2TempProjection = "RoadNetworkChangesIntegrationV2TempProjection:All";

        // The shadow projections: the same two read models rebuilt into a schema of their own while the live ones
        // keep serving, switched on through Projections:{Pbs|WmsWfsV2}:Shadow:Enabled and promoted through POST projections/{id}/promote.
        public const string RoadNetworkChangesPbsTempProjection = "RoadNetworkChangesPbsTempProjection:All";
        public const string RoadNetworkChangesWmsWfsV2TempProjection = "RoadNetworkChangesWmsWfsV2TempProjection:All";
    }
}
