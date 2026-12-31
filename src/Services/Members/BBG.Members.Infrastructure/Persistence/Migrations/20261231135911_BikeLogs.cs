using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BBG.Members.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class BikeLogs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "bike_logs",
                schema: "members",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    MemberId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReadingKm = table.Column<int>(type: "integer", nullable: true),
                    ReadingOn = table.Column<DateOnly>(type: "date", nullable: true),
                    OdometerKm = table.Column<int>(type: "integer", nullable: true),
                    OdometerOn = table.Column<DateOnly>(type: "date", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bike_logs", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "bike_fills",
                schema: "members",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    On = table.Column<DateOnly>(type: "date", nullable: false),
                    OdometerKm = table.Column<int>(type: "integer", nullable: false),
                    Litres = table.Column<decimal>(type: "numeric(6,2)", precision: 6, scale: 2, nullable: false),
                    Cost = table.Column<decimal>(type: "numeric(9,2)", precision: 9, scale: 2, nullable: true),
                    FullTank = table.Column<bool>(type: "boolean", nullable: false),
                    MissedBefore = table.Column<bool>(type: "boolean", nullable: false),
                    MotorcycleId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bike_fills", x => x.Id);
                    table.ForeignKey(
                        name: "FK_bike_fills_bike_logs_MotorcycleId",
                        column: x => x.MotorcycleId,
                        principalSchema: "members",
                        principalTable: "bike_logs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "bike_reminders",
                schema: "members",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Label = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    EveryKm = table.Column<int>(type: "integer", nullable: true),
                    EveryMonths = table.Column<int>(type: "integer", nullable: true),
                    DoneOn = table.Column<DateOnly>(type: "date", nullable: true),
                    DoneKm = table.Column<int>(type: "integer", nullable: true),
                    ExpiresOn = table.Column<DateOnly>(type: "date", nullable: true),
                    MotorcycleId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_bike_reminders", x => x.Id);
                    table.ForeignKey(
                        name: "FK_bike_reminders_bike_logs_MotorcycleId",
                        column: x => x.MotorcycleId,
                        principalSchema: "members",
                        principalTable: "bike_logs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_bike_fills_MotorcycleId",
                schema: "members",
                table: "bike_fills",
                column: "MotorcycleId");

            migrationBuilder.CreateIndex(
                name: "IX_bike_logs_MemberId",
                schema: "members",
                table: "bike_logs",
                column: "MemberId");

            migrationBuilder.CreateIndex(
                name: "IX_bike_reminders_MotorcycleId",
                schema: "members",
                table: "bike_reminders",
                column: "MotorcycleId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "bike_fills",
                schema: "members");

            migrationBuilder.DropTable(
                name: "bike_reminders",
                schema: "members");

            migrationBuilder.DropTable(
                name: "bike_logs",
                schema: "members");
        }
    }
}
