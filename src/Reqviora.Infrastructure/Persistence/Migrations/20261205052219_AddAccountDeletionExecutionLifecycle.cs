using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Reqviora.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAccountDeletionExecutionLifecycle : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "CompletedUnix",
                table: "PrivacyRequests",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "ExecuteAfterUnix",
                table: "PrivacyRequests",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ExecutionAttempts",
                table: "PrivacyRequests",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "LastFailureCode",
                table: "PrivacyRequests",
                type: "character varying(64)",
                unicode: false,
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "LeaseExpiresUnix",
                table: "PrivacyRequests",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LeaseOwner",
                table: "PrivacyRequests",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_PrivacyRequests_State_ExecuteAfterUnix_LeaseExpiresUnix",
                table: "PrivacyRequests",
                columns: new[] { "State", "ExecuteAfterUnix", "LeaseExpiresUnix" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_PrivacyRequests_State_ExecuteAfterUnix_LeaseExpiresUnix",
                table: "PrivacyRequests");

            migrationBuilder.DropColumn(
                name: "CompletedUnix",
                table: "PrivacyRequests");

            migrationBuilder.DropColumn(
                name: "ExecuteAfterUnix",
                table: "PrivacyRequests");

            migrationBuilder.DropColumn(
                name: "ExecutionAttempts",
                table: "PrivacyRequests");

            migrationBuilder.DropColumn(
                name: "LastFailureCode",
                table: "PrivacyRequests");

            migrationBuilder.DropColumn(
                name: "LeaseExpiresUnix",
                table: "PrivacyRequests");

            migrationBuilder.DropColumn(
                name: "LeaseOwner",
                table: "PrivacyRequests");
        }
    }
}
