using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BBG.Rides.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RidePosters : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "PosterHeight",
                schema: "rides",
                table: "rides",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<Guid>(
                name: "PosterId",
                schema: "rides",
                table: "rides",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PosterWidth",
                schema: "rides",
                table: "rides",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "ride_posters",
                schema: "rides",
                columns: table => new
                {
                    PosterId = table.Column<Guid>(type: "uuid", nullable: false),
                    Variant = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    RideId = table.Column<Guid>(type: "uuid", nullable: false),
                    ContentType = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Data = table.Column<byte[]>(type: "bytea", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ride_posters", x => new { x.PosterId, x.Variant });
                });

            migrationBuilder.CreateIndex(
                name: "IX_ride_posters_RideId",
                schema: "rides",
                table: "ride_posters",
                column: "RideId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ride_posters",
                schema: "rides");

            migrationBuilder.DropColumn(
                name: "PosterHeight",
                schema: "rides",
                table: "rides");

            migrationBuilder.DropColumn(
                name: "PosterId",
                schema: "rides",
                table: "rides");

            migrationBuilder.DropColumn(
                name: "PosterWidth",
                schema: "rides",
                table: "rides");
        }
    }
}
