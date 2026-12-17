namespace RoadRegistry.IntegrationV2.Schema.Records;

using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

// The RoadSegmentAttributes of the domain, stored as one json document on the row of the road segment. What a query has
// to filter on can get a computed column with an index of its own.
//
// Never changed in place, only replaced as a whole: that is how EF sees that there is something to save.
public sealed record RoadSegmentAttributesRecord
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public RoadSegmentAttributeCode? GeometryDrawMethod { get; init; }
    public IReadOnlyList<RoadSegmentAttributeValue<int>> AccessRestriction { get; init; } = [];
    public IReadOnlyList<RoadSegmentAttributeValue<string>> Category { get; init; } = [];
    public IReadOnlyList<RoadSegmentAttributeValue<int>> Morphology { get; init; } = [];
    // -8 (niet gekend) and -9 (niet van toepassing) are stored as such.
    public IReadOnlyList<RoadSegmentAttributeValue<int>> StreetNameId { get; init; } = [];
    public IReadOnlyList<RoadSegmentAttributeValue<string>> MaintenanceAuthorityId { get; init; } = [];
    public IReadOnlyList<RoadSegmentAttributeValue<int>> SurfaceType { get; init; } = [];
    public IReadOnlyList<RoadSegmentAttributeValue<int>> CarTrafficDirection { get; init; } = [];
    public IReadOnlyList<RoadSegmentAttributeValue<int>> BikeTrafficDirection { get; init; } = [];
    public IReadOnlyList<RoadSegmentAttributeValue<int>> PedestrianTrafficDirection { get; init; } = [];
    public IReadOnlyList<string> EuropeanRoadNumbers { get; init; } = [];
    public IReadOnlyList<string> NationalRoadNumbers { get; init; } = [];

    public string ToJson() => JsonSerializer.Serialize(this, SerializerOptions);

    public static RoadSegmentAttributesRecord FromJson(string json) =>
        JsonSerializer.Deserialize<RoadSegmentAttributesRecord>(json, SerializerOptions)!;
}

public sealed record RoadSegmentAttributeCode(int Value, string Label);

// A value that holds for a stretch of the road segment. Only a street name and a maintenance authority have a side, and
// they are the ones without a label.
public sealed record RoadSegmentAttributeValue<T>
{
    public required double FromPosition { get; init; }
    public required double ToPosition { get; init; }
    public int? SideId { get; init; }
    public string? SideLabel { get; init; }
    public required T Value { get; init; }
    public string? Label { get; init; }
}
