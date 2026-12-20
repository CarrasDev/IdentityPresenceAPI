using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Data.Migrations
{
    /// <inheritdoc />
    public partial class EnforceVisitConcurrency : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
                IF EXISTS (SELECT 1 FROM dbo.Visits WHERE ExitTime IS NULL GROUP BY PersonId HAVING COUNT(*) > 1)
                    THROW 51000, 'Migration blocked: multiple active visits exist for at least one person. Resolve the duplicates before retrying.', 1;");

            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                table: "Visits",
                type: "rowversion",
                rowVersion: true,
                nullable: false,
                defaultValue: new byte[0]);

            migrationBuilder.CreateIndex(
                name: "IX_Visits_ActivePerson",
                table: "Visits",
                column: "PersonId",
                unique: true,
                filter: "[ExitTime] IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Visits_ActivePerson",
                table: "Visits");

            migrationBuilder.DropColumn(
                name: "RowVersion",
                table: "Visits");
        }
    }
}
