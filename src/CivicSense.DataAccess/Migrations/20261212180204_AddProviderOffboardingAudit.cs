using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CivicSense.DataAccess.Migrations
{
    /// <inheritdoc />
    public partial class AddProviderOffboardingAudit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ProviderOffboardingAudits",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PreviousProviderId = table.Column<int>(type: "int", nullable: false),
                    NewProviderId = table.Column<int>(type: "int", nullable: true),
                    ServiceRequestId = table.Column<int>(type: "int", nullable: true),
                    PerformedByUserId = table.Column<int>(type: "int", nullable: false),
                    Action = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProviderOffboardingAudits", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ProviderOffboardingAudits_PreviousProviderId_CreatedAt",
                table: "ProviderOffboardingAudits",
                columns: new[] { "PreviousProviderId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ProviderOffboardingAudits_ServiceRequestId",
                table: "ProviderOffboardingAudits",
                column: "ServiceRequestId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ProviderOffboardingAudits");
        }
    }
}
