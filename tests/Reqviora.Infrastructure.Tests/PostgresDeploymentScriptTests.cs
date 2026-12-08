using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Reqviora.Infrastructure.Persistence;
using System.Runtime.CompilerServices;
using Xunit;

namespace Reqviora.Infrastructure.Tests;

public sealed class PostgresDeploymentScriptTests
{
    [Fact]
    public void Business_reference_ddl_is_valid_inside_idempotent_migration_guards()
    {
        var options = new DbContextOptionsBuilder<ReqvioraDbContext>()
            .UseNpgsql("Host=127.0.0.1;Database=script_only;Username=script_only;Password=not-used")
            .ReplaceService<IMigrationsSqlGenerator, ReqvioraNpgsqlMigrationsSqlGenerator>()
            .Options;
        using var db = new ReqvioraDbContext(options);

        var script = db.GetService<IMigrator>().GenerateScript(
            "20261126122434_AddPaymentRefundRequests",
            "20261208160000_HardenBusinessReferenceFunctionSearchPath",
            MigrationsSqlGenerationOptions.Idempotent);
        var normalized = script.Replace("\r\n", "\n", StringComparison.Ordinal);

        Assert.Contains("EXECUTE $reqviora_ddl$", normalized, StringComparison.Ordinal);
        Assert.Contains("CREATE FUNCTION public.reqviora_preserve_business_reference()", normalized,
            StringComparison.Ordinal);
        Assert.Contains("CREATE TRIGGER \"TR_BusinessReferenceImmutable\"", normalized,
            StringComparison.Ordinal);
        Assert.Contains("SET search_path = pg_catalog", normalized, StringComparison.Ordinal);
        Assert.Contains(
            "ALTER FUNCTION public.reqviora_preserve_business_reference() SET search_path = pg_catalog",
            normalized,
            StringComparison.Ordinal);
        Assert.DoesNotContain("THEN\n    CREATE FUNCTION", normalized, StringComparison.Ordinal);
        Assert.DoesNotContain("THEN\n    CREATE TRIGGER", normalized, StringComparison.Ordinal);
    }

    [Fact]
    public void Review_deployment_scripts_preserve_private_schema_hardening()
    {
        var root = FindRepositoryRoot();
        var scripts = new[]
        {
            "001_create_review_store.sql",
            "002_create_clarifications.sql",
            "003_harden_private_schema.sql"
        }.Select(name => File.ReadAllText(Path.Combine(root, "database", "reqviora_review", name)))
         .ToArray();

        Assert.All(scripts, sql =>
        {
            Assert.Contains("service_role", sql, StringComparison.Ordinal);
            Assert.Contains("REVOKE ALL", sql, StringComparison.Ordinal);
        });
        Assert.Contains("ALTER DEFAULT PRIVILEGES", scripts[0], StringComparison.Ordinal);
        Assert.Contains("ALL ROUTINES IN SCHEMA reqviora_review", scripts[2], StringComparison.Ordinal);
        Assert.Contains("ALL SEQUENCES IN SCHEMA reqviora_review", scripts[2], StringComparison.Ordinal);
    }

    private static string FindRepositoryRoot([CallerFilePath] string sourceFile = "")
    {
        for (var directory = new FileInfo(sourceFile).Directory;
             directory is not null;
             directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Reqviora.sln")))
                return directory.FullName;
        }

        throw new DirectoryNotFoundException("Could not locate the repository root.");
    }
}
