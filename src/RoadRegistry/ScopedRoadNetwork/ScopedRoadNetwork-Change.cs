namespace RoadRegistry.ScopedRoadNetwork;

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Be.Vlaanderen.Basisregisters.GrAr.Provenance;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using RoadRegistry.Extensions;
using RoadRegistry.GradeSeparatedJunction.Changes;
using RoadRegistry.RoadNode.Changes;
using RoadRegistry.RoadSegment;
using RoadRegistry.RoadSegment.Changes;
using RoadRegistry.ScopedRoadNetwork.Events.V2;
using RoadRegistry.ScopedRoadNetwork.ValueObjects;
using RoadRegistry.ValueObjects.ProblemCodes;
using RoadRegistry.ValueObjects.Problems;
using RoadNode = RoadRegistry.RoadNode.RoadNode;
using GradeSeparatedJunction = RoadRegistry.GradeSeparatedJunction.GradeSeparatedJunction;
using GradeJunction = RoadRegistry.GradeJunction.GradeJunction;

public partial class ScopedRoadNetwork
{
    public RoadNetworkChangeResult Change(RoadNetworkChanges changes, DownloadId? downloadId, IRoadNetworkIdGenerator idGenerator, ILogger? logger = null)
    {
        logger ??= NullLogger.Instance;
        using var _ = logger.TimeAction();

        // Ensure spatial indexes are built once at the start for optimal performance
        RebuildSpatialIndexes(logger);

        var context = new ScopedRoadNetworkChangeContext(this, changes.Provenance, logger);

        RegisterOriginalRoadNodeIds(changes, context);

        var problems = ApplyChanges(changes, idGenerator, context);

        if (!problems.HasError())
        {
            problems += AfterChangesApplied(idGenerator, context, RoadSegmentMerging.NotAllowed, MissingGradeSeparatedJunction.Allowed);
        }

        if (!problems.HasError() && changes.Any())
        {
            Apply(new RoadNetworkWasChanged
            {
                RoadNetworkId = RoadNetworkId,
                ScopeGeometry = changes.BuildScopeGeometry()?.ToGeometryObject(),
                DownloadId = downloadId,
                Summary = new RoadNetworkChangedSummary(context.Summary),
                Provenance = new ProvenanceData(changes.Provenance)
            });
        }

        return new RoadNetworkChangeResult(WithOriginalRoadNodeIds(Problems.None.AddRange(problems.Distinct()), context), context.Summary);
    }

    // Records a summary event on the scoped road network aggregate itself, so its document is persisted and carries the
    // SummaryOfLastChange. Used by the split operations, which apply their mutations directly rather than via Change.
    private void ApplyChangeSummary(ScopedRoadNetworkChangeContext context, Provenance provenance)
    {
        Apply(new RoadNetworkWasChanged
        {
            RoadNetworkId = RoadNetworkId,
            ScopeGeometry = null,
            DownloadId = null,
            Summary = new RoadNetworkChangedSummary(context.Summary),
            Provenance = new ProvenanceData(provenance)
        });
    }

    private Problems ApplyChanges(RoadNetworkChanges changes, IRoadNetworkIdGenerator idGenerator, ScopedRoadNetworkChangeContext context)
    {
        using var _ = context.Logger.TimeAction();

        var problems = Problems.None;

        foreach (var roadNetworkChange in changes)
        {
            switch (roadNetworkChange)
            {
                case AddRoadNodeChange change:
                    problems += AddRoadNodeFromUpload(change, idGenerator, context);
                    break;
                case ModifyRoadNodeChange change:
                    problems += ModifyRoadNode(change, context);
                    break;
                case RemoveRoadNodeChange change:
                    problems += RemoveRoadNode(change.RoadNodeId, context);
                    break;

                case AddRoadSegmentChange change:
                    problems += AddRoadSegment(change, idGenerator, context);
                    break;
                case ModifyRoadSegmentChange change:
                    problems += ModifyRoadSegment(change, context);
                    break;
                case RemoveRoadSegmentChange change:
                    problems += HistorizeRoadSegment(change.RoadSegmentId, context);
                    break;
                case AddRoadSegmentToEuropeanRoadChange change:
                    problems += ModifyRoadSegmentRoads(change.RoadSegmentId, segment =>
                        segment.AddEuropeanRoad(change with
                        {
                            RoadSegmentId = context.IdTranslator.TranslateToPermanentId(change.RoadSegmentId)
                        }, changes.Provenance), context.Summary);
                    break;
                case RemoveRoadSegmentFromEuropeanRoadChange change:
                    problems += ModifyRoadSegmentRoads(change.RoadSegmentId, segment =>
                        segment.RemoveEuropeanRoad(change with
                        {
                            RoadSegmentId = context.IdTranslator.TranslateToPermanentId(change.RoadSegmentId)
                        }, changes.Provenance), context.Summary);
                    break;
                case AddRoadSegmentToNationalRoadChange change:
                    problems += ModifyRoadSegmentRoads(change.RoadSegmentId, segment =>
                        segment.AddNationalRoad(change with
                        {
                            RoadSegmentId = context.IdTranslator.TranslateToPermanentId(change.RoadSegmentId)
                        }, changes.Provenance), context.Summary);
                    break;
                case RemoveRoadSegmentFromNationalRoadChange change:
                    problems += ModifyRoadSegmentRoads(change.RoadSegmentId, segment =>
                        segment.RemoveNationalRoad(change with
                        {
                            RoadSegmentId = context.IdTranslator.TranslateToPermanentId(change.RoadSegmentId)
                        }, changes.Provenance), context.Summary);
                    break;

                case AddGradeSeparatedJunctionChange change:
                    problems += AddGradeSeparatedJunction(change, idGenerator, context);
                    break;
                case ModifyGradeSeparatedJunctionChange change:
                    problems += ModifyGradeSeparatedJunction(change, context);
                    break;
                case RemoveGradeSeparatedJunctionChange change:
                    problems += RemoveGradeSeparatedJunction(change.GradeSeparatedJunctionId, context);
                    break;

                default:
                    throw new NotImplementedException($"{roadNetworkChange.GetType().Name} is not implemented.");
            }
        }

        return problems;
    }

    // merging: see RoadNode.VerifyTopologyAndUpdateType. An inwinning reshapes a municipality as a whole
    // and may take an unnecessary node out by merging the two segments hanging off it. A delivery through the
    // bijhouding does not: cutting a road segment in LARA leaves a validatieknoop behind, and an extract taken right
    // after that carries it. The bijwerker who downloads such an extract cannot be expected to clean it up, so the
    // node stays where it is.
    //
    // missingGradeSeparatedJunction: see MissingGradeSeparatedJunction. The bijhouding lets a crossing without an
    // ongelijkgrondse kruising through, the inwinning refuses it.
    private Problems AfterChangesApplied(IRoadNetworkIdGenerator idGenerator, ScopedRoadNetworkChangeContext context, RoadSegmentMerging merging, MissingGradeSeparatedJunction missingGradeSeparatedJunction)
    {
        var problems = VerifyRoadNodesTopologyAndUpdateTypeAfterChange(idGenerator, context, merging);

        problems = problems
                   + VerifyRoadSegmentsTopologyAfterChange(context)
                   + VerifyGradeSeparatedJunctionsAfterChange(context);

        if (!problems.HasError())
        {
            problems += VerifyAndUpdateJunctions(idGenerator, context, missingGradeSeparatedJunction);
        }

        return problems;
    }

    // Deliberately not limited to the migrated road nodes, unlike the ongelijkgrondse kruisingen below. A road node's
    // type is not uploaded but derived from what hangs off it, and it is this verification that derives it - so it is
    // what turns a V1 node, which carries no type, into a V2 one. Skipping the non-migrated nodes here would leave
    // them without a type forever.
    //
    // With one exception: a road node that is not collected yet, that the change does not touch, and that it only
    // reaches because a road of its own no longer runs there, while other roads that are not collected yet either
    // still do. That is the road node across the border of an inwinning: the uploader removed the road that crossed
    // it, the feature compare left the road node out because it is the neighbouring municipality's to collect, and
    // the roads still running to it are the neighbour's. Deriving a type for it here would make it look collected
    // without ever having been - HasMigrated() goes by the type - and the neighbour's upload would then modify it
    // instead of collecting it. So it is left exactly as it was, for the upload that collects those roads.
    //
    // When no road at all is left at such a road node it is nobody's to collect any more, and it is verified like
    // any other so the change is told that it leaves a road node behind without a road.
    private Problems VerifyRoadNodesTopologyAndUpdateTypeAfterChange(IRoadNetworkIdGenerator idGenerator, ScopedRoadNetworkChangeContext context, RoadSegmentMerging merging)
    {
        using var _ = context.Logger.TimeAction();

        var problems = Problems.None;

        // The road nodes the change touched itself, and the ones a road it touched still runs to.
        var ownRoadNodeIds = _roadNodes.Values.Where(x => x.HasChanges()).Select(x => x.RoadNodeId)
            .Concat(_roadSegments.Values.Where(x => x.HasChanges() && !x.IsRemoved).SelectMany(x => x.GetNodeIds()))
            .ToHashSet();

        // Those, and the ones a road it touched ran to before: the road nodes of a removed road segment, which keeps
        // them, and the ones a road segment was unhooked from.
        var roadNodes = _roadNodes.Values.Where(x => x.HasChanges()).Select(x => x.RoadNodeId)
            .Concat(_roadSegments.Values.Where(x => x.HasChanges()).SelectMany(x => x.GetNodeIds()))
            .Concat(context.UnhookedRoadNodeIds)
            .Distinct()
            .Select(x => _roadNodes[x])
            .Where(x => !x.IsRemoved)
            .Where(x => ownRoadNodeIds.Contains(x.RoadNodeId) || !IsLeftForAnotherInwinningToCollect(x))
            .ToArray();

        return roadNodes
            .Aggregate(problems, (p, x) => p + x.VerifyTopologyAndUpdateType(_roadSegmentsSpatialIndex, idGenerator, context, merging));
    }

    private bool IsLeftForAnotherInwinningToCollect(RoadNode roadNode)
    {
        if (roadNode.HasMigrated())
        {
            return false;
        }

        var roadSegments = GetNonRemovedRoadSegments()
            .Where(x => x.StartNodeId == roadNode.RoadNodeId || x.EndNodeId == roadNode.RoadNodeId)
            .ToArray();

        return roadSegments.Length > 0 && roadSegments.All(x => !x.HasMigrated());
    }

    private Problems VerifyRoadSegmentsTopologyAfterChange(ScopedRoadNetworkChangeContext context)
    {
        using var _ = context.Logger.TimeAction();

        return _roadSegments.Values
            .Where(x => x.HasChanges() && !x.IsRemoved && x.Status == RoadSegmentStatusV2.Gerealiseerd)
            .AsParallel()
            .WithDegreeOfParallelism(Debugger.IsAttached ? 1 : Environment.ProcessorCount)
            .Aggregate(
                Problems.None,
                (p, x) => p + x.VerifyTopology(context),
                (p1, p2) => p1 + p2,
                finalResult => finalResult);
    }

    // Only the ongelijkgrondse kruisingen that have migrated are judged here. A kruising migrates together with the
    // road segments it crosses, so one that is still V1 - it carries no type - sits on road segments that are still V1
    // as well, and neither it nor they are part of the change being verified.
    //
    // That matters because V1 allowed two kruisingen on one and the same segment pair and the migration does not
    // correct that: the scope loaded for a change can hold a pair of V1 kruisingen that the change neither carries nor
    // has to carry, and reporting those as not unique asks whoever is changing something else to fix data they cannot
    // reach. Both what is verified and what it is compared against are therefore limited to the migrated kruisingen.
    private Problems VerifyGradeSeparatedJunctionsAfterChange(ScopedRoadNetworkChangeContext context)
    {
        using var _ = context.Logger.TimeAction();

        var problems = Problems.None;

        var migratedJunctions = _gradeSeparatedJunctions.Values
            .Where(x => !x.IsRemoved && x.HasMigrated())
            .ToList();

        var changedJunctions = migratedJunctions
            .Where(x => x.HasChanges())
            .ToList();

        // Optimize: Use Dictionary for O(n) duplicate detection instead of O(n log n) GroupBy
        var junctionsBySegmentPair = new Dictionary<(int Min, int Max), List<GradeSeparatedJunction>>();

        foreach (var junction in migratedJunctions)
        {
            var key = (
                Math.Min(junction.LowerRoadSegmentId.ToInt32(), junction.UpperRoadSegmentId.ToInt32()),
                Math.Max(junction.LowerRoadSegmentId.ToInt32(), junction.UpperRoadSegmentId.ToInt32())
            );

            if (!junctionsBySegmentPair.TryGetValue(key, out var list))
            {
                list = [];
                junctionsBySegmentPair[key] = list;
            }

            list.Add(junction);
        }

        // Find duplicates
        foreach (var pair in junctionsBySegmentPair)
        {
            var junctionsList = pair.Value;
            if (junctionsList.Count <= 1)
            {
                continue;
            }

            var firstJunctionId = junctionsList[0].GradeSeparatedJunctionId;

            for (var i = 1; i < junctionsList.Count; i++)
            {
                problems += new GradeSeparatedJunctionNotUnique(firstJunctionId, junctionsList[i].GradeSeparatedJunctionId);
            }
        }

        return changedJunctions
            .AsParallel()
            .WithDegreeOfParallelism(Debugger.IsAttached ? 1 : Environment.ProcessorCount)
            .Aggregate(
                problems,
                (p, x) => p + x.VerifyTopology(context),
                (p1, p2) => p1 + p2,
                finalResult => finalResult);
    }

    private Problems AddRoadNode(AddRoadNodeChange change, IRoadNetworkIdGenerator idGenerator, ScopedRoadNetworkChangeContext context)
    {
        var (roadNode, problems) = RoadNode.Add(change, context.Provenance, idGenerator, context.OrdinalProvider);
        if (problems.HasError())
        {
            return problems;
        }

        problems += context.IdTranslator.RegisterMapping(change.OriginalId ?? change.TemporaryId, roadNode!.RoadNodeId);
        if (problems.HasError())
        {
            return problems;
        }

        _roadNodes.Add(roadNode.RoadNodeId, roadNode);
        _roadNodesSpatialIndex.Insert(roadNode.Geometry.Value.EnvelopeInternal, roadNode);
        context.Summary.RoadNodes.Added.Add(roadNode.RoadNodeId);

        return problems;
    }

    private Problems ModifyRoadNode(ModifyRoadNodeChange change, ScopedRoadNetworkChangeContext context)
    {
        if (!_roadNodes.TryGetValue(change.RoadNodeId, out var roadNode) || roadNode.IsRemoved)
        {
            return Problems.Single(roadNode is null
                ? new RoadNodeNotFound(change.RoadNodeId)
                : (Error)new RoadNodeIsRemoved(change.RoadNodeId));
        }

        var oldEnvelope = roadNode.Geometry.Value.EnvelopeInternal;
        var problems = roadNode.Modify(change, context.Provenance);
        if (problems.HasError() || roadNode.GetRecordedChanges().Count == 0)
        {
            return problems;
        }

        _roadNodesSpatialIndex.Update(oldEnvelope, roadNode.Geometry.Value.EnvelopeInternal, roadNode);
        context.Summary.RoadNodes.Modified.Add(roadNode.RoadNodeId);

        return problems;
    }

    private Problems RemoveRoadNode(RoadNodeId roadNodeId, ScopedRoadNetworkChangeContext context)
    {
        // A node already gone is nothing to remove again. Merging the four road segments of an echte knoop reaches
        // this twice - once per pair - and the second time there is nothing left to do but say so once.
        if (!_roadNodes.TryGetValue(roadNodeId, out var roadNode) || roadNode.IsRemoved)
        {
            return Problems.None;
        }

        var problems = roadNode.Remove(context.Provenance);
        if (problems.HasError())
        {
            return problems;
        }

        _roadNodesSpatialIndex.Remove(roadNode.Geometry.Value.EnvelopeInternal, roadNode);
        context.Summary.RoadNodes.Removed.Add(roadNode.RoadNodeId);

        return problems;
    }

    private Problems AddRoadSegment(AddRoadSegmentChange change, IRoadNetworkIdGenerator idGenerator, ScopedRoadNetworkChangeContext context)
    {
        var (roadSegment, problems) = RoadSegment.Add(change, idGenerator, context);
        if (problems.HasError())
        {
            return problems;
        }

        problems += context.IdTranslator.RegisterMapping(change.RoadSegmentIdReference, roadSegment!.RoadSegmentId);
        if (problems.HasError())
        {
            return problems;
        }

        _roadSegments.Add(roadSegment.RoadSegmentId, roadSegment);
        _roadSegmentsSpatialIndex.Insert(roadSegment.Geometry.Value.EnvelopeInternal, roadSegment);
        context.Summary.RoadSegments.Added.Add(roadSegment.RoadSegmentId);

        return problems;
    }

    private Problems ModifyRoadSegment(ModifyRoadSegmentChange change, ScopedRoadNetworkChangeContext context)
    {
        var problems = Problems.WithContext(change.RoadSegmentIdReference);

        if (!_roadSegments.TryGetValue(change.RoadSegmentIdReference.RoadSegmentId, out var roadSegment) || roadSegment.IsRemoved)
        {
            return problems + (roadSegment is null ? new RoadSegmentNotFound() : (Error)new RoadSegmentIsRemoved());
        }

        problems += context.IdTranslator.RegisterMapping(change.RoadSegmentIdReference, roadSegment.RoadSegmentId);
        if (problems.HasError())
        {
            return problems;
        }

        var oldEnvelope = roadSegment.Geometry.Value.EnvelopeInternal;
        var previousRoadNodeIds = roadSegment.GetNodeIds().ToArray();
        problems = roadSegment.Modify(change, context);
        if (problems.HasError() || roadSegment.GetRecordedChanges().Count == 0)
        {
            return problems;
        }

        context.UnhookedRoadNodeIds.UnionWith(previousRoadNodeIds.Where(x => !roadSegment.GetNodeIds().Contains(x)));

        _roadSegmentsSpatialIndex.Update(oldEnvelope, roadSegment.Geometry.Value.EnvelopeInternal, roadSegment);
        context.Summary.RoadSegments.Modified.Add(roadSegment.RoadSegmentId);

        problems += TryToRemoveLinkedGradeJunctions(roadSegment.RoadSegmentId, context);

        return problems;
    }

    private Problems ModifyRoadSegmentRoads(RoadSegmentId roadSegmentId, Func<RoadSegment, Problems> modify, RoadNetworkChangesSummary summary)
    {
        var problems = Problems.WithContext(roadSegmentId);

        if (!_roadSegments.TryGetValue(roadSegmentId, out var roadSegment) || roadSegment.IsRemoved)
        {
            return problems + (roadSegment is null ? new RoadSegmentNotFound() : (Error)new RoadSegmentIsRemoved());
        }

        // A road number the road segment already has, or never had, records nothing - and what records nothing is
        // not reported as a change.
        var recordedChanges = roadSegment.GetRecordedChanges().Count;
        var oldEnvelope = roadSegment.Geometry.Value.EnvelopeInternal;
        problems += modify(roadSegment);
        if (problems.HasError() || roadSegment.GetRecordedChanges().Count == recordedChanges)
        {
            return problems;
        }

        _roadSegmentsSpatialIndex.Update(oldEnvelope, roadSegment.Geometry.Value.EnvelopeInternal, roadSegment);
        summary.RoadSegments.Modified.Add(roadSegmentId);
        return problems;
    }

    // An upload never removes a road segment it leaves out: the road it was is kept on record, historized along the
    // status path that leads there (see RoadSegmentStatusPaths). Coming loose from the network takes its crossings
    // with it - a crossing is a statement about two realized roads - and the road nodes it hung off are verified
    // afterwards like any other road node the change touched.
    private Problems HistorizeRoadSegment(RoadSegmentId roadSegmentId, ScopedRoadNetworkChangeContext context)
    {
        if (!_roadSegments.TryGetValue(roadSegmentId, out var roadSegment) || roadSegment.IsRemoved)
        {
            return Problems.None;
        }

        var recordedChanges = roadSegment.GetRecordedChanges().Count;
        var previousRoadNodeIds = roadSegment.GetNodeIds().ToArray();

        var problems = roadSegment.Historize(context);
        if (problems.HasError() || roadSegment.GetRecordedChanges().Count == recordedChanges)
        {
            return problems;
        }

        context.UnhookedRoadNodeIds.UnionWith(previousRoadNodeIds.Where(x => !roadSegment.GetNodeIds().Contains(x)));
        context.Summary.RoadSegments.Modified.Add(roadSegment.RoadSegmentId);

        problems += TryToRemoveLinkedGradeJunctions(roadSegmentId, context);
        problems += TryToRemoveLinkedGradeSeparatedJunctions(roadSegmentId, context);

        return problems;
    }

    private Problems TryToRemoveLinkedGradeJunctions(RoadSegmentId roadSegmentId, ScopedRoadNetworkChangeContext context)
    {
        var problems = Problems.None;

        var roadSegment = _roadSegments[roadSegmentId];
        if (roadSegment.IsRemoved || roadSegment.Status != RoadSegmentStatusV2.Gerealiseerd)
        {
            var linkedJunctions = _gradeJunctions.Values
                .Where(x => !x.IsRemoved && x.IsConnectedTo(roadSegmentId))
                .ToArray();
            foreach (var junction in linkedJunctions)
            {
                problems += RemoveGradeJunction(junction.GradeJunctionId, context);
            }
        }

        return problems;
    }

    private Problems TryToRemoveLinkedGradeSeparatedJunctions(RoadSegmentId roadSegmentId, ScopedRoadNetworkChangeContext context)
    {
        var problems = Problems.None;

        var roadSegment = _roadSegments[roadSegmentId];
        if (roadSegment.IsRemoved || roadSegment.Status != RoadSegmentStatusV2.Gerealiseerd)
        {
            var linkedJunctions = _gradeSeparatedJunctions.Values
                .Where(x => !x.IsRemoved && x.IsConnectedTo(roadSegmentId))
                .ToArray();

            foreach (var junction in linkedJunctions)
            {
                problems += RemoveGradeSeparatedJunction(junction.GradeSeparatedJunctionId, context);
            }
        }

        return problems;
    }

    private Problems AddGradeSeparatedJunction(AddGradeSeparatedJunctionChange change, IRoadNetworkIdGenerator idGenerator, ScopedRoadNetworkChangeContext context)
    {
        change = change with
        {
            LowerRoadSegmentId = context.IdTranslator.TranslateToPermanentId(change.LowerRoadSegmentId),
            UpperRoadSegmentId = context.IdTranslator.TranslateToPermanentId(change.UpperRoadSegmentId)
        };

        if (!RoadSegments.TryGetValue(change.LowerRoadSegmentId, out var lowerSegment) || lowerSegment.IsRemovedOrHistorized())
        {
            lowerSegment = null;
        }
        if (!RoadSegments.TryGetValue(change.UpperRoadSegmentId, out var upperSegment) || upperSegment.IsRemovedOrHistorized())
        {
            upperSegment = null;
        }
        var geometry = lowerSegment is not null && upperSegment is not null
            ? JunctionGeometryCalculator.Calculate(lowerSegment.Geometry, upperSegment.Geometry)
            : null;

        // A grade separated junction must have a point geometry (the intersection of its two segments). If none can be
        // computed the junction is invalid, so it is not added and the reason is reported: a missing/removed segment,
        // or two segments that do not intersect.
        if (geometry is null)
        {
            var geometryProblems = Problems.WithContext(change.TemporaryId);
            if (upperSegment is null)
            {
                geometryProblems += new Error(ProblemCode.GradeSeparatedJunction.UpperSegmentMissing.ToString(),
                    context.IdTranslator.TranslateToTemporaryId(change.UpperRoadSegmentId).ToRoadSegmentProblemParameters().ToArray());
            }
            if (lowerSegment is null)
            {
                geometryProblems += new Error(ProblemCode.GradeSeparatedJunction.LowerSegmentMissing.ToString(),
                    context.IdTranslator.TranslateToTemporaryId(change.LowerRoadSegmentId).ToRoadSegmentProblemParameters().ToArray());
            }
            if (upperSegment is not null && lowerSegment is not null)
            {
                geometryProblems += new Error(ProblemCode.GradeSeparatedJunction.UpperAndLowerDoNotIntersect.ToString(),
                    Enumerable.Empty<ProblemParameter>()
                        .Concat(context.IdTranslator.TranslateToTemporaryId(change.LowerRoadSegmentId).ToRoadSegmentProblemParameters("LowerWegsegment"))
                        .Concat(context.IdTranslator.TranslateToTemporaryId(change.UpperRoadSegmentId).ToRoadSegmentProblemParameters("UpperWegsegment"))
                        .ToArray());
            }
            return geometryProblems;
        }

        var (gradeSeparatedJunction, problems) = GradeSeparatedJunction.Add(change, geometry, context.Provenance, idGenerator, context.OrdinalProvider);
        if (problems.HasError())
        {
            return problems;
        }

        problems += context.IdTranslator.RegisterMapping(change.TemporaryId, gradeSeparatedJunction!.GradeSeparatedJunctionId);
        if (problems.HasError())
        {
            return problems;
        }

        _gradeSeparatedJunctions.Add(gradeSeparatedJunction.GradeSeparatedJunctionId, gradeSeparatedJunction);
        context.Summary.GradeSeparatedJunctions.Added.Add(gradeSeparatedJunction.GradeSeparatedJunctionId);

        return problems;
    }

    private Problems ModifyGradeSeparatedJunction(ModifyGradeSeparatedJunctionChange change, ScopedRoadNetworkChangeContext context)
    {
        var problems = Problems.WithContext(change.GradeSeparatedJunctionId);

        if (!_gradeSeparatedJunctions.TryGetValue(change.GradeSeparatedJunctionId, out var junction) || junction.IsRemoved)
        {
            return problems + (junction is null
                ? new GradeSeparatedJunctionNotFound()
                : (Error)new GradeSeparatedJunctionIsRemoved(change.GradeSeparatedJunctionId));
        }

        change = change with
        {
            LowerRoadSegmentId = change.LowerRoadSegmentId is not null
                ? context.IdTranslator.TranslateToPermanentId(change.LowerRoadSegmentId.Value)
                : null,
            UpperRoadSegmentId = change.UpperRoadSegmentId is not null
                ? context.IdTranslator.TranslateToPermanentId(change.UpperRoadSegmentId.Value)
                : null
        };

        problems += junction.Modify(change, context.Provenance);
        if (problems.HasError())
        {
            return problems;
        }

        context.Summary.GradeSeparatedJunctions.Modified.Add(junction.GradeSeparatedJunctionId);
        return problems;
    }

    private Problems RemoveGradeSeparatedJunction(GradeSeparatedJunctionId gradeSeparatedJunctionId, ScopedRoadNetworkChangeContext context)
    {
        if (!_gradeSeparatedJunctions.TryGetValue(gradeSeparatedJunctionId, out var gradeSeparatedJunction) || gradeSeparatedJunction.IsRemoved)
        {
            return Problems.None;
        }

        var problems = gradeSeparatedJunction.Remove(context.Provenance);
        if (problems.HasError())
        {
            return problems;
        }

        context.Summary.GradeSeparatedJunctions.Removed.Add(gradeSeparatedJunction.GradeSeparatedJunctionId);
        return problems;
    }

    private Problems AddGradeJunction(
        RoadSegmentId roadSegmentId1,
        RoadSegmentId roadSegmentId2,
        JunctionGeometry? geometry,
        IRoadNetworkIdGenerator idGenerator,
        ScopedRoadNetworkChangeContext context)
    {
        var gradeJunction = GradeJunction.Add(roadSegmentId1, roadSegmentId2, geometry, context.Provenance, idGenerator, context.OrdinalProvider);

        _gradeJunctions.Add(gradeJunction.GradeJunctionId, gradeJunction);
        context.Summary.GradeJunctions.Added.Add(gradeJunction.GradeJunctionId);

        return Problems.None;
    }

    private Problems RemoveGradeJunction(GradeJunctionId gradeJunctionId, ScopedRoadNetworkChangeContext context)
    {
        if (!_gradeJunctions.TryGetValue(gradeJunctionId, out var gradeJunction) || gradeJunction.IsRemoved)
        {
            return Problems.None;
        }

        var problems = gradeJunction.Remove(context.Provenance);
        if (problems.HasError())
        {
            return problems;
        }

        context.Summary.GradeJunctions.Removed.Add(gradeJunction.GradeJunctionId);
        return problems;
    }
}
