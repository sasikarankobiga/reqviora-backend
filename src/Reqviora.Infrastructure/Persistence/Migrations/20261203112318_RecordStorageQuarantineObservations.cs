using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Reqviora.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RecordStorageQuarantineObservations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "StorageOrphanObservations",
                columns: table => new
                {
                    ObjectId = table.Column<string>(type: "character varying(64)", unicode: false, maxLength: 64, nullable: false),
                    Scope = table.Column<string>(type: "character varying(64)", unicode: false, maxLength: 64, nullable: false),
                    Version = table.Column<string>(type: "character varying(64)", unicode: false, maxLength: 64, nullable: false),
                    DayNumber = table.Column<int>(type: "integer", nullable: false),
                    FirstObservedUnix = table.Column<long>(type: "bigint", nullable: false),
                    Protected = table.Column<bool>(type: "boolean", nullable: false),
                    Revision = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StorageOrphanObservations", x => x.ObjectId);
                });

            migrationBuilder.CreateIndex(
                name: "IX_StorageOrphanObservations_Scope_DayNumber",
                table: "StorageOrphanObservations",
                columns: new[] { "Scope", "DayNumber" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "StorageOrphanObservations");
        }
    }
}
