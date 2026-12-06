using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BBG.Registrations.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RegistrationWaitlist : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ride_registrations_RideId_MemberId",
                schema: "registrations",
                table: "ride_registrations");

            migrationBuilder.AddColumn<int>(
                name: "WaitlistPosition",
                schema: "registrations",
                table: "ride_registrations",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateIndex(
                name: "IX_ride_registrations_RideId_MemberId",
                schema: "registrations",
                table: "ride_registrations",
                columns: new[] { "RideId", "MemberId" },
                unique: true,
                filter: "\"Status\" IN ('Pending', 'Waitlisted', 'Confirmed')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ride_registrations_RideId_MemberId",
                schema: "registrations",
                table: "ride_registrations");

            migrationBuilder.DropColumn(
                name: "WaitlistPosition",
                schema: "registrations",
                table: "ride_registrations");

            migrationBuilder.CreateIndex(
                name: "IX_ride_registrations_RideId_MemberId",
                schema: "registrations",
                table: "ride_registrations",
                columns: new[] { "RideId", "MemberId" },
                unique: true,
                filter: "\"Status\" IN ('Pending', 'Confirmed')");
        }
    }
}
