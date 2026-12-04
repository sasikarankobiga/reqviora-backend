using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Reqviora.Infrastructure.Persistence.Migrations;

public partial class AddUserProfileImage : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>("ProfileImageMediaType", "Users", type: "character varying(100)", maxLength: 100, nullable: true);
        migrationBuilder.AddColumn<string>("ProfileImageStoragePath", "Users", type: "character varying(1000)", maxLength: 1000, nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn("ProfileImageMediaType", "Users");
        migrationBuilder.DropColumn("ProfileImageStoragePath", "Users");
    }
}
