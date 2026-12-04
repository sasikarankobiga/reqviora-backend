using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Reqviora.SqlServer.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddStorageOrphanTransitionHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "StorageOrphanEvents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ObjectId = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    ActorId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OccurredUnix = table.Column<long>(type: "bigint", nullable: false),
                    Version = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    FirstObservedUnix = table.Column<long>(type: "bigint", nullable: false),
                    Protected = table.Column<bool>(type: "bit", nullable: false),
                    PreviousVersion = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: true),
                    PreviousFirstObservedUnix = table.Column<long>(type: "bigint", nullable: true),
                    PreviouslyProtected = table.Column<bool>(type: "bit", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StorageOrphanEvents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StorageOrphanEvents_StorageOrphanObservations_ObjectId",
                        column: x => x.ObjectId,
                        principalTable: "StorageOrphanObservations",
                        principalColumn: "ObjectId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_StorageOrphanEvents_ObjectId_OccurredUnix",
                table: "StorageOrphanEvents",
                columns: new[] { "ObjectId", "OccurredUnix" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "StorageOrphanEvents");
        }
    }
}
