namespace RoadRegistry.IntegrationV2.Schema;

using System.Threading;
using System.Threading.Tasks;
using BackOffice;
using Be.Vlaanderen.Basisregisters.ProjectionHandling.Runner;
using Be.Vlaanderen.Basisregisters.ProjectionHandling.Runner.Npgsql;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure;

public class IntegrationV2ContextMigratorFactory : NpgsqlRunnerDbContextMigrationFactory<IntegrationV2Context>, IDbMigratorFactory
{
    public IntegrationV2ContextMigratorFactory()
        : base(WellKnownConnectionNames.IntegrationProjectionsAdmin, new MigrationHistoryConfiguration
        {
            Schema = WellKnownSchemas.IntegrationSchema,
            Table = MigrationTables.IntegrationV2
        })
    {
    }

    protected override void ConfigureSqlServerOptions(NpgsqlDbContextOptionsBuilder serverOptions)
    {
        serverOptions.UseNetTopologySuite();
        base.ConfigureSqlServerOptions(serverOptions);
    }

    protected override IntegrationV2Context CreateContext(DbContextOptions<IntegrationV2Context> migrationContextOptions)
    {
        return new IntegrationV2Context(migrationContextOptions);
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
