using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BBG.Members.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RiderShowcase : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Nickname",
                schema: "members",
                table: "motorcycles",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PhotoHeight",
                schema: "members",
                table: "motorcycles",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<Guid>(
                name: "PhotoId",
                schema: "members",
                table: "motorcycles",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PhotoWidth",
                schema: "members",
                table: "motorcycles",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "Story",
                schema: "members",
                table: "motorcycles",
                type: "character varying(400)",
                maxLength: 400,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Bio",
                schema: "members",
                table: "members",
                type: "character varying(600)",
                maxLength: 600,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Handle",
                schema: "members",
                table: "members",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsPublic",
                schema: "members",
                table: "members",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "RidingSince",
                schema: "members",
                table: "members",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "motorcycle_photos",
                schema: "members",
                columns: table => new
                {
                    PhotoId = table.Column<Guid>(type: "uuid", nullable: false),
                    Variant = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    MemberId = table.Column<Guid>(type: "uuid", nullable: false),
                    ContentType = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Data = table.Column<byte[]>(type: "bytea", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_motorcycle_photos", x => new { x.PhotoId, x.Variant });
                });

            migrationBuilder.CreateIndex(
                name: "IX_members_Handle",
                schema: "members",
                table: "members",
                column: "Handle",
                unique: true,
                filter: "\"Handle\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_members_IsPublic",
                schema: "members",
                table: "members",
                column: "IsPublic",
                filter: "\"IsPublic\"");

            migrationBuilder.CreateIndex(
                name: "IX_motorcycle_photos_MemberId",
                schema: "members",
                table: "motorcycle_photos",
                column: "MemberId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "motorcycle_photos",
                schema: "members");

            migrationBuilder.DropIndex(
                name: "IX_members_Handle",
                schema: "members",
                table: "members");

            migrationBuilder.DropIndex(
                name: "IX_members_IsPublic",
                schema: "members",
                table: "members");

            migrationBuilder.DropColumn(
                name: "Nickname",
                schema: "members",
                table: "motorcycles");

            migrationBuilder.DropColumn(
                name: "PhotoHeight",
                schema: "members",
                table: "motorcycles");

            migrationBuilder.DropColumn(
                name: "PhotoId",
                schema: "members",
                table: "motorcycles");

            migrationBuilder.DropColumn(
                name: "PhotoWidth",
                schema: "members",
                table: "motorcycles");

            migrationBuilder.DropColumn(
                name: "Story",
                schema: "members",
                table: "motorcycles");

            migrationBuilder.DropColumn(
                name: "Bio",
                schema: "members",
                table: "members");

            migrationBuilder.DropColumn(
                name: "Handle",
                schema: "members",
                table: "members");

            migrationBuilder.DropColumn(
                name: "IsPublic",
                schema: "members",
                table: "members");

            migrationBuilder.DropColumn(
                name: "RidingSince",
                schema: "members",
                table: "members");
        }
    }
}
