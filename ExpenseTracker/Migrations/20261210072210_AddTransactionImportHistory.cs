using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ExpenseTracker.Migrations
{
    /// <inheritdoc />
    public partial class AddTransactionImportHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ImportBatchId",
                table: "Incomes",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ImportBatchId",
                table: "Expenses",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "TransactionImportBatches",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Type = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    ImportedCount = table.Column<int>(type: "int", nullable: false),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UndoneOn = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UserId = table.Column<string>(type: "nvarchar(450)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TransactionImportBatches", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Incomes_ImportBatchId",
                table: "Incomes",
                column: "ImportBatchId");

            migrationBuilder.CreateIndex(
                name: "IX_Expenses_ImportBatchId",
                table: "Expenses",
                column: "ImportBatchId");

            migrationBuilder.CreateIndex(
                name: "IX_TransactionImportBatches_UserId_CreatedOn",
                table: "TransactionImportBatches",
                columns: new[] { "UserId", "CreatedOn" });

            migrationBuilder.AddForeignKey(
                name: "FK_Expenses_TransactionImportBatches_ImportBatchId",
                table: "Expenses",
                column: "ImportBatchId",
                principalTable: "TransactionImportBatches",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Incomes_TransactionImportBatches_ImportBatchId",
                table: "Incomes",
                column: "ImportBatchId",
                principalTable: "TransactionImportBatches",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Expenses_TransactionImportBatches_ImportBatchId",
                table: "Expenses");

            migrationBuilder.DropForeignKey(
                name: "FK_Incomes_TransactionImportBatches_ImportBatchId",
                table: "Incomes");

            migrationBuilder.DropTable(
                name: "TransactionImportBatches");

            migrationBuilder.DropIndex(
                name: "IX_Incomes_ImportBatchId",
                table: "Incomes");

            migrationBuilder.DropIndex(
                name: "IX_Expenses_ImportBatchId",
                table: "Expenses");

            migrationBuilder.DropColumn(
                name: "ImportBatchId",
                table: "Incomes");

            migrationBuilder.DropColumn(
                name: "ImportBatchId",
                table: "Expenses");
        }
    }
}
