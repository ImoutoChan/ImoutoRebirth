using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ImoutoRebirth.Lilin.DataAccess.Migrations;

public partial class _20261205205605_AddTagSources : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "TagSources",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false),
                Name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                IsBuiltIn = table.Column<bool>(type: "boolean", nullable: false),
                IsArchived = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TagSources", x => x.Id);
            });

        migrationBuilder.InsertData(
            table: "TagSources",
            columns: ["Id", "Name", "IsBuiltIn", "IsArchived"],
            values: new object[,]
            {
                { 0, "Yandere", true, false },
                { 1, "Danbooru", true, false },
                { 2, "Sankaku", true, false },
                { 3, "Manual", true, false },
                { 4, "Gelbooru", true, false },
                { 5, "Rule34", true, false },
                { 6, "ExHentai", true, false },
                { 7, "Schale", true, false },
                { 8, "Lamia", true, false }
            });

        migrationBuilder.Sql(
            """
            INSERT INTO "TagSources" ("Id", "Name", "IsBuiltIn", "IsArchived")
            SELECT DISTINCT "Source", 'Legacy ' || "Source", false, false
            FROM "FileTags"
            WHERE "Source" NOT BETWEEN 0 AND 8;
            """);

        migrationBuilder.AddForeignKey(
            name: "FK_FileTags_TagSources_Source",
            table: "FileTags",
            column: "Source",
            principalTable: "TagSources",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_FileTags_TagSources_Source",
            table: "FileTags");

        migrationBuilder.DropTable(
            name: "TagSources");
    }
}
