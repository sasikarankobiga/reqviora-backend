using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Reqviora.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ReqvioraDbContext))]
[Migration("20261208160000_HardenBusinessReferenceFunctionSearchPath")]
public sealed class HardenBusinessReferenceFunctionSearchPath : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            "ALTER FUNCTION public.reqviora_preserve_business_reference() SET search_path = pg_catalog")
            .Annotation(ReqvioraNpgsqlMigrationsSqlGenerator.IdempotentDdlAnnotation, true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Intentionally retain the fixed search path on downgrade.
    }
}
