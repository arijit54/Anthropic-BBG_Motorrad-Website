using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BBG.Members.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class EveryRiderListed : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_members_Handle",
                schema: "members",
                table: "members");

            migrationBuilder.DropIndex(
                name: "IX_members_IsPublic",
                schema: "members",
                table: "members");

            // Every rider is now listed, so riders who never chose a handle get one from their name:
            // "asha-rao"; a second "asha-rao", a reserved or too-short name gets a piece of the rider's id after it.
            migrationBuilder.Sql("""
                WITH named AS (
                    SELECT "Id", "JoinedAt",
                           trim(both '-' from left(trim(both '-' from regexp_replace(translate(lower("FullName"), 'áàâäãåāéèêëēíìîïīóòôöõøōúùûüūñçýÿ', 'aaaaaaaeeeeeiiiiiooooooouuuuuncyy'), '[^a-z0-9]+', '-', 'g')), 23)) AS stem
                    FROM members.members WHERE "Handle" IS NULL
                ), usable AS (
                    SELECT "Id", "JoinedAt",
                           CASE WHEN length(stem) >= 3 AND stem NOT IN ('me','admin','admins','captain','captains','bbg','bbgmotorrad','bbg-motorrad',
                                                                        'club','official','support','help','new','edit','riders')
                                THEN stem ELSE 'rider' END AS stem
                    FROM named
                ), numbered AS (
                    SELECT "Id", stem, row_number() OVER (PARTITION BY stem ORDER BY "JoinedAt", "Id") AS n FROM usable
                )
                UPDATE members.members m
                SET "Handle" = CASE WHEN numbered.n = 1 AND NOT EXISTS (SELECT 1 FROM members.members o WHERE o."Handle" = numbered.stem)
                                    THEN numbered.stem
                                    ELSE numbered.stem || '-' || left(replace(m."Id"::text, '-', ''), 6) END
                FROM numbered
                WHERE m."Id" = numbered."Id";
                """);

            migrationBuilder.DropColumn(
                name: "IsPublic",
                schema: "members",
                table: "members");

            migrationBuilder.AlterColumn<string>(
                name: "Handle",
                schema: "members",
                table: "members",
                type: "character varying(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "character varying(30)",
                oldMaxLength: 30,
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_members_Handle",
                schema: "members",
                table: "members",
                column: "Handle",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_members_Handle",
                schema: "members",
                table: "members");

            migrationBuilder.AlterColumn<string>(
                name: "Handle",
                schema: "members",
                table: "members",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(30)",
                oldMaxLength: 30);

            migrationBuilder.AddColumn<bool>(
                name: "IsPublic",
                schema: "members",
                table: "members",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.CreateIndex(
                name: "IX_members_Handle",
                schema: "members",
                table: "members",
                column: "Handle",
                unique: true,
                filter: "\"Handle\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_members_IsPublic",
                schema: "members",
                table: "members",
                column: "IsPublic",
                filter: "\"IsPublic\"");
        }
    }
}
