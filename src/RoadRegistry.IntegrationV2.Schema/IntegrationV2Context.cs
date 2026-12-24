namespace RoadRegistry.IntegrationV2.Schema;

using System;
using BackOffice;
using Be.Vlaanderen.Basisregisters.ProjectionHandling.Runner;
using Microsoft.EntityFrameworkCore;
using Records;

// The integration database (PostgreSQL) read model, filled from Marten by RoadNetworkChangesIntegrationV2Projection.
//
// Holds what is ingewonnen, in the V2 structure; what is not is in the IntegrationV1Context, in the V1 structure. Each has
// a schema, a context and a project of its own: a rebuild truncates every table its context maps, RunnerDbContext applies
// every entity configuration in its context's assembly, and V1 can be removed as a whole once everything is ingewonnen.
public class IntegrationV2Context : RunnerDbContext<IntegrationV2Context>, ISchemaScopedDbContext
{
    public IntegrationV2Context()
    {
    }

    // This needs to be DbContextOptions<T> for Autofac!
    public IntegrationV2Context(DbContextOptions<IntegrationV2Context> options)
        : base(options)
    {
        Schema = options.FindSchema() ?? WellKnownSchemas.IntegrationV2Schema;

        // A batch writes thousands of rows in one SaveChanges, which can run past the thirty second default.
        if (Database.IsRelational())
        {
            Database.SetCommandTimeout(TimeSpan.FromMinutes(10));
        }
    }

    // The schema this context reads and writes: the production one, or the shadow copy a rebuild fills while the live one
    // keeps serving. See PbsContext.
    public string Schema { get; } = WellKnownSchemas.IntegrationV2Schema;

    public override string ProjectionStateSchema => Schema;

    public DbSet<OrganizationRecord> Organizations { get; set; }
    public DbSet<RoadNodeRecord> RoadNodes { get; set; }
    public DbSet<RoadSegmentRecord> RoadSegments { get; set; }
    public DbSet<GradeJunctionRecord> GradeJunctions { get; set; }
    public DbSet<GradeSeparatedJunctionRecord> GradeSeparatedJunctions { get; set; }
    public DbSet<V1CreatedOnRecord> V1CreatedOn { get; set; }

    // One row per event of an object.
    public DbSet<OrganizationVersionRecord> OrganizationVersions { get; set; }
    public DbSet<RoadNodeVersionRecord> RoadNodeVersions { get; set; }
    public DbSet<RoadSegmentVersionRecord> RoadSegmentVersions { get; set; }
    public DbSet<GradeJunctionVersionRecord> GradeJunctionVersions { get; set; }
    public DbSet<GradeSeparatedJunctionVersionRecord> GradeSeparatedJunctionVersions { get; set; }

    // Derived from the tables above, at the end of every batch.
    public DbSet<UnjustifiedValidationRoadNodeRecord> UnjustifiedValidationRoadNodes { get; set; }
    public DbSet<UnjustifiedGradeJunctionRecord> UnjustifiedGradeJunctions { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        if (Schema != WellKnownSchemas.IntegrationV2Schema)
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
