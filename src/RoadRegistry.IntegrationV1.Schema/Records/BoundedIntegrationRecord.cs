namespace RoadRegistry.IntegrationV1.Schema.Records;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using NetTopologySuite.Geometries;

// A record with a geometry of its own, and the bounding box of it in columns.
public abstract class BoundedIntegrationRecord : IntegrationRecord
{
    public Geometry Geometry { get; private set; } = null!;
    public double BoundingBoxMaximumX { get; private set; }
    public double BoundingBoxMaximumY { get; private set; }
    public double BoundingBoxMinimumX { get; private set; }
    public double BoundingBoxMinimumY { get; private set; }

    public void SetGeometry(Geometry geometry)
    {
        var envelope = geometry.EnvelopeInternal;

        Geometry = geometry;
        BoundingBoxMaximumX = envelope.MaxX;
        BoundingBoxMaximumY = envelope.MaxY;
        BoundingBoxMinimumX = envelope.MinX;
        BoundingBoxMinimumY = envelope.MinY;
    }

    protected override void CopyTo(IntegrationRecord target)
    {
        base.CopyTo(target);

        // The geometry is shared, not copied: a change replaces it, it is never changed in place.
        var bounded = (BoundedIntegrationRecord)target;
        bounded.Geometry = Geometry;
        bounded.BoundingBoxMaximumX = BoundingBoxMaximumX;
        bounded.BoundingBoxMaximumY = BoundingBoxMaximumY;
        bounded.BoundingBoxMinimumX = BoundingBoxMinimumX;
        bounded.BoundingBoxMinimumY = BoundingBoxMinimumY;
    }
}

public static class BoundedIntegrationRecordConfiguration
{
    public static void ConfigureGeometry<T>(this EntityTypeBuilder<T> b)
        where T : BoundedIntegrationRecord
    {
        b.Property(x => x.Geometry).HasColumnName("geometry").HasColumnType(IntegrationRecordConfiguration.GeometryColumnType);
        b.Property(x => x.BoundingBoxMaximumX).HasColumnName("bounding_box_maximum_x");
        b.Property(x => x.BoundingBoxMaximumY).HasColumnName("bounding_box_maximum_y");
        b.Property(x => x.BoundingBoxMinimumX).HasColumnName("bounding_box_minimum_x");
        b.Property(x => x.BoundingBoxMinimumY).HasColumnName("bounding_box_minimum_y");

        b.HasIndex(x => x.Geometry).HasMethod("GIST");
    }
}
