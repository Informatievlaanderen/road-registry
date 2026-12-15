namespace RoadRegistry.IntegrationV2.Schema;

using System;
using BackOffice;
using Be.Vlaanderen.Basisregisters.ProjectionHandling.Runner;
using Be.Vlaanderen.Basisregisters.ProjectionHandling.Runner.ProjectionStates;
using Microsoft.EntityFrameworkCore;
using Records;

// The integration database (PostgreSQL) read model, filled from Marten by RoadNetworkChangesIntegrationV2Projection.
//
// Its "_v2" tables live next to the ones the Integration.ProjectionHost fills from SqlStreamStore, in the same schema.
// It is a context, and a project, of its own rather than a part of IntegrationContext: a rebuild truncates every table
// its context maps, RunnerDbContext applies every entity configuration in its context's assembly, and the old projects
// can be removed as a whole once nothing reads the old tables anymore.
public class IntegrationV2Context : RunnerDbContext<IntegrationV2Context>
{
    // IntegrationContext owns, and migrates, the table "ProjectionStates" in this schema.
    public const string ProjectionStatesTable = "ProjectionStatesV2";

    public IntegrationV2Context()
    {
    }

    // This needs to be DbContextOptions<T> for Autofac!
    public IntegrationV2Context(DbContextOptions<IntegrationV2Context> options)
        : base(options)
    {
        // A batch writes thousands of rows in one SaveChanges, which can run past the thirty second default.
        if (Database.IsRelational())
        {
            Database.SetCommandTimeout(TimeSpan.FromMinutes(10));
        }
    }

    public override string ProjectionStateSchema => WellKnownSchemas.IntegrationSchema;

    public DbSet<OrganizationRecord> Organizations { get; set; }
    public DbSet<RoadNodeRecord> RoadNodes { get; set; }
    public DbSet<RoadSegmentRecord> RoadSegments { get; set; }
    public DbSet<GradeJunctionRecord> GradeJunctions { get; set; }
    public DbSet<GradeSeparatedJunctionRecord> GradeSeparatedJunctions { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<ProjectionStateItem>().ToTable(ProjectionStatesTable, ProjectionStateSchema);
    }
}
