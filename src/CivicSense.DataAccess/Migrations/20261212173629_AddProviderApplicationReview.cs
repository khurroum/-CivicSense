using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CivicSense.DataAccess.Migrations
{
    /// <inheritdoc />
    public partial class AddProviderApplicationReview : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ApplicationRejectionReason",
                table: "ServiceProviders",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ApplicationReviewedAt",
                table: "ServiceProviders",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ApplicationReviewedById",
                table: "ServiceProviders",
                type: "int",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ApplicationRejectionReason",
                table: "ServiceProviders");

            migrationBuilder.DropColumn(
                name: "ApplicationReviewedAt",
                table: "ServiceProviders");

            migrationBuilder.DropColumn(
                name: "ApplicationReviewedById",
                table: "ServiceProviders");
        }
    }
}
