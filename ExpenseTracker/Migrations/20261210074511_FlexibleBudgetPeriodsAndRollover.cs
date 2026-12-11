using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ExpenseTracker.Migrations
{
    /// <inheritdoc />
    public partial class FlexibleBudgetPeriodsAndRollover : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Budgets_UserId_CategoryId_Month_Year",
                table: "Budgets");

            migrationBuilder.AddColumn<int>(
                name: "AlertThresholdPercent",
                table: "Budgets",
                type: "int",
                nullable: false,
                defaultValue: 80);

            migrationBuilder.AddColumn<DateTime>(
                name: "PeriodEnd",
                table: "Budgets",
                type: "date",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.AddColumn<DateTime>(
                name: "PeriodStart",
                table: "Budgets",
                type: "date",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.AddColumn<int>(
                name: "PeriodType",
                table: "Budgets",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "RolloverEnabled",
                table: "Budgets",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.Sql(@"
                EXEC(N'
                    UPDATE [Budgets]
                    SET [PeriodStart] = DATEFROMPARTS([Year], [Month], 1),
                        [PeriodEnd] = EOMONTH(
                            DATEFROMPARTS([Year], [Month], 1)
                        );
                ');
            ");

            migrationBuilder.CreateIndex(
                name: "IX_Budgets_UserId_CategoryId_PeriodStart_PeriodEnd",
                table: "Budgets",
                columns: new[] { "UserId", "CategoryId", "PeriodStart", "PeriodEnd" },
                unique: true,
                filter: "[UserId] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Budgets_UserId_CategoryId_PeriodStart_PeriodEnd",
                table: "Budgets");

            migrationBuilder.DropColumn(
                name: "AlertThresholdPercent",
                table: "Budgets");

            migrationBuilder.DropColumn(
                name: "PeriodEnd",
                table: "Budgets");

            migrationBuilder.DropColumn(
                name: "PeriodStart",
                table: "Budgets");

            migrationBuilder.DropColumn(
                name: "PeriodType",
                table: "Budgets");

            migrationBuilder.DropColumn(
                name: "RolloverEnabled",
                table: "Budgets");

            migrationBuilder.CreateIndex(
                name: "IX_Budgets_UserId_CategoryId_Month_Year",
                table: "Budgets",
                columns: new[] { "UserId", "CategoryId", "Month", "Year" },
                unique: true,
                filter: "[UserId] IS NOT NULL");
        }
    }
}
