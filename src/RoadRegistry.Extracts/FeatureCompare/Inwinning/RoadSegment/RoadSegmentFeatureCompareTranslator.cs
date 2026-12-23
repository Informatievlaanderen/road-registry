namespace RoadRegistry.Extracts.FeatureCompare.Inwinning.RoadSegment;

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NetTopologySuite.Geometries;
using NetTopologySuite.Geometries.Prepared;
using NetTopologySuite.Index.Strtree;
using RoadRegistry.Extensions;
using RoadRegistry.Extracts.FeatureCompare.Inwinning.RoadNode;
using RoadRegistry.Extracts.Schemas.Inwinning.RoadSegments;
using RoadRegistry.Extracts.Uploads;
using RoadRegistry.Infrastructure;
using RoadRegistry.RoadNode.Changes;
using RoadRegistry.RoadSegment;
using RoadRegistry.RoadSegment.Changes;
using RoadRegistry.RoadSegment.ValueObjects;
using TranslatedChanges = Inwinning.TranslatedChanges;

public class RoadSegmentFeatureCompareTranslator : FeatureCompareTranslatorBase<RoadSegmentFeatureCompareWithFlatAttributes>
{
    private readonly IGrbOgcApiFeaturesDownloader _ogcApiFeaturesDownloader;
    private readonly IRoadSegmentFeatureCompareStreetNameContextFactory _streetNameContextFactory;
    private readonly IOrganizationCache _organizationCache;
    private const ExtractFileName FileName = ExtractFileName.Wegsegment;
    private const double OverlapClusterTolerance = 1.0;
    private readonly ILogger _logger;

    public RoadSegmentFeatureCompareTranslator(
        RoadSegmentFeatureCompareFeatureReader featureReader,
        IRoadSegmentFeatureCompareStreetNameContextFactory streetNameContextFactory,
        IOrganizationCache organizationCache,
        IGrbOgcApiFeaturesDownloader ogcApiFeaturesDownloader,
        ILoggerFactory? loggerFactory = null)
        : base(featureReader)
    {
        _streetNameContextFactory = streetNameContextFactory;
        _organizationCache = organizationCache;
        _ogcApiFeaturesDownloader = ogcApiFeaturesDownloader;
        _logger = loggerFactory?.CreateLogger(GetType()) ?? NullLogger.Instance;
    }

    public override async Task<(TranslatedChanges, ZipArchiveProblems)> TranslateAsync(ZipArchiveEntryFeatureCompareTranslateContext context, TranslatedChanges changes, CancellationToken cancellationToken)
    {
        var (extractFeatures, changeFeatures, integrationFeatures, problems) = ReadExtractAndChangeAndIntegrationFeatures(context.Archive, context);
        problems.ThrowIfError();

        var dynamicIntegrationFeatures = RoadSegmentUnflattener.UnflattenByRoadSegmentId(integrationFeatures, new OgcFeaturesCache([]), context, _logger);
        context.AddRoadSegmentRecords(dynamicIntegrationFeatures
            .Select(feature =>
                new RoadSegmentFeatureCompareRecord(
                    FeatureType.Integration,
                    feature.RecordNumber,
                    feature.Attributes,
                    feature.FlatFeatures,
                    feature.Attributes.RoadSegmentId,
                    RecordType.Identical)
            )
            .ToList());

        var integrationNodeLocations = integrationFeatures
            .SelectMany(x => x.Attributes.Geometry.GetStartAndEndPoints())
            .Distinct()
            .ToArray();

        // a feature without an id is skipped instead of dereferenced, so an invalid id never becomes a hard error here
        var maxUsedRoadSegmentId = integrationFeatures
            .Concat(extractFeatures)
            .Concat(changeFeatures)
            .Where(x => x.Attributes.RoadSegmentId is not null)
            .Select(x => x.Attributes.RoadSegmentId!.Value)
            .DefaultIfEmpty(new RoadSegmentId(0))
            .Max();
        var ogcFeaturesCache = await GetOgcFeaturesCache(context, cancellationToken);
        var dynamicExtractFeatures = RoadSegmentUnflattener.UnflattenByRoadSegmentId(extractFeatures,  ogcFeaturesCache, context, _logger);

        var streetNameContext = await _streetNameContextFactory.Create(changeFeatures, cancellationToken);
        (changeFeatures, var validateProblems) = await ValidateStreetNameAndFixMaintenanceAuthority(changeFeatures, streetNameContext, context, cancellationToken);
        problems += validateProblems;

        var roadSegmentIdProvider = new NextRoadSegmentIdProvider(maxUsedRoadSegmentId);
        var dynamicChangeFeatures = RoadSegmentUnflattener.UnflattenByTopology(FeatureType.Change, changeFeatures, integrationNodeLocations, roadSegmentIdProvider, ogcFeaturesCache, context, cancellationToken, _logger);
        problems += dynamicChangeFeatures.Problems;
        problems += ValidateChangeFeaturesAreWithinTransactionZone(dynamicChangeFeatures.RoadSegments, context);
        problems.ThrowIfError();

        changes = ProcessSchijnknopen(changes, dynamicChangeFeatures.ConsumedRoadNodeIds, dynamicChangeFeatures.UsedRoadNodeIds, context);
        changes = LeaveOutRoadNodesOutsideTransactionZoneWithoutRoadSegment(changes, changeFeatures, context);
        RemoveConsumedRoadSegments(extractFeatures, dynamicExtractFeatures, context);

        var processedLeveringRecords = ProcessLeveringRecordsInParallel(dynamicChangeFeatures.RoadSegments, dynamicExtractFeatures, streetNameContext, context, cancellationToken);
        problems += processedLeveringRecords.Item2;

        GenerateNewIdForAddedRecords(processedLeveringRecords.Item1, roadSegmentIdProvider);

        FixMultipleReUsesOfRoadSegmentIds(processedLeveringRecords.Item1, dynamicExtractFeatures, roadSegmentIdProvider, context, cancellationToken);

        context.AddRoadSegmentRecords(processedLeveringRecords.Item1);

        AddExtractRecordsToContext(dynamicExtractFeatures, context, cancellationToken);
        problems.ThrowIfError();

        changes = TranslateProcessedRecords(changes, context, cancellationToken);

        return (changes, problems);
    }

    private void RemoveConsumedRoadSegments(
        IReadOnlyCollection<Feature<RoadSegmentFeatureCompareWithFlatAttributes>> extractFeatures,
        IReadOnlyCollection<RoadSegmentFeatureWithDynamicAttributes> dynamicExtractFeatures,
        ZipArchiveEntryFeatureCompareTranslateContext context)
    {
        using var _ = _logger.TimeAction();

        var usedExtractRoadSegmentIds = dynamicExtractFeatures.Select(x => x.Attributes.RoadSegmentId).ToHashSet();
        var consumedRoadSegmentFlatFeatures = extractFeatures
            // a record without a usable id can't be matched against the change set, so it is left out instead of failing hard
            .Where(x => x.Attributes.RoadSegmentId is not null)
            .Where(x => !usedExtractRoadSegmentIds.Contains(x.Attributes.RoadSegmentId!.Value))
            .ToArray();

        foreach(var roadSegment in consumedRoadSegmentFlatFeatures.GroupBy(x => x.Attributes.RoadSegmentId!.Value))
        {
            context.AddRoadSegmentRecords([
                new RoadSegmentFeatureCompareRecord(
                    FeatureType.Change,
                    roadSegment.First().RecordNumber,
                    new RoadSegmentFeatureCompareWithDynamicAttributes
                    {
                        RoadSegmentId = roadSegment.Key,
                        Geometry = roadSegment.First().Attributes.Geometry,
                    },
                    roadSegment.ToArray(),
                    roadSegment.Key,
                    RecordType.Removed)
            ]);
        }
    }

    private TranslatedChanges ProcessSchijnknopen(TranslatedChanges changes,
        IReadOnlyCollection<RoadNodeId> consumedRoadNodeIds,
        IReadOnlyCollection<RoadNodeId> usedRoadNodeIds,
        ZipArchiveEntryFeatureCompareTranslateContext context)
    {
        using var _ = _logger.TimeAction();

        // remove temporary schijnknopen which are not used
        var usedRoadNodeIdsHashSet = usedRoadNodeIds.ToHashSet();
        foreach (var temporarySchijnknoopId in context.TemporarySchijnknoopIds.Keys)
        {
            if (!usedRoadNodeIdsHashSet.Contains(temporarySchijnknoopId))
            {
                changes.TryRemoveAddRoadNodeChange(temporarySchijnknoopId);
            }
        }

        // remove actual schijnknopen which are consumed during unflatten
        // a new road node can have an id in the temporary schijnknoop range as well, only the ones from the extract are temporary
        var roadNodeIdsToRemove = consumedRoadNodeIds
            .Where(x => !context.TemporarySchijnknoopIds.ContainsKey(x))
            .ToArray();
        foreach (var roadNodeId in roadNodeIdsToRemove)
        {
            var removeRoadNodeChange = new RemoveRoadNodeChange { RoadNodeId = roadNodeId };
            if (changes.TryRemoveAddRoadNodeChange(roadNodeId))
            {
                continue;
            }

            if (changes.TryFindModifyRoadNodeChange(roadNodeId, out var modifyRoadNodeChange))
            {
                changes.ReplaceChange(modifyRoadNodeChange, removeRoadNodeChange);
            }
            else
            {
                changes.AppendChange(removeRoadNodeChange);
            }
        }

        return changes;
    }

    // An extract holds every road segment that touches the transaction zone, together with both its road nodes. A road
    // that crosses the border of the zone therefore brings along a road node that lies in the neighbouring municipality,
    // and as long as that road is part of the upload the road node is collected with it.
    //
    // Once the uploader removes that road, nothing of the upload runs to the road node any more. It is left in the
    // upload when the roads of the neighbour still meet there - those are only in the zip as integration data - and it
    // is not this upload's to collect then: the neighbouring municipality collects it together with its own roads. So
    // nothing at all is sent for it. Both conditions have to hold: a road node inside the zone that is left without a
    // road is the uploader's own to clean up, and it is the road network's to say so.
    //
    // Leaving a road node out is said out loud: the changes list which ones (GetRoadNodeIdsLeftForAnotherInwinning),
    // so a check on what became of the road nodes of the extract can tell this decision from a road node that was lost.
    //
    // A road node the uploader removed is not touched here: that removal is sent, wherever the road node lies.
    private TranslatedChanges LeaveOutRoadNodesOutsideTransactionZoneWithoutRoadSegment(
        TranslatedChanges changes,
        IReadOnlyCollection<Feature<RoadSegmentFeatureCompareWithFlatAttributes>> changeFeatures,
        ZipArchiveEntryFeatureCompareTranslateContext context)
    {
        using var _ = _logger.TimeAction();

        var transactionZone = PreparedGeometryFactory.Prepare(context.TransactionZone.Geometry.Value);

        var roadNodesOutsideTransactionZone = changes
            .OfType<ModifyRoadNodeChange>()
            .Where(x => x.Geometry is not null && !transactionZone.Covers(x.Geometry.Value))
            .ToArray();
        if (roadNodesOutsideTransactionZone.Length == 0)
        {
            return changes;
        }

        // Every road of the upload counts, whatever its status: the question is whether the uploader still has a road
        // there, not what kind of road node it makes.
        var roadSegmentEndPoints = new STRtree<Coordinate>();
        foreach (var coordinate in changeFeatures.SelectMany(x => new[] { x.Attributes.Geometry.Coordinates.First(), x.Attributes.Geometry.Coordinates.Last() }))
        {
            roadSegmentEndPoints.Insert(new Envelope(coordinate), coordinate);
        }

        roadSegmentEndPoints.Build();

        var tolerance = VerificationContextTolerances.WithinRoadNodeBuffer.GeometryTolerance;

        foreach (var roadNode in roadNodesOutsideTransactionZone)
        {
            var roadNodeCoordinate = roadNode.Geometry!.Value.Coordinate;
            var searchEnvelope = new Envelope(roadNodeCoordinate);
            searchEnvelope.ExpandBy(tolerance);

            var hasRoadSegment = roadSegmentEndPoints
                .Query(searchEnvelope)
                .Any(x => x.Distance(roadNodeCoordinate) <= tolerance);
            if (hasRoadSegment)
            {
                continue;
            }

            changes.TryLeaveRoadNodeForAnotherInwinning(roadNode.RoadNodeId);

            _logger.LogInformation(
                "Road node {RoadNodeId} lies outside the transaction zone and no road segment of the upload runs to it: it is left for the neighbouring municipality to collect",
                roadNode.RoadNodeId.ToInt32());
        }

        return changes;
    }

    private ZipArchiveProblems ValidateChangeFeaturesAreWithinTransactionZone(IReadOnlyCollection<RoadSegmentFeatureWithDynamicAttributes> changeFeatures, ZipArchiveEntryFeatureCompareTranslateContext context)
    {
        using var _ = _logger.TimeAction();

        var problemsList = changeFeatures
            .AsParallel()
            .AsOrdered()
            .Select(changeFeature =>
            {
                var tempIds = changeFeature.FlatFeatures.Select(x => x.Attributes.TempId.ToInt32()).OrderBy(x => x).ToArray();
                var shapeRecordContext = FileName.AtShapeRecord(FeatureType.Change, changeFeature.RecordNumber)
                    .WithIdentifier(nameof(RoadSegmentDbaseRecord.WS_TEMPID), string.Join(",", tempIds));
                return context.TransactionZone.Geometry.ValidateGeometryIsAtLeastPartiallyWithinTransactionZone(changeFeature.Attributes.Geometry, shapeRecordContext);
            })
            .ToList();

        var problems = ZipArchiveProblems.None;
        foreach (var problem in problemsList)
        {
            problems += problem;
        }

        return problems;
    }

    private (List<RoadSegmentFeatureCompareRecord>, ZipArchiveProblems) ProcessLeveringRecordsInParallel(
        List<RoadSegmentFeatureWithDynamicAttributes> dynamicChangeFeatures,
        List<RoadSegmentFeatureWithDynamicAttributes> dynamicExtractFeatures,
        IRoadSegmentFeatureCompareStreetNameContext streetNameContext,
        ZipArchiveEntryFeatureCompareTranslateContext context,
        CancellationToken cancellationToken)
    {
        using var _ = _logger.TimeAction();

        var batchCount = Debugger.IsAttached ? 1 : Math.Max(2, Environment.ProcessorCount);

        var spatialIndex = new STRtree<RoadSegmentFeatureWithDynamicAttributes>();
        foreach (var feature in dynamicExtractFeatures)
        {
            spatialIndex.Insert(feature.Attributes.Geometry.EnvelopeInternal, feature);
        }

        spatialIndex.Build();

        var extractFeaturesDictionary = dynamicExtractFeatures.ToLookup(x => x.Attributes.RoadSegmentId, x => x);

        var processedLeveringRecords = new ConcurrentDictionary<int, (List<RoadSegmentFeatureCompareRecord>, ZipArchiveProblems)>();
        Parallel.Invoke(dynamicChangeFeatures
            .SplitIntoBatches(batchCount)
            .Select((changeFeaturesBatch, index) =>
            {
                return (Action)(() =>
                {
                    processedLeveringRecords.TryAdd(index,
                        ProcessLeveringRecords(changeFeaturesBatch, extractFeaturesDictionary, spatialIndex, streetNameContext, context, cancellationToken));
                });
            })
            .ToArray());

        var problems = ZipArchiveProblems.None.AddRange(processedLeveringRecords.SelectMany(x => x.Value.Item2));
        var processedLeveringRecordsList = processedLeveringRecords
            .OrderBy(x => x.Key)
            .SelectMany(x => x.Value.Item1)
            .ToList();
        return (processedLeveringRecordsList, problems);
    }

    private (List<RoadSegmentFeatureCompareRecord>, ZipArchiveProblems) ProcessLeveringRecords(
        ICollection<RoadSegmentFeatureWithDynamicAttributes> changeFeatures,
        ILookup<RoadSegmentId, RoadSegmentFeatureWithDynamicAttributes> extractFeatures,
        STRtree<RoadSegmentFeatureWithDynamicAttributes> spatialIndex,
        IRoadSegmentFeatureCompareStreetNameContext streetNameContext,
        ZipArchiveEntryFeatureCompareTranslateContext context,
        CancellationToken cancellationToken)
    {
        var problems = ZipArchiveProblems.None;

        var processedRecords = new List<RoadSegmentFeatureCompareRecord>();

        foreach (var changeFeature in changeFeatures)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var minimumLengthError = changeFeature.Attributes.Geometry.GetSingleLineString().ValidateRoadSegmentGeometryMinimumLength();
            if (minimumLengthError is not null)
            {
                problems += FileName
                    .AtShapeRecord(FeatureType.Change, changeFeature.RecordNumber)
                    .WithIdentifier(nameof(RoadSegmentDbaseRecord.WS_TEMPID), string.Join(",", changeFeature.FlatFeatures.Select(x => x.Attributes.TempId.ToInt32()).ToArray()))
                    .Error(minimumLengthError);
            }

            var changeFeatureAttributes = changeFeature.Attributes;
            if (extractFeatures[changeFeatureAttributes.RoadSegmentId].Any(extractFeature => extractFeature.Attributes.Equals(changeFeatureAttributes)))
            {
                processedRecords.Add(new RoadSegmentFeatureCompareRecord(
                    FeatureType.Change,
                    changeFeature.RecordNumber,
                    changeFeatureAttributes,
                    changeFeature.FlatFeatures,
                    changeFeature.Attributes.RoadSegmentId,
                    RecordType.Identical));
                continue;
            }

            changeFeatureAttributes = CorrectStreetNameIds(changeFeatureAttributes);

            var matchingExtractFeatures = FindMatchingExtractFeatureAttributes(changeFeatureAttributes);
            if (matchingExtractFeatures.Any())
            {
                // Test op verschillen in niet kenmerkende attributen
                var nonCriticalAttributesUnchanged = matchingExtractFeatures.FindAll(extractFeature =>
                    changeFeatureAttributes.Status == extractFeature.Status
                    && changeFeatureAttributes.AccessRestriction == extractFeature.AccessRestriction
                    && changeFeatureAttributes.Category == extractFeature.Category
                    && changeFeatureAttributes.BikeAccessBackward == extractFeature.BikeAccessBackward
                    && changeFeatureAttributes.BikeAccessForward == extractFeature.BikeAccessForward
                    && changeFeatureAttributes.CarAccessBackward == extractFeature.CarAccessBackward
                    && changeFeatureAttributes.CarAccessForward == extractFeature.CarAccessForward
                    && changeFeatureAttributes.MaintenanceAuthorityId == extractFeature.MaintenanceAuthorityId
                    && changeFeatureAttributes.Method == extractFeature.Method
                    && changeFeatureAttributes.Morphology == extractFeature.Morphology
                    && changeFeatureAttributes.PedestrianAccess == extractFeature.PedestrianAccess
                    && changeFeatureAttributes.StreetNameId == extractFeature.StreetNameId
                    && changeFeatureAttributes.SurfaceType == extractFeature.SurfaceType
                );
                if (nonCriticalAttributesUnchanged.Any())
                {
                    var identicalFeatures = nonCriticalAttributesUnchanged.FindAll(extractFeature =>
                        changeFeatureAttributes.Geometry.IsReasonablyEqualTo(extractFeature.Geometry, context.Tolerances)
                    );
                    if (identicalFeatures.Any())
                    {
                        var extractFeature = identicalFeatures.FirstOrDefault(x => x.RoadSegmentId == changeFeatureAttributes.RoadSegmentId)
                                             ?? identicalFeatures.First();

                        processedRecords.Add(new RoadSegmentFeatureCompareRecord(
                            FeatureType.Change,
                            changeFeature.RecordNumber,
                            changeFeatureAttributes,
                            changeFeature.FlatFeatures,
                            extractFeature.RoadSegmentId,
                            RecordType.Identical));
                    }
                    else
                    {
                        //update because geometries differ (slightly)
                        var extractFeature = nonCriticalAttributesUnchanged.FirstOrDefault(x => x.RoadSegmentId == changeFeatureAttributes.RoadSegmentId)
                                             ?? nonCriticalAttributesUnchanged.First();

                        processedRecords.Add(new RoadSegmentFeatureCompareRecord(
                            FeatureType.Change,
                            changeFeature.RecordNumber,
                            changeFeatureAttributes,
                            changeFeature.FlatFeatures,
                            extractFeature.RoadSegmentId,
                            RecordType.Modified)
                        {
                            GeometryChanged = true
                        });
                    }
                }
                else
                {
                    //no features with unchanged non-critical attributes in criticalAttributesUnchanged
                    var identicalGeometries = matchingExtractFeatures.FindAll(f =>
                        changeFeatureAttributes.Geometry.IsReasonablyEqualTo(f.Geometry, context.Tolerances)
                    );
                    var extractFeature = matchingExtractFeatures.FirstOrDefault(x => x.RoadSegmentId == changeFeatureAttributes.RoadSegmentId)
                                         ?? matchingExtractFeatures.First();

                    processedRecords.Add(new RoadSegmentFeatureCompareRecord(
                        FeatureType.Change,
                        changeFeature.RecordNumber,
                        changeFeatureAttributes,
                        changeFeature.FlatFeatures,
                        extractFeature.RoadSegmentId,
                        RecordType.Modified)
                    {
                        GeometryChanged = !identicalGeometries.Any()
                    });
                }

                continue;
            }

            processedRecords.Add(new RoadSegmentFeatureCompareRecord(
                FeatureType.Change,
                changeFeature.RecordNumber,
                changeFeatureAttributes,
                changeFeature.FlatFeatures,
                changeFeatureAttributes.RoadSegmentId,
                RecordType.Added));
        }

        return (processedRecords, problems);

        List<RoadSegmentFeatureCompareWithDynamicAttributes> FindMatchingExtractFeatureAttributes(RoadSegmentFeatureCompareWithDynamicAttributes changeFeatureAttributes)
        {
            if (changeFeatureAttributes.Status == RoadSegmentStatusV2.Gerealiseerd)
            {
                var bufferedGeometry = changeFeatureAttributes.Geometry.Buffer(OverlapClusterTolerance);
                return spatialIndex
                    .Query(bufferedGeometry.EnvelopeInternal)
                    .Where(x => x.Attributes.Geometry.Intersects(bufferedGeometry))
                    .Where(x => changeFeatureAttributes.Geometry.RoadSegmentOverlapsWith(x.Attributes.Geometry, OverlapClusterTolerance))
                    .Select(x => x.Attributes)
                    .ToList();
            }

            var matchingExtractFeatures = extractFeatures[changeFeatureAttributes.RoadSegmentId]
                .Take(1)
                .Select(x => x.Attributes)
                .ToList();
            return matchingExtractFeatures;
        }

        StreetNameLocalId CorrectStreetNameId(StreetNameLocalId id)
        {
            if (id > 0)
            {
                if (streetNameContext.IsRemoved(id))
                {
                    return StreetNameLocalId.NotApplicable;
                }

                // Only an active street name is linked to a road segment. Unlike the change upload, the inwinning does not
                // refuse a retired or rejected one: it lets go of it without a word, the same as of a removed one.
                if (streetNameContext.IsRetiredOrRejected(id))
                {
                    return StreetNameLocalId.NotApplicable;
                }

                if (streetNameContext.TryGetRenamedId(id, out var renamedToId))
                {
                    return renamedToId;
                }
            }

            return id;
        }

        RoadSegmentFeatureCompareWithDynamicAttributes CorrectStreetNameIds(RoadSegmentFeatureCompareWithDynamicAttributes changeFeatureAttributes)
        {
            if (changeFeatureAttributes.StreetNameId is not null)
            {
                return changeFeatureAttributes with
                {
                    StreetNameId = new RoadSegmentDynamicAttributeValues<StreetNameLocalId>(changeFeatureAttributes.StreetNameId.Values
                        .Select(x => (x.Coverage, x.Side, CorrectStreetNameId(x.Value))))
                };
            }

            return changeFeatureAttributes;
        }
    }

    private async Task<(List<Feature<RoadSegmentFeatureCompareWithFlatAttributes>>, ZipArchiveProblems)> ValidateMaintenanceAuthorityAndMapToInternalId(List<Feature<RoadSegmentFeatureCompareWithFlatAttributes>> changeFeatures, CancellationToken cancellationToken)
    {
        var problems = ZipArchiveProblems.None;
        var result = new List<Feature<RoadSegmentFeatureCompareWithFlatAttributes>>();

        foreach (var changeFeature in changeFeatures)
        {
            var leftMaintenanceAuthorityCode = await ValidateAndGetMaintenanceAuthorityode(changeFeature, nameof(RoadSegmentDbaseRecord.LBEHEER), changeFeature.Attributes.LeftMaintenanceAuthorityId);
            var rightMaintenanceAuthorityCode = await ValidateAndGetMaintenanceAuthorityode(changeFeature, nameof(RoadSegmentDbaseRecord.RBEHEER), changeFeature.Attributes.RightMaintenanceAuthorityId);

            result.Add(changeFeature with
            {
                Attributes = changeFeature.Attributes with
                {
                    LeftMaintenanceAuthorityId = leftMaintenanceAuthorityCode,
                    RightMaintenanceAuthorityId = rightMaintenanceAuthorityCode
                }
            });
        }

        return (result, problems);

        async Task<OrganizationId> ValidateAndGetMaintenanceAuthorityode(Feature<RoadSegmentFeatureCompareWithFlatAttributes> changeFeature, string field, OrganizationId maintenanceAuthorityCode)
        {
            var maintenanceAuthority = await _organizationCache.FindByIdOrOvoCodeOrKboNumberAsync(maintenanceAuthorityCode, cancellationToken);
            if (maintenanceAuthority is null)
            {
                var recordContext = FileName
                    .AtDbaseRecord(FeatureType.Change, changeFeature.RecordNumber)
                    .WithIdentifier(nameof(RoadSegmentDbaseRecord.WS_TEMPID), changeFeature.Attributes.TempId.ToInt32());

                problems += recordContext.RoadSegmentMaintenanceAuthorityNotKnown(field, maintenanceAuthorityCode);
                return maintenanceAuthorityCode;
            }

            maintenanceAuthorityCode = maintenanceAuthority.Code;
            return maintenanceAuthorityCode;
        }
    }

    private void GenerateNewIdForAddedRecords(ICollection<RoadSegmentFeatureCompareRecord> processedRecords, IRoadSegmentIdProvider roadSegmentIdProvider)
    {
        using var _ = _logger.TimeAction();

        foreach (var record in processedRecords
                     .Where(x => x.RecordType.Equals(RecordType.Added)))
        {
            record.RoadSegmentId = roadSegmentIdProvider.NewId();
        }
    }

    private TranslatedChanges TranslateProcessedRecords(TranslatedChanges changes, ZipArchiveEntryFeatureCompareTranslateContext context, CancellationToken cancellationToken)
    {
        var roadSegmentFeatureCompareRecords = context.GetRoadSegmentRecords(FeatureType.Change);
        foreach (var record in roadSegmentFeatureCompareRecords)
        {
            cancellationToken.ThrowIfCancellationRequested();

            switch (record.RecordType.Translation.Identifier)
            {
                case RecordType.IdenticalIdentifier:
                {
                    changes = changes.AppendIdenticalRoadSegmentId(record.RoadSegmentId);
                    break;
                }
                case RecordType.ModifiedIdentifier:
                {
                    var geometry = record.Attributes.Geometry.ToRoadSegmentGeometry();
                    var modifyRoadSegment = new ModifyRoadSegmentChange
                    {
                        RoadSegmentIdReference = new RoadSegmentIdReference(record.RoadSegmentId, record.FlatFeatures.Select(x => x.Attributes.TempId).ToArray()),
                        Geometry = geometry,
                        GeometryDrawMethod = record.Attributes.Method,
                        Status = record.Attributes.Status,
                        AccessRestriction = record.Attributes.AccessRestriction,
                        Category = record.Attributes.Category,
                        MaintenanceAuthorityId = record.Attributes.MaintenanceAuthorityId,
                        Morphology = record.Attributes.Morphology,
                        StreetNameId = record.Attributes.StreetNameId,
                        SurfaceType = record.Attributes.SurfaceType,
                        CarTrafficDirection = RoadSegmentTrafficDirectionTranslation.ToTrafficDirectionOrNull(record.Attributes.CarAccessForward, record.Attributes.CarAccessBackward),
                        BikeTrafficDirection = RoadSegmentTrafficDirectionTranslation.ToTrafficDirectionOrNull(record.Attributes.BikeAccessForward, record.Attributes.BikeAccessBackward),
                        PedestrianTrafficDirection = RoadSegmentTrafficDirectionTranslation.ToPedestrianTrafficDirectionOrNull(record.Attributes.PedestrianAccess)
                    };

                    changes = changes.AppendChange(modifyRoadSegment);
                }
                    break;
                case RecordType.AddedIdentifier:
                {
                    var geometry = record.Attributes.Geometry.ToRoadSegmentGeometry();
                    changes = changes.AppendChange(
                        new AddRoadSegmentChange
                        {
                            RoadSegmentIdReference = new RoadSegmentIdReference(record.RoadSegmentId, record.FlatFeatures.Select(x => x.Attributes.TempId).ToArray()),
                            Geometry = geometry,
                            GeometryDrawMethod = record.Attributes.Method!,
                            Status = record.Attributes.Status!,
                            AccessRestriction = record.Attributes.AccessRestriction!,
                            Category = record.Attributes.Category!,
                            MaintenanceAuthorityId = record.Attributes.MaintenanceAuthorityId!,
                            Morphology = record.Attributes.Morphology!,
                            StreetNameId = record.Attributes.StreetNameId!,
                            SurfaceType = record.Attributes.SurfaceType!,
                            CarTrafficDirection = RoadSegmentTrafficDirectionTranslation.ToTrafficDirection(record.Attributes.CarAccessForward!, record.Attributes.CarAccessBackward!),
                            BikeTrafficDirection = RoadSegmentTrafficDirectionTranslation.ToTrafficDirection(record.Attributes.BikeAccessForward!, record.Attributes.BikeAccessBackward!),
                            PedestrianTrafficDirection = RoadSegmentTrafficDirectionTranslation.ToPedestrianTrafficDirection(record.Attributes.PedestrianAccess!),
                            EuropeanRoadNumbers = [],
                            NationalRoadNumbers = []
                        }
                    );
                }
                    break;
                case RecordType.RemovedIdentifier:
                    changes = changes.AppendChange(
                        new RemoveRoadSegmentChange
                        {
                            RoadSegmentId = record.RoadSegmentId
                        }
                    );
                    break;
            }
        }

        return changes;
    }

    private void FixMultipleReUsesOfRoadSegmentIds(
        IReadOnlyCollection<RoadSegmentFeatureCompareRecord> changeRecords,
        List<RoadSegmentFeatureWithDynamicAttributes> extractFeatures,
        IRoadSegmentIdProvider roadSegmentIdProvider,
        ZipArchiveEntryFeatureCompareTranslateContext context,
        CancellationToken cancellationToken)
    {
        using var _ = _logger.TimeAction();

        var changedRoadSegmentsWhoReUseTheSameExtractRoadSegmentId = changeRecords
            .Where(x => x.RecordType != RecordType.Removed)
            .GroupBy(x => x.GetActualId())
            .Where(x => x.Count() > 1)
            .ToDictionary(x => x.Key, x => x.ToList());

        foreach (var extractFeature in extractFeatures)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (changedRoadSegmentsWhoReUseTheSameExtractRoadSegmentId.TryGetValue(extractFeature.Attributes.RoadSegmentId, out var matchedChangedFeatures))
            {
                var matchingFeaturesSortedByOverlapPercentage = matchedChangedFeatures
                    .OrderByDescending(x => x.Attributes.Geometry.CalculateOverlapPercentage(extractFeature.Attributes.Geometry, OverlapClusterTolerance))
                    .ToList();

                var featureWhoGetsTheExtractId = matchingFeaturesSortedByOverlapPercentage.First();
                featureWhoGetsTheExtractId.RoadSegmentId = extractFeature.Attributes.RoadSegmentId;
                if (featureWhoGetsTheExtractId.RecordType != RecordType.Identical)
                {
                    featureWhoGetsTheExtractId.RecordType = RecordType.Modified;
                    featureWhoGetsTheExtractId.GeometryChanged = !featureWhoGetsTheExtractId.Attributes.Geometry.IsReasonablyEqualTo(extractFeature.Attributes.Geometry, context.Tolerances);
                }

                foreach (var matchedFeature in matchingFeaturesSortedByOverlapPercentage.Skip(1))
                {
                    matchedFeature.RoadSegmentId = roadSegmentIdProvider.NewId();
                    matchedFeature.RecordType = RecordType.Added;
                    matchedFeature.GeometryChanged = false;
                }
            }
        }
    }

    private void AddExtractRecordsToContext(
        List<RoadSegmentFeatureWithDynamicAttributes> extractFeatures,
        ZipArchiveEntryFeatureCompareTranslateContext context,
        CancellationToken cancellationToken)
    {
        var changeRoadSegmentRecords = context.GetRoadSegmentRecords(FeatureType.Change);

        foreach (var extractFeature in extractFeatures)
        {
            cancellationToken.ThrowIfCancellationRequested();

            context.AddRoadSegmentRecords([
                new RoadSegmentFeatureCompareRecord(
                    FeatureType.Extract,
                    extractFeature.RecordNumber,
                    extractFeature.Attributes,
                    extractFeature.FlatFeatures,
                    extractFeature.Attributes.RoadSegmentId,
                    RecordType.Identical)
            ]);

            var hasProcessedRoadSegment = changeRoadSegmentRecords.Any(x =>
                x.GetActualId() == extractFeature.Attributes.RoadSegmentId && x.RecordType != RecordType.Added);
            if (!hasProcessedRoadSegment)
            {
                context.AddRoadSegmentRecords([
                    new RoadSegmentFeatureCompareRecord(
                        FeatureType.Change,
                        extractFeature.RecordNumber,
                        extractFeature.Attributes,
                        extractFeature.FlatFeatures,
                        extractFeature.Attributes.RoadSegmentId,
                        RecordType.Removed)
                ]);
            }
        }
    }

    private async Task<(List<Feature<RoadSegmentFeatureCompareWithFlatAttributes>> changeFeatures, ZipArchiveProblems problems)> ValidateStreetNameAndFixMaintenanceAuthority(
        List<Feature<RoadSegmentFeatureCompareWithFlatAttributes>> changeFeatures,
        IRoadSegmentFeatureCompareStreetNameContext streetNameContext,
        ZipArchiveEntryFeatureCompareTranslateContext context,
        CancellationToken cancellationToken)
    {
        using var _ = _logger.TimeAction();

        if (!changeFeatures.Any())
        {
            return (changeFeatures, ZipArchiveProblems.None);
        }

        var problems = ZipArchiveProblems.None;

        foreach (var feature in context.ChangedRoadSegments.Values)
        {
            var recordContext = FileName
                .AtDbaseRecord(FeatureType.Change, feature.RecordNumber)
                .WithIdentifier(nameof(RoadSegmentDbaseRecord.WS_TEMPID), feature.Attributes.TempId.ToInt32());

            problems += GetProblemsForStreetNameId(recordContext, feature.Attributes.LeftSideStreetNameId, true, streetNameContext);
            problems += GetProblemsForStreetNameId(recordContext, feature.Attributes.RightSideStreetNameId, false, streetNameContext);
        }

        (changeFeatures, var maintenanceAuthorityProblems) = await ValidateMaintenanceAuthorityAndMapToInternalId(changeFeatures, cancellationToken);
        problems += maintenanceAuthorityProblems;

        changeFeatures = CorrectMaintenanceAuthorityByStreetNameMunicipality(changeFeatures, streetNameContext);

        return (changeFeatures, problems);
    }

    // GAWR-7780: see MaintenanceAuthorityByStreetNameMunicipality. It runs on the internal maintenance authority codes,
    // which is what a municipality's NIS code is compared against.
    private static List<Feature<RoadSegmentFeatureCompareWithFlatAttributes>> CorrectMaintenanceAuthorityByStreetNameMunicipality(
        List<Feature<RoadSegmentFeatureCompareWithFlatAttributes>> changeFeatures,
        IRoadSegmentFeatureCompareStreetNameContext streetNameContext)
    {
        return changeFeatures
            .Select(changeFeature =>
            {
                var attributes = changeFeature.Attributes;
                if (!TryGetNisCode(attributes.LeftSideStreetNameId, out var leftNisCode)
                    || !TryGetNisCode(attributes.RightSideStreetNameId, out var rightNisCode)
                    || !MaintenanceAuthorityByStreetNameMunicipality.TryCorrect(
                        leftNisCode,
                        rightNisCode,
                        attributes.LeftMaintenanceAuthorityId,
                        attributes.RightMaintenanceAuthorityId,
                        out var leftMaintenanceAuthorityId,
                        out var rightMaintenanceAuthorityId))
                {
                    return changeFeature;
                }

                return changeFeature with
                {
                    Attributes = attributes with
                    {
                        LeftMaintenanceAuthorityId = leftMaintenanceAuthorityId,
                        RightMaintenanceAuthorityId = rightMaintenanceAuthorityId
                    }
                };
            })
            .ToList();

        bool TryGetNisCode(StreetNameLocalId streetNameId, out string nisCode)
        {
            nisCode = string.Empty;
            return streetNameId > 0 && streetNameContext.TryGetNisCode(streetNameId, out nisCode);
        }
    }

    private async Task<OgcFeaturesCache> GetOgcFeaturesCache(ZipArchiveEntryFeatureCompareTranslateContext context, CancellationToken cancellationToken)
    {
        using var _ = _logger.TimeAction();

        var ogcFeatures = await _ogcApiFeaturesDownloader.DownloadFeaturesAsync(
            ["KNW", "WBN"],
            context.TransactionZone.Geometry.Value.Boundary.EnvelopeInternal,
            context.TransactionZone.Geometry.Value.SRID,
            cancellationToken);

        return new OgcFeaturesCache(ogcFeatures);
    }

    private static ZipArchiveProblems GetProblemsForStreetNameId(IDbaseFileRecordProblemBuilder recordContext, StreetNameLocalId? id, bool leftSide, IRoadSegmentFeatureCompareStreetNameContext streetNameContext)
    {
        var problems = ZipArchiveProblems.None;

        if (id > 0)
        {
            if (!streetNameContext.IsValid(id.Value))
            {
                return problems + (leftSide
                    ? recordContext.LeftStreetNameIdOutOfRange(id.Value)
                    : recordContext.RightStreetNameIdOutOfRange(id.Value));
            }

            if (streetNameContext.IsRemoved(id.Value))
            {
                return problems + (leftSide
                    ? recordContext.LeftStreetNameIdIsRemoved(id.Value)
                    : recordContext.RightStreetNameIdIsRemoved(id.Value));
            }

            if (streetNameContext.TryGetRenamedId(id.Value, out var renamedToId))
            {
                return problems + (leftSide
                    ? recordContext.LeftStreetNameIdIsRenamed(id.Value, renamedToId)
                    : recordContext.RightStreetNameIdIsRenamed(id.Value, renamedToId));
            }
        }

        return problems;
    }
}

public sealed class ExtractRoadSegmentIdProvider : IRoadSegmentIdProvider
{
    public RoadSegmentId NewId()
    {
        throw new InvalidOperationException("It should not be needed to generate a new ID for extract road segments.");
    }
}
