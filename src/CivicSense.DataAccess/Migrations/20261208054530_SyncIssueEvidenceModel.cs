
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CivicSense.DataAccess.Migrations
{
    public partial class SyncIssueEvidenceModel : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsCurrent",
                table: "IssueImages",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsWithdrawn",
                table: "IssueImages",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "RevisionNumber",
                table: "IssueImages",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<DateTime>(
                name: "WithdrawnAt",
                table: "IssueImages",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "WithdrawnById",
                table: "IssueImages",
                type: "int",
                nullable: true);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsCurrent",
                table: "IssueImages");

            migrationBuilder.DropColumn(
                name: "IsWithdrawn",
                table: "IssueImages");

            migrationBuilder.DropColumn(
                name: "RevisionNumber",
                table: "IssueImages");

            migrationBuilder.DropColumn(
                name: "WithdrawnAt",
                table: "IssueImages");

            migrationBuilder.DropColumn(
                name: "WithdrawnById",
                table: "IssueImages");
        }
    }
}
