using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BBG.Rides.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class StopKinds : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Stops saved before stop kinds existed become plain waypoints.
            migrationBuilder.Sql("""
                UPDATE rides.rides
                SET stops = (SELECT jsonb_agg(CASE WHEN e ? 'Kind' THEN e ELSE e || '{"Kind":"Waypoint"}'::jsonb END)
                             FROM jsonb_array_elements(stops) AS e)
                WHERE jsonb_array_length(stops) > 0;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                UPDATE rides.rides
                SET stops = (SELECT jsonb_agg(e - 'Kind') FROM jsonb_array_elements(stops) AS e)
                WHERE jsonb_array_length(stops) > 0;
                """);
        }
    }
}
