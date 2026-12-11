using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ExpenseTracker.Migrations
{
    /// <inheritdoc />
    public partial class LinkObligationsToOpeningAccounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "OpeningAccountId",
                table: "TrackedObligations",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_TrackedObligations_OpeningAccountId",
                table: "TrackedObligations",
                column: "OpeningAccountId");

            migrationBuilder.AddForeignKey(
                name: "FK_TrackedObligations_Accounts_OpeningAccountId",
                table: "TrackedObligations",
                column: "OpeningAccountId",
                principalTable: "Accounts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_TrackedObligations_Accounts_OpeningAccountId",
                table: "TrackedObligations");

            migrationBuilder.DropIndex(
                name: "IX_TrackedObligations_OpeningAccountId",
                table: "TrackedObligations");

            migrationBuilder.DropColumn(
                name: "OpeningAccountId",
                table: "TrackedObligations");
        }
    }
}
