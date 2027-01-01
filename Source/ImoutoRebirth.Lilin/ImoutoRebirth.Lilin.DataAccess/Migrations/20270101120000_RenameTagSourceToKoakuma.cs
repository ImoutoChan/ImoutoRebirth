using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ImoutoRebirth.Lilin.DataAccess.Migrations;

public partial class _20270101120000_RenameTagSourceToKoakuma : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            UPDATE "TagSources"
            SET "Name" = 'Koakuma'
            WHERE "Id" = 7 AND "Name" = 'Schale'
              AND NOT EXISTS (SELECT 1 FROM "TagSources" AS other WHERE other."Id" <> 7 AND other."Name" = 'Koakuma');
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            UPDATE "TagSources"
            SET "Name" = 'Schale'
            WHERE "Id" = 7 AND "Name" = 'Koakuma'
              AND NOT EXISTS (SELECT 1 FROM "TagSources" AS other WHERE other."Id" <> 7 AND other."Name" = 'Schale');
            """);
    }
}
