using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Reqviora.SqlServer.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAccountDeletionPreparation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AccountDeletionCheckpoints",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PrivacyRequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Step = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    State = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Attempts = table.Column<int>(type: "int", nullable: false),
                    ChangedUnix = table.Column<long>(type: "bigint", nullable: false),
                    FailureCode = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: true),
                    Revision = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AccountDeletionCheckpoints", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AccountDeletionCheckpoints_PrivacyRequests_PrivacyRequestId",
                        column: x => x.PrivacyRequestId,
                        principalTable: "PrivacyRequests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AccountDeletionOwnershipTransfers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PrivacyRequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProjectId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CurrentOwnerId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RecipientId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    State = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    CreatedUnix = table.Column<long>(type: "bigint", nullable: false),
                    ChangedUnix = table.Column<long>(type: "bigint", nullable: false),
                    AcceptedUnix = table.Column<long>(type: "bigint", nullable: true),
                    Revision = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AccountDeletionOwnershipTransfers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AccountDeletionOwnershipTransfers_PrivacyRequests_PrivacyRequestId",
                        column: x => x.PrivacyRequestId,
                        principalTable: "PrivacyRequests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AccountDeletionOwnershipTransfers_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_AccountDeletionOwnershipTransfers_Users_CurrentOwnerId",
                        column: x => x.CurrentOwnerId,
                        principalTable: "Users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_AccountDeletionOwnershipTransfers_Users_RecipientId",
                        column: x => x.RecipientId,
                        principalTable: "Users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_AccountDeletionCheckpoints_PrivacyRequestId_Step",
                table: "AccountDeletionCheckpoints",
                columns: new[] { "PrivacyRequestId", "Step" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AccountDeletionOwnershipTransfers_CurrentOwnerId",
                table: "AccountDeletionOwnershipTransfers",
                column: "CurrentOwnerId");

            migrationBuilder.CreateIndex(
                name: "IX_AccountDeletionOwnershipTransfers_PrivacyRequestId_ProjectId",
                table: "AccountDeletionOwnershipTransfers",
                columns: new[] { "PrivacyRequestId", "ProjectId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AccountDeletionOwnershipTransfers_ProjectId",
                table: "AccountDeletionOwnershipTransfers",
                column: "ProjectId");

            migrationBuilder.CreateIndex(
                name: "IX_AccountDeletionOwnershipTransfers_RecipientId_State",
                table: "AccountDeletionOwnershipTransfers",
                columns: new[] { "RecipientId", "State" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AccountDeletionCheckpoints");

            migrationBuilder.DropTable(
                name: "AccountDeletionOwnershipTransfers");
        }
    }
}
