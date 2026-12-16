using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CivicSense.DataAccess.Migrations
{
    /// <inheritdoc />
    public partial class AddManualPaymentVerification : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_PaymentTransactions_ServiceRequestId",
                table: "PaymentTransactions");

            migrationBuilder.AddColumn<string>(
                name: "ReviewNote",
                table: "PaymentTransactions",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ReviewedAt",
                table: "PaymentTransactions",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ReviewedByUserId",
                table: "PaymentTransactions",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                table: "PaymentTransactions",
                type: "rowversion",
                rowVersion: true,
                nullable: false,
                defaultValue: new byte[0]);

            migrationBuilder.AddColumn<int>(
                name: "SubmittedByUserId",
                table: "PaymentTransactions",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_PaymentTransactions_OneActivePaymentPerRequest",
                table: "PaymentTransactions",
                column: "ServiceRequestId",
                unique: true,
                filter: "[Status] IN (1, 3)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_PaymentTransactions_OneActivePaymentPerRequest",
                table: "PaymentTransactions");

            migrationBuilder.DropColumn(
                name: "ReviewNote",
                table: "PaymentTransactions");

            migrationBuilder.DropColumn(
                name: "ReviewedAt",
                table: "PaymentTransactions");

            migrationBuilder.DropColumn(
                name: "ReviewedByUserId",
                table: "PaymentTransactions");

            migrationBuilder.DropColumn(
                name: "RowVersion",
                table: "PaymentTransactions");

            migrationBuilder.DropColumn(
                name: "SubmittedByUserId",
                table: "PaymentTransactions");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentTransactions_ServiceRequestId",
                table: "PaymentTransactions",
                column: "ServiceRequestId");
        }
    }
}
