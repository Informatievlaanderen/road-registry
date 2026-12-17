namespace RoadRegistry.IntegrationV2.Schema.Records;

using System.Collections.Generic;
using System.Text.Json;

// Everything a road segment can have more than one of, stored as one json document on its row. What a query has to filter
// on can get a computed column with an index of its own.
//
// Never changed in place, only replaced as a whole: that is how EF sees that there is something to save.
public sealed record RoadSegmentDynamicAttributes
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    public IReadOnlyList<RoadSegmentMorphologyAttribute> Morphologies { get; init; } = [];
    public IReadOnlyList<RoadSegmentCategoryAttribute> Categories { get; init; } = [];
    public IReadOnlyList<RoadSegmentAccessRestrictionAttribute> AccessRestrictions { get; init; } = [];
    public IReadOnlyList<RoadSegmentSurfaceAttribute> Surfaces { get; init; } = [];
    public IReadOnlyList<RoadSegmentStreetNameAttribute> StreetNames { get; init; } = [];
    public IReadOnlyList<RoadSegmentMaintainerAttribute> Maintainers { get; init; } = [];
    public IReadOnlyList<RoadSegmentTrafficDirectionAttribute> CarTrafficDirections { get; init; } = [];
    public IReadOnlyList<RoadSegmentTrafficDirectionAttribute> BikeTrafficDirections { get; init; } = [];
    public IReadOnlyList<RoadSegmentTrafficDirectionAttribute> PedestrianTrafficDirections { get; init; } = [];
    public IReadOnlyList<string> EuropeanRoads { get; init; } = [];
    public IReadOnlyList<string> NationalRoads { get; init; } = [];

    public string ToJson() => JsonSerializer.Serialize(this, SerializerOptions);

    public static RoadSegmentDynamicAttributes FromJson(string json) =>
        JsonSerializer.Deserialize<RoadSegmentDynamicAttributes>(json, SerializerOptions)!;
}

// A value that holds for a stretch of the road segment.
public abstract record RoadSegmentDynamicAttribute
{
    public required double FromPosition { get; init; }
    public required double ToPosition { get; init; }
}

public sealed record RoadSegmentMorphologyAttribute : RoadSegmentDynamicAttribute
{
    public required int MorphologyId { get; init; }
    public required string MorphologyLabel { get; init; }
}

public sealed record RoadSegmentCategoryAttribute : RoadSegmentDynamicAttribute
{
    public required string CategoryId { get; init; }
    public required string CategoryLabel { get; init; }
}

public sealed record RoadSegmentAccessRestrictionAttribute : RoadSegmentDynamicAttribute
{
    public required int AccessRestrictionId { get; init; }
    public required string AccessRestrictionLabel { get; init; }
}

public sealed record RoadSegmentSurfaceAttribute : RoadSegmentDynamicAttribute
{
    public required int SurfaceTypeId { get; init; }
    public required string SurfaceTypeLabel { get; init; }
}

// -8 (niet gekend) and -9 (niet van toepassing) are stored as such.
public sealed record RoadSegmentStreetNameAttribute : RoadSegmentDynamicAttribute
{
    public required int SideId { get; init; }
    public required string SideLabel { get; init; }
    public required int StreetNameId { get; init; }
}

public sealed record RoadSegmentMaintainerAttribute : RoadSegmentDynamicAttribute
{
    public required int SideId { get; init; }
    public required string SideLabel { get; init; }
    public required string MaintainerId { get; init; }
}

public sealed record RoadSegmentTrafficDirectionAttribute : RoadSegmentDynamicAttribute
{
    public required int DirectionId { get; init; }
    public required string DirectionLabel { get; init; }
}
