using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ImoutoRebirth.Meido.DataAccess.Migrations;

public partial class _20270102041500_RequeueKoakumaParsings : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            UPDATE "ParsingStatuses"
            SET "Status" = 3,
                "ErrorMessage" = NULL,
                "UpdatedAt" = TIMESTAMP WITH TIME ZONE '2000-01-01 00:00:00+00',
                "ModifiedOn" = NOW()
            WHERE "Source" = 7
              AND "Status" NOT IN (0, 6);
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
    }
}
