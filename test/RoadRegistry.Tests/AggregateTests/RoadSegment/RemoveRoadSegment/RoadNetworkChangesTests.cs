namespace RoadRegistry.Tests.AggregateTests.RoadSegment.RemoveRoadSegment;

using AutoFixture;
using FluentAssertions;
using NetTopologySuite.Geometries;
using RoadRegistry.RoadNetwork;
using RoadRegistry.RoadSegment.Changes;
using RoadRegistry.Tests.AggregateTests;
using ScopedRoadNetwork;

public class RoadNetworkChangesTests
{
    private readonly IFixture _fixture;

    public RoadNetworkChangesTests()
    {
        _fixture = new RoadNetworkTestDataV2().Fixture;
    }

    [Fact]
    public void ThenRoadSegmentIdIsRegistered()
    {
        var change = _fixture.Create<RemoveRoadSegmentChange>();
        var changes = RoadNetworkChanges.Start()
            .Add(change);

        changes.Ids.RoadSegmentIds.Should().Contain(change.RoadSegmentId);

        var scope = changes.BuildScopeGeometry();
        ((IComparable<Geometry>)scope).Should().BeNull();
    }

    // Named a second time as removed, so the road segments that still run to its road nodes are loaded with it.
    [Fact]
    public void ThenRoadSegmentIdIsRegisteredAsRemoved()
    {
        var change = _fixture.Create<RemoveRoadSegmentChange>();
        var changes = RoadNetworkChanges.Start()
            .Add(change);

        changes.Ids.RemovedRoadSegmentIds.Should().BeEquivalentTo([change.RoadSegmentId]);
    }

    [Fact]
    public void ThenAModifiedRoadSegmentIdIsNotRegisteredAsRemoved()
    {
        var changes = RoadNetworkChanges.Start()
            .Add(_fixture.Create<ModifyRoadSegmentChange>());

        changes.Ids.RemovedRoadSegmentIds.Should().BeEmpty();
    }
}
