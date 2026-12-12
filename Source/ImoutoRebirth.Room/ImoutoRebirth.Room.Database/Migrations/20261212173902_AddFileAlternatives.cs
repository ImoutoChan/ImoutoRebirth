using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ImoutoRebirth.Room.Database.Migrations;

public partial class _20261212173902_AddFileAlternatives : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "CollectionFileAlternatives",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                CollectionFileId = table.Column<Guid>(type: "uuid", nullable: false),
                Md5 = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                Position = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CollectionFileAlternatives", x => x.Id);
                table.ForeignKey(
                    name: "FK_CollectionFileAlternatives_CollectionFiles_CollectionFileId",
                    column: x => x.CollectionFileId,
                    principalTable: "CollectionFiles",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_CollectionFileAlternatives_CollectionFileId_Md5",
            table: "CollectionFileAlternatives",
            columns: new[] { "CollectionFileId", "Md5" },
            unique: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "CollectionFileAlternatives");
    }
}
