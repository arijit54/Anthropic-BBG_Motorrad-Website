using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BBG.Rides.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RideWaitlist : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "WaitlistCount",
                schema: "rides",
                table: "rides",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "ride_waitlist",
                schema: "rides",
                columns: table => new
                {
                    RegistrationId = table.Column<Guid>(type: "uuid", nullable: false),
                    MemberId = table.Column<Guid>(type: "uuid", nullable: false),
                    JoinedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RideId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ride_waitlist", x => x.RegistrationId);
                    table.ForeignKey(
                        name: "FK_ride_waitlist_rides_RideId",
                        column: x => x.RideId,
                        principalSchema: "rides",
                        principalTable: "rides",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ride_waitlist_RideId_MemberId",
                schema: "rides",
                table: "ride_waitlist",
                columns: new[] { "RideId", "MemberId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ride_waitlist",
                schema: "rides");

            migrationBuilder.DropColumn(
                name: "WaitlistCount",
                schema: "rides",
                table: "rides");
        }
    }
}
