namespace RoadRegistry.IntegrationV1.Schema;

using System.Threading;
using System.Threading.Tasks;
using BackOffice;
using Be.Vlaanderen.Basisregisters.ProjectionHandling.Runner;
using Be.Vlaanderen.Basisregisters.ProjectionHandling.Runner.Npgsql;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure;

public class IntegrationV1ContextMigratorFactory : NpgsqlRunnerDbContextMigrationFactory<IntegrationV1Context>, IDbMigratorFactory
{
    public IntegrationV1ContextMigratorFactory()
        : base(WellKnownConnectionNames.IntegrationProjectionsAdmin, new MigrationHistoryConfiguration
        {
            Schema = WellKnownSchemas.IntegrationV1Schema,
            Table = MigrationTables.Integration
        })
    {
    }

    protected override void ConfigureSqlServerOptions(NpgsqlDbContextOptionsBuilder serverOptions)
    {
        serverOptions.UseNetTopologySuite();
        base.ConfigureSqlServerOptions(serverOptions);
    }

    protected override IntegrationV1Context CreateContext(DbContextOptions<IntegrationV1Context> migrationContextOptions)
    {
        return new IntegrationV1Context(migrationContextOptions);
    }

    // The hosts run their migrators through IDbMigratorFactory, the Npgsql one of the library has an interface of its own.
    IDbMigrator IDbMigratorFactory.CreateMigrator(IConfiguration configuration, ILoggerFactory loggerFactory)
    {
        return new Migrator(CreateMigrator(configuration, loggerFactory));
    }

    private sealed class Migrator(IRunnerDbContextMigrator migrator) : IDbMigrator
    {
        public Task MigrateAsync(CancellationToken cancellationToken) => migrator.MigrateAsync(cancellationToken);
    }
}
