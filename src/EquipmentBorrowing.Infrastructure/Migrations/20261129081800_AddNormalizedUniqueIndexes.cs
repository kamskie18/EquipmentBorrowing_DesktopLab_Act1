using EquipmentBorrowing.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EquipmentBorrowing.Infrastructure.Migrations
{
    [DbContext(typeof(EquipmentBorrowingDbContext))]
    [Migration("20261129081800_AddNormalizedUniqueIndexes")]
    public partial class AddNormalizedUniqueIndexes : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """CREATE UNIQUE INDEX IF NOT EXISTS "IX_Students_StudentNumber_Normalized" ON "Students" (LOWER(BTRIM("StudentNumber")));""");

            migrationBuilder.Sql(
                """CREATE UNIQUE INDEX IF NOT EXISTS "IX_Equipment_EquipmentIdentifier_Normalized" ON "Equipment" (LOWER(BTRIM("EquipmentIdentifier")));""");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """DROP INDEX IF EXISTS "IX_Students_StudentNumber_Normalized";""");

            migrationBuilder.Sql(
                """DROP INDEX IF EXISTS "IX_Equipment_EquipmentIdentifier_Normalized";""");
        }
    }
}
