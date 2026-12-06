using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ExpenseReport.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Этап 2: распознанные реквизиты в таблице Documents. Уже загруженные документы получают
    /// статус Pending и распознаются при следующем запуске.
    /// </summary>
    public partial class AddRecognition : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "Recognition_Amount",
                table: "Documents",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "Recognition_CompletedAt",
                table: "Documents",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "Recognition_Date",
                table: "Documents",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Recognition_Engine",
                table: "Documents",
                type: "TEXT",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Recognition_Error",
                table: "Documents",
                type: "TEXT",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Recognition_Evidence",
                table: "Documents",
                type: "TEXT",
                nullable: false,
                defaultValue: "{}");

            migrationBuilder.AddColumn<string>(
                name: "Recognition_Fd",
                table: "Documents",
                type: "TEXT",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "Recognition_Fee",
                table: "Documents",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Recognition_Fn",
                table: "Documents",
                type: "TEXT",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Recognition_Fp",
                table: "Documents",
                type: "TEXT",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "Recognition_NeedsReview",
                table: "Documents",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "Recognition_Operation",
                table: "Documents",
                type: "TEXT",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Recognition_PageCount",
                table: "Documents",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "Recognition_Seller",
                table: "Documents",
                type: "TEXT",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Recognition_SellerInn",
                table: "Documents",
                type: "TEXT",
                maxLength: 12,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Recognition_Status",
                table: "Documents",
                type: "TEXT",
                maxLength: 10,
                nullable: false,
                defaultValue: "Pending");

            migrationBuilder.AddColumn<string>(
                name: "Recognition_Text",
                table: "Documents",
                type: "TEXT",
                maxLength: 20000,
                nullable: true);

            migrationBuilder.AddColumn<TimeOnly>(
                name: "Recognition_Time",
                table: "Documents",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Recognition_Type",
                table: "Documents",
                type: "TEXT",
                maxLength: 20,
                nullable: false,
                defaultValue: "Other");

            migrationBuilder.AddColumn<string>(
                name: "Recognition_Warnings",
                table: "Documents",
                type: "TEXT",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.CreateIndex(
                name: "IX_Documents_Recognition_Status",
                table: "Documents",
                column: "Recognition_Status");

            migrationBuilder.CreateIndex(
                name: "IX_Documents_Sha256",
                table: "Documents",
                column: "Sha256");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Documents_Recognition_Status",
                table: "Documents");

            migrationBuilder.DropIndex(
                name: "IX_Documents_Sha256",
                table: "Documents");

            migrationBuilder.DropColumn(
                name: "Recognition_Amount",
                table: "Documents");

            migrationBuilder.DropColumn(
                name: "Recognition_CompletedAt",
                table: "Documents");

            migrationBuilder.DropColumn(
                name: "Recognition_Date",
                table: "Documents");

            migrationBuilder.DropColumn(
                name: "Recognition_Engine",
                table: "Documents");

            migrationBuilder.DropColumn(
                name: "Recognition_Error",
                table: "Documents");

            migrationBuilder.DropColumn(
                name: "Recognition_Evidence",
                table: "Documents");

            migrationBuilder.DropColumn(
                name: "Recognition_Fd",
                table: "Documents");

            migrationBuilder.DropColumn(
                name: "Recognition_Fee",
                table: "Documents");

            migrationBuilder.DropColumn(
                name: "Recognition_Fn",
                table: "Documents");

            migrationBuilder.DropColumn(
                name: "Recognition_Fp",
                table: "Documents");

            migrationBuilder.DropColumn(
                name: "Recognition_NeedsReview",
                table: "Documents");

            migrationBuilder.DropColumn(
                name: "Recognition_Operation",
                table: "Documents");

            migrationBuilder.DropColumn(
                name: "Recognition_PageCount",
                table: "Documents");

            migrationBuilder.DropColumn(
                name: "Recognition_Seller",
                table: "Documents");

            migrationBuilder.DropColumn(
                name: "Recognition_SellerInn",
                table: "Documents");

            migrationBuilder.DropColumn(
                name: "Recognition_Status",
                table: "Documents");

            migrationBuilder.DropColumn(
                name: "Recognition_Text",
                table: "Documents");

            migrationBuilder.DropColumn(
                name: "Recognition_Time",
                table: "Documents");

            migrationBuilder.DropColumn(
                name: "Recognition_Type",
                table: "Documents");

            migrationBuilder.DropColumn(
                name: "Recognition_Warnings",
                table: "Documents");
        }
    }
}
