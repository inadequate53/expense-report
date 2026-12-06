using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ExpenseReport.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Этап 3: строка расхода (Line_*) и поворот документа. Строки уже распознанных документов
    /// заполняются из распознавания: дата, сумма (у возврата — со знаком минус) и продавец.
    /// </summary>
    public partial class AddReview : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "Line_Amount",
                table: "Documents",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "Line_AmountEdited",
                table: "Documents",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "Line_Comment",
                table: "Documents",
                type: "TEXT",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "Line_ConfirmedAt",
                table: "Documents",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "Line_Date",
                table: "Documents",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "Line_DateEdited",
                table: "Documents",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "Line_Details",
                table: "Documents",
                type: "TEXT",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "Line_DetailsEdited",
                table: "Documents",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "Line_Status",
                table: "Documents",
                type: "TEXT",
                maxLength: 10,
                nullable: false,
                defaultValue: "New");

            migrationBuilder.AddColumn<int>(
                name: "Rotation",
                table: "Documents",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateIndex(
                name: "IX_Documents_Line_Status",
                table: "Documents",
                column: "Line_Status");

            migrationBuilder.Sql(
                """
                UPDATE Documents SET
                    Line_Date = Recognition_Date,
                    Line_Amount = CASE
                        WHEN Recognition_Operation IN ('IncomeReturn', 'ExpenseReturn') THEN -Recognition_Amount
                        ELSE Recognition_Amount
                    END,
                    Line_Details = NULLIF(TRIM(Recognition_Seller), '')
                WHERE Recognition_Status = 'Done';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Documents_Line_Status",
                table: "Documents");

            migrationBuilder.DropColumn(
                name: "Line_Amount",
                table: "Documents");

            migrationBuilder.DropColumn(
                name: "Line_AmountEdited",
                table: "Documents");

            migrationBuilder.DropColumn(
                name: "Line_Comment",
                table: "Documents");

            migrationBuilder.DropColumn(
                name: "Line_ConfirmedAt",
                table: "Documents");

            migrationBuilder.DropColumn(
                name: "Line_Date",
                table: "Documents");

            migrationBuilder.DropColumn(
                name: "Line_DateEdited",
                table: "Documents");

            migrationBuilder.DropColumn(
                name: "Line_Details",
                table: "Documents");

            migrationBuilder.DropColumn(
                name: "Line_DetailsEdited",
                table: "Documents");

            migrationBuilder.DropColumn(
                name: "Line_Status",
                table: "Documents");

            migrationBuilder.DropColumn(
                name: "Rotation",
                table: "Documents");
        }
    }
}
