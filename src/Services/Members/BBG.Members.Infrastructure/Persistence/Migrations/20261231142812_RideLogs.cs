using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BBG.Members.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RideLogs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "OnLeaderboard",
                schema: "members",
                table: "members",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "ride_logs",
                schema: "members",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    MemberId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    StartedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    EndedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RodeOn = table.Column<DateOnly>(type: "date", nullable: false),
                    Km = table.Column<decimal>(type: "numeric(6,1)", precision: 6, scale: 1, nullable: false),
                    MovingMinutes = table.Column<int>(type: "integer", nullable: false),
                    Stops = table.Column<int>(type: "integer", nullable: false),
                    ClimbMetres = table.Column<int>(type: "integer", nullable: false),
                    HighestMetres = table.Column<int>(type: "integer", nullable: true),
                    NewPlaces = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ride_logs", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ride_logs_MemberId_StartedAt",
                schema: "members",
                table: "ride_logs",
                columns: new[] { "MemberId", "StartedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ride_logs_RodeOn",
                schema: "members",
                table: "ride_logs",
                column: "RodeOn");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ride_logs",
                schema: "members");

            migrationBuilder.DropColumn(
                name: "OnLeaderboard",
                schema: "members",
                table: "members");
        }
    }
}
