using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BBG.Tracking.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SosPressedAt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "PressedAt",
                schema: "tracking",
                table: "sos_alerts",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PressedAt",
                schema: "tracking",
                table: "sos_alerts");
        }
    }
}
