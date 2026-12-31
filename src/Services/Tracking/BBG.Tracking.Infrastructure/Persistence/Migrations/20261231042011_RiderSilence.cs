using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BBG.Tracking.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RiderSilence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "OverdueSince",
                schema: "tracking",
                table: "rider_positions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "SharingStoppedAt",
                schema: "tracking",
                table: "rider_positions",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "OverdueSince",
                schema: "tracking",
                table: "rider_positions");

            migrationBuilder.DropColumn(
                name: "SharingStoppedAt",
                schema: "tracking",
                table: "rider_positions");
        }
    }
}
