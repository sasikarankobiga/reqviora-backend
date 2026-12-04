using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Reqviora.SqlServer.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPrivacyUsageAndRateWindows : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AiUsageAttempts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProjectId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    JobId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Operation = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    Provider = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    StartedUnix = table.Column<long>(type: "bigint", nullable: false),
                    FinishedUnix = table.Column<long>(type: "bigint", nullable: true),
                    Outcome = table.Column<string>(type: "nvarchar(24)", maxLength: 24, nullable: false),
                    HttpStatus = table.Column<int>(type: "int", nullable: true),
                    InputTokens = table.Column<int>(type: "int", nullable: true),
                    OutputTokens = table.Column<int>(type: "int", nullable: true),
                    TotalTokens = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AiUsageAttempts", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PrivacyRequests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    State = table.Column<int>(type: "int", nullable: false),
                    Slot = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreatedUnix = table.Column<long>(type: "bigint", nullable: false),
                    ChangedUnix = table.Column<long>(type: "bigint", nullable: false),
                    ExpiresUnix = table.Column<long>(type: "bigint", nullable: true),
                    ApprovedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Revision = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Package = table.Column<byte[]>(type: "varbinary(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PrivacyRequests", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PrivacyRequests_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RateLimitBuckets",
                columns: table => new
                {
                    Bucket = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Window = table.Column<long>(type: "bigint", nullable: false),
                    Count = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RateLimitBuckets", x => new { x.Bucket, x.Window });
                });

            migrationBuilder.CreateIndex(
                name: "IX_AiUsageAttempts_ProjectId_StartedUnix",
                table: "AiUsageAttempts",
                columns: new[] { "ProjectId", "StartedUnix" });

            migrationBuilder.CreateIndex(
                name: "IX_AiUsageAttempts_RequestId",
                table: "AiUsageAttempts",
                column: "RequestId");

            migrationBuilder.CreateIndex(
                name: "IX_AiUsageAttempts_StartedUnix",
                table: "AiUsageAttempts",
                column: "StartedUnix");

            migrationBuilder.CreateIndex(
                name: "IX_PrivacyRequests_State_ExpiresUnix",
                table: "PrivacyRequests",
                columns: new[] { "State", "ExpiresUnix" });

            migrationBuilder.CreateIndex(
                name: "IX_PrivacyRequests_UserId_Kind_Slot",
                table: "PrivacyRequests",
                columns: new[] { "UserId", "Kind", "Slot" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RateLimitBuckets_Window",
                table: "RateLimitBuckets",
                column: "Window");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AiUsageAttempts");

            migrationBuilder.DropTable(
                name: "PrivacyRequests");

            migrationBuilder.DropTable(
                name: "RateLimitBuckets");
        }
    }
}
