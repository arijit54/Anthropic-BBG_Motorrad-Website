using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BBG.Rides.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RouteStops : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "DurationMinutes",
                schema: "rides",
                table: "rides",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RouteGeometry",
                schema: "rides",
                table: "rides",
                type: "character varying(200000)",
                maxLength: 200000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RouteSource",
                schema: "rides",
                table: "rides",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                // Rides planned before routes existed had their distance typed in.
                defaultValue: "Manual");

            migrationBuilder.AddColumn<string>(
                name: "stops",
                schema: "rides",
                table: "rides",
                type: "jsonb",
                nullable: true,
                defaultValueSql: "'[]'::jsonb");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DurationMinutes",
                schema: "rides",
                table: "rides");

            migrationBuilder.DropColumn(
                name: "RouteGeometry",
                schema: "rides",
                table: "rides");

            migrationBuilder.DropColumn(
                name: "RouteSource",
                schema: "rides",
                table: "rides");

            migrationBuilder.DropColumn(
                name: "stops",
                schema: "rides",
                table: "rides");
        }
    }
}
