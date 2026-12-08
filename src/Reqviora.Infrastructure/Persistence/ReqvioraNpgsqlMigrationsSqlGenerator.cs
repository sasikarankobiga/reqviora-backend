using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure.Internal;
using Npgsql.EntityFrameworkCore.PostgreSQL.Migrations;

namespace Reqviora.Infrastructure.Persistence;

#pragma warning disable EF1001 // Required by the public NpgsqlMigrationsSqlGenerator constructor.
/// <summary>
/// Keeps procedural PostgreSQL DDL executable when EF generates an idempotent script.
/// Npgsql places each migration command inside a PL/pgSQL IF block; CREATE FUNCTION
/// and CREATE TRIGGER must therefore be issued through PL/pgSQL EXECUTE.
/// </summary>
public sealed class ReqvioraNpgsqlMigrationsSqlGenerator(
    MigrationsSqlGeneratorDependencies dependencies,
    INpgsqlSingletonOptions npgsqlOptions)
    : NpgsqlMigrationsSqlGenerator(dependencies, npgsqlOptions)
{
    public const string IdempotentDdlAnnotation = "Reqviora:IdempotentPostgreSqlDdl";
    private bool generatingIdempotentScript;

    public override IReadOnlyList<MigrationCommand> Generate(
        IReadOnlyList<MigrationOperation> operations,
        IModel? model = null,
        MigrationsSqlGenerationOptions options = MigrationsSqlGenerationOptions.Default)
    {
        var previous = generatingIdempotentScript;
        generatingIdempotentScript = options.HasFlag(MigrationsSqlGenerationOptions.Idempotent);
        try
        {
            return base.Generate(operations, model, options);
        }
        finally
        {
            generatingIdempotentScript = previous;
        }
    }

    protected override void Generate(
        SqlOperation operation,
        IModel? model,
        MigrationCommandListBuilder builder)
    {
        if (!generatingIdempotentScript ||
            operation[IdempotentDdlAnnotation] is not true)
        {
            base.Generate(operation, model, builder);
            return;
        }

        const string delimiter = "$reqviora_ddl$";
        if (operation.Sql.Contains(delimiter, StringComparison.Ordinal))
            throw new InvalidOperationException($"Annotated migration SQL cannot contain {delimiter}.");

        builder
            .Append("EXECUTE ")
            .Append(delimiter)
            .AppendLine()
            .Append(operation.Sql.Trim().TrimEnd(';'))
            .AppendLine()
            .Append(delimiter)
            .AppendLine(";")
            .EndCommand(operation.SuppressTransaction);
    }
}
#pragma warning restore EF1001
