using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Reqviora.SqlServer.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RecordAiJobProviderUsage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CompletionProvider",
                table: "AiJobs",
                type: "nvarchar(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "InputTokens",
                table: "AiJobs",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "OutputTokens",
                table: "AiJobs",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "TotalTokens",
                table: "AiJobs",
                type: "int",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CompletionProvider",
                table: "AiJobs");

            migrationBuilder.DropColumn(
                name: "InputTokens",
                table: "AiJobs");

            migrationBuilder.DropColumn(
                name: "OutputTokens",
                table: "AiJobs");

            migrationBuilder.DropColumn(
                name: "TotalTokens",
                table: "AiJobs");
        }
    }
}
