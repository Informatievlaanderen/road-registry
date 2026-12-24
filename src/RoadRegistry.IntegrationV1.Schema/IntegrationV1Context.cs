namespace RoadRegistry.IntegrationV1.Schema;

using System;
using BackOffice;
using Be.Vlaanderen.Basisregisters.ProjectionHandling.Runner;
using Microsoft.EntityFrameworkCore;
using Records;

// The integration database (PostgreSQL) read model of what is not ingewonnen, filled from Marten by
// RoadNetworkChangesIntegrationV1Projection. It keeps the structure of the tables the Integration.ProjectionHost fills
// from SqlStreamStore. An object that is ingewonnen leaves it, and lives on in the IntegrationV2Context; only its versions
// stay.
public class IntegrationV1Context : RunnerDbContext<IntegrationV1Context>, ISchemaScopedDbContext
{
    public IntegrationV1Context()
    {
    }

    // This needs to be DbContextOptions<T> for Autofac!
    public IntegrationV1Context(DbContextOptions<IntegrationV1Context> options)
        : base(options)
    {
        Schema = options.FindSchema() ?? WellKnownSchemas.IntegrationV1Schema;

        // A batch writes thousands of rows in one SaveChanges, which can run past the thirty second default.
        if (Database.IsRelational())
        {
            Database.SetCommandTimeout(TimeSpan.FromMinutes(10));
        }
    }

    // The schema this context reads and writes: the production one, or the shadow copy a rebuild fills while the live one
    // keeps serving. See PbsContext.
    public string Schema { get; } = WellKnownSchemas.IntegrationV1Schema;

    public override string ProjectionStateSchema => Schema;

    public DbSet<RoadNodeRecord> RoadNodes { get; set; }
    public DbSet<RoadSegmentRecord> RoadSegments { get; set; }
    public DbSet<GradeSeparatedJunctionRecord> GradeSeparatedJunctions { get; set; }
    public DbSet<MigratedObjectRecord> MigratedObjects { get; set; }

    // One row per event of an object. Unlike the tables of the current state, these keep what is ingewonnen.
    public DbSet<RoadNodeVersionRecord> RoadNodeVersions { get; set; }
    public DbSet<RoadSegmentVersionRecord> RoadSegmentVersions { get; set; }
    public DbSet<GradeSeparatedJunctionVersionRecord> GradeSeparatedJunctionVersions { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        if (Schema != WellKnownSchemas.IntegrationV1Schema)
        {
            modelBuilder.MapToSchema(Schema);
        }
    }

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        base.OnConfiguring(optionsBuilder);

        // Here rather than where the options are built, so no instance can be handed a model that was cached for
        // another schema.
        optionsBuilder.UseSchemaAwareModelCache();
    }
}
