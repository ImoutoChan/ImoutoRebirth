using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ImoutoRebirth.Meido.DataAccess.Migrations;

public partial class _20261229003500_IndexParsingErrorsBySource : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_ParsingStatuses_Source",
            table: "ParsingStatuses");

        migrationBuilder.CreateIndex(
            name: "IX_ParsingStatuses_Source_Status",
            table: "ParsingStatuses",
            columns: ["Source", "Status"],
            filter: "\"Status\" IN (0, 3, 6)");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_ParsingStatuses_Source_Status",
            table: "ParsingStatuses");

        migrationBuilder.CreateIndex(
            name: "IX_ParsingStatuses_Source",
            table: "ParsingStatuses",
            column: "Source",
            filter: "\"Status\" IN (0, 6)");
    }
}
