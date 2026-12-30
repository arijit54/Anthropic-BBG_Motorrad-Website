using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BBG.Notifications.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AppReleases : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "app_releases",
                schema: "notifications",
                columns: table => new
                {
                    Build = table.Column<long>(type: "bigint", nullable: false),
                    Version = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    AnnouncedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_app_releases", x => x.Build);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "app_releases",
                schema: "notifications");
        }
    }
}
