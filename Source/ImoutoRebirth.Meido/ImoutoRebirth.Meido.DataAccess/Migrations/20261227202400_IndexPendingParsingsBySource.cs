using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ImoutoRebirth.Meido.DataAccess.Migrations;

public partial class _20261227202400_IndexPendingParsingsBySource : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateIndex(
            name: "IX_ParsingStatuses_Source",
            table: "ParsingStatuses",
            column: "Source",
            filter: "\"Status\" IN (0, 6)");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_ParsingStatuses_Source",
            table: "ParsingStatuses");
    }
}
