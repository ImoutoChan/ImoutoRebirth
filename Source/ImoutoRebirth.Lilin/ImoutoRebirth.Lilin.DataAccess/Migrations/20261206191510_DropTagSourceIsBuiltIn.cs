using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ImoutoRebirth.Lilin.DataAccess.Migrations;

public partial class _20261206191510_DropTagSourceIsBuiltIn : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "IsBuiltIn",
            table: "TagSources");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "IsBuiltIn",
            table: "TagSources",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.Sql(
            """
            UPDATE "TagSources"
            SET "IsBuiltIn" = TRUE
            WHERE "Id" IN (0, 1, 2, 3, 4, 5, 6, 7, 8);

            ALTER TABLE "TagSources" ALTER COLUMN "IsBuiltIn" DROP DEFAULT;
            """);
    }
}
