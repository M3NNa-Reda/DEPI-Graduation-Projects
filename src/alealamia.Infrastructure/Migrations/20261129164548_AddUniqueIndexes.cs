using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace alealamia.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddUniqueIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_FreelancerLedgerEntries_TaskId",
                table: "FreelancerLedgerEntries");

            migrationBuilder.CreateIndex(
                name: "IX_Tracks_Name",
                table: "Tracks",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Skills_Name",
                table: "Skills",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FreelancerLedgerEntries_TaskId_EntryType",
                table: "FreelancerLedgerEntries",
                columns: new[] { "TaskId", "EntryType" },
                unique: true,
                filter: "[TaskId] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Tracks_Name",
                table: "Tracks");

            migrationBuilder.DropIndex(
                name: "IX_Skills_Name",
                table: "Skills");

            migrationBuilder.DropIndex(
                name: "IX_FreelancerLedgerEntries_TaskId_EntryType",
                table: "FreelancerLedgerEntries");

            migrationBuilder.CreateIndex(
                name: "IX_FreelancerLedgerEntries_TaskId",
                table: "FreelancerLedgerEntries",
                column: "TaskId");
        }
    }
}
