using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BBG.Rides.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RideCategories : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Category",
                schema: "rides",
                table: "rides",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "DayRide");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "EndsAt",
                schema: "rides",
                table: "rides",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsFeatured",
                schema: "rides",
                table: "rides",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Category",
                schema: "rides",
                table: "rides");

            migrationBuilder.DropColumn(
                name: "EndsAt",
                schema: "rides",
                table: "rides");

            migrationBuilder.DropColumn(
                name: "IsFeatured",
                schema: "rides",
                table: "rides");
        }
    }
}
