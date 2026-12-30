using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BBG.Identity.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CaptainRemoved : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CaptainRemovedAt",
                schema: "identity",
                table: "user_accounts",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CaptainRemovedAt",
                schema: "identity",
                table: "user_accounts");
        }
    }
}
