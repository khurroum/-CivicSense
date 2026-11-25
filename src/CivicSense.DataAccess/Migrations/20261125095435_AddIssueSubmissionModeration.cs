using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace CivicSense.DataAccess.Migrations
{
    /// <inheritdoc />
    public partial class AddIssueSubmissionModeration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Users_PermissionGroups_CustomRoleId",
                table: "Users");

            migrationBuilder.DropIndex(
                name: "IX_Users_CustomRoleId",
                table: "Users");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Users_CustomRole",
                table: "Users");

            migrationBuilder.AddColumn<DateTime>(
                name: "ModeratedAt",
                table: "Issues",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ModeratedById",
                table: "Issues",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ModerationReason",
                table: "Issues",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<byte>(
                name: "ModerationStatus",
                table: "Issues",
                type: "tinyint",
                nullable: false,
                defaultValue: (byte)0);

            migrationBuilder.CreateTable(
                name: "IssueModerationAudits",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    IssueId = table.Column<int>(type: "int", nullable: false),
                    OldStatus = table.Column<byte>(type: "tinyint", nullable: true),
                    NewStatus = table.Column<byte>(type: "tinyint", nullable: false),
                    ChangedById = table.Column<int>(type: "int", nullable: false),
                    Note = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    ChangedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IssueModerationAudits", x => x.Id);
                    table.ForeignKey(
                        name: "FK_IssueModerationAudits_Issues_IssueId",
                        column: x => x.IssueId,
                        principalTable: "Issues",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_IssueModerationAudits_Users_ChangedById",
                        column: x => x.ChangedById,
                        principalTable: "Users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "IssueModerationStatuses",
                columns: table => new
                {
                    Id = table.Column<byte>(type: "tinyint", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IssueModerationStatuses", x => x.Id);
                });

            migrationBuilder.InsertData(
                table: "IssueModerationStatuses",
                columns: new[] { "Id", "Name" },
                values: new object[,]
                {
                    { (byte)0, "Pending Approval" },
                    { (byte)1, "Approved" },
                    { (byte)2, "Rejected" }
                });

            migrationBuilder.InsertData(
                table: "Permissions",
                columns: new[] { "Id", "DisplayText", "IsActive", "Name", "ParentId" },
                values: new object[] { -101, "Approve or reject submissions", true, "Issues.Moderate", null });

            migrationBuilder.InsertData(
                table: "PermissionGroupMaps",
                columns: new[] { "Id", "IsActive", "PermissionGroupId", "PermissionId" },
                values: new object[] { -101, true, 3, -101 });

            migrationBuilder.CreateIndex(
                name: "IX_Issues_ModeratedById",
                table: "Issues",
                column: "ModeratedById");

            migrationBuilder.CreateIndex(
                name: "IX_Issues_ModerationStatus",
                table: "Issues",
                column: "ModerationStatus");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Issues_ApprovalBeforeWork",
                table: "Issues",
                sql: "[IssueType] <> 1 OR [ModerationStatus] = 1 OR [Status] = 1");

            migrationBuilder.CreateIndex(
                name: "IX_IssueModerationAudits_ChangedById",
                table: "IssueModerationAudits",
                column: "ChangedById");

            migrationBuilder.CreateIndex(
                name: "IX_IssueModerationAudits_IssueId_ChangedAt",
                table: "IssueModerationAudits",
                columns: new[] { "IssueId", "ChangedAt" });

            migrationBuilder.AddForeignKey(
                name: "FK_Issues_IssueModerationStatuses_ModerationStatus",
                table: "Issues",
                column: "ModerationStatus",
                principalTable: "IssueModerationStatuses",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_Issues_Users_ModeratedById",
                table: "Issues",
                column: "ModeratedById",
                principalTable: "Users",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Issues_IssueModerationStatuses_ModerationStatus",
                table: "Issues");

            migrationBuilder.DropForeignKey(
                name: "FK_Issues_Users_ModeratedById",
                table: "Issues");

            migrationBuilder.DropTable(
                name: "IssueModerationAudits");

            migrationBuilder.DropTable(
                name: "IssueModerationStatuses");

            migrationBuilder.DropIndex(
                name: "IX_Issues_ModeratedById",
                table: "Issues");

            migrationBuilder.DropIndex(
                name: "IX_Issues_ModerationStatus",
                table: "Issues");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Issues_ApprovalBeforeWork",
                table: "Issues");

            migrationBuilder.DeleteData(
                table: "PermissionGroupMaps",
                keyColumn: "Id",
                keyValue: -101);

            migrationBuilder.DeleteData(
                table: "Permissions",
                keyColumn: "Id",
                keyValue: -101);

            migrationBuilder.DropColumn(
                name: "ModeratedAt",
                table: "Issues");

            migrationBuilder.DropColumn(
                name: "ModeratedById",
                table: "Issues");

            migrationBuilder.DropColumn(
                name: "ModerationReason",
                table: "Issues");

            migrationBuilder.DropColumn(
                name: "ModerationStatus",
                table: "Issues");

            migrationBuilder.CreateIndex(
                name: "IX_Users_CustomRoleId",
                table: "Users",
                column: "CustomRoleId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Users_CustomRole",
                table: "Users",
                sql: "[CustomRoleId] IS NULL OR [Role] IN (1, 2)");

            migrationBuilder.AddForeignKey(
                name: "FK_Users_PermissionGroups_CustomRoleId",
                table: "Users",
                column: "CustomRoleId",
                principalTable: "PermissionGroups",
                principalColumn: "Id");
        }
    }
}
