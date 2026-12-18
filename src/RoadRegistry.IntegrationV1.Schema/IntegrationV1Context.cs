namespace RoadRegistry.IntegrationV1.Schema;

using System;
using BackOffice;
using Be.Vlaanderen.Basisregisters.ProjectionHandling.Runner;
using Microsoft.EntityFrameworkCore;
using Records;

// The integration database (PostgreSQL) read model of what is not ingewonnen, filled from Marten by
// RoadNetworkChangesIntegrationV1Projection. It keeps the structure of the tables the Integration.ProjectionHost fills
// from SqlStreamStore. An object that is ingewonnen leaves it, and lives on in the IntegrationV2Context.
public class IntegrationV1Context : RunnerDbContext<IntegrationV1Context>
{
    public IntegrationV1Context()
    {
    }

    // This needs to be DbContextOptions<T> for Autofac!
    public IntegrationV1Context(DbContextOptions<IntegrationV1Context> options)
        : base(options)
    {
        // A batch writes thousands of rows in one SaveChanges, which can run past the thirty second default.
        if (Database.IsRelational())
        {
            Database.SetCommandTimeout(TimeSpan.FromMinutes(10));
        }
    }

    public override string ProjectionStateSchema => WellKnownSchemas.IntegrationV1Schema;

    public DbSet<RoadNodeRecord> RoadNodes { get; set; }
    public DbSet<RoadSegmentRecord> RoadSegments { get; set; }
    public DbSet<GradeSeparatedJunctionRecord> GradeSeparatedJunctions { get; set; }
    public DbSet<MigratedObjectRecord> MigratedObjects { get; set; }
}
