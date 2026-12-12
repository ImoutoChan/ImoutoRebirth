using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ImoutoRebirth.Lilin.DataAccess.Migrations;

public partial class _20261212173925_AddFileAlternatives : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "FileAlternatives",
            columns: table => new
            {
                AlternativeFileId = table.Column<Guid>(type: "uuid", nullable: false),
                FileId = table.Column<Guid>(type: "uuid", nullable: false),
                Md5 = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                Position = table.Column<int>(type: "integer", nullable: true),
                SearchPending = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_FileAlternatives", x => x.AlternativeFileId);
            });

        migrationBuilder.CreateTable(
            name: "AlternativeFileMetadata",
            columns: table => new
            {
                AlternativeFileId = table.Column<Guid>(type: "uuid", nullable: false),
                Source = table.Column<int>(type: "integer", nullable: false),
                Metadata = table.Column<string>(type: "jsonb", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AlternativeFileMetadata", x => new { x.AlternativeFileId, x.Source });
                table.ForeignKey(
                    name: "FK_AlternativeFileMetadata_FileAlternatives_AlternativeFileId",
                    column: x => x.AlternativeFileId,
                    principalTable: "FileAlternatives",
                    principalColumn: "AlternativeFileId",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "AppliedFileAlternatives",
            columns: table => new
            {
                FileId = table.Column<Guid>(type: "uuid", nullable: false),
                Source = table.Column<int>(type: "integer", nullable: false),
                AlternativeFileId = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AppliedFileAlternatives", x => new { x.FileId, x.Source });
                table.ForeignKey(
                    name: "FK_AppliedFileAlternatives_AlternativeFileMetadata_Alternative~",
                    columns: x => new { x.AlternativeFileId, x.Source },
                    principalTable: "AlternativeFileMetadata",
                    principalColumns: new[] { "AlternativeFileId", "Source" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_AppliedFileAlternatives_AlternativeFileId_Source",
            table: "AppliedFileAlternatives",
            columns: new[] { "AlternativeFileId", "Source" });

        migrationBuilder.CreateIndex(
            name: "IX_FileAlternatives_FileId_Position",
            table: "FileAlternatives",
            columns: new[] { "FileId", "Position" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "AppliedFileAlternatives");

        migrationBuilder.DropTable(
            name: "AlternativeFileMetadata");

        migrationBuilder.DropTable(
            name: "FileAlternatives");
    }
}
