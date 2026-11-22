using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CivicSense.DataAccess.Migrations
{
    /// <inheritdoc />
    public partial class AddCustomAccessRoles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "CustomRoleId",
                table: "Users",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<byte>(
                name: "CustomRoleBaseId",
                table: "PermissionGroups",
                type: "tinyint",
                nullable: true);

            migrationBuilder.UpdateData(
                table: "PermissionGroups",
                keyColumn: "Id",
                keyValue: 1,
                column: "CustomRoleBaseId",
                value: null);

            migrationBuilder.UpdateData(
                table: "PermissionGroups",
                keyColumn: "Id",
                keyValue: 2,
                column: "CustomRoleBaseId",
                value: null);

            migrationBuilder.UpdateData(
                table: "PermissionGroups",
                keyColumn: "Id",
                keyValue: 3,
                column: "CustomRoleBaseId",
                value: null);

            migrationBuilder.CreateIndex(
                name: "IX_Users_CustomRoleId",
                table: "Users",
                column: "CustomRoleId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Users_CustomRole",
                table: "Users",
                sql: "[CustomRoleId] IS NULL OR [Role] IN (1, 2)");

            migrationBuilder.CreateIndex(
                name: "IX_PermissionGroups_CustomRoleBaseId",
                table: "PermissionGroups",
                column: "CustomRoleBaseId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PermissionGroups_RoleType",
                table: "PermissionGroups",
                sql: "([DefaultRoleId] IS NULL OR [CustomRoleBaseId] IS NULL) AND ([CustomRoleBaseId] IS NULL OR [CustomRoleBaseId] IN (1, 2))");

            migrationBuilder.AddForeignKey(
                name: "FK_PermissionGroups_UserRoles_CustomRoleBaseId",
                table: "PermissionGroups",
                column: "CustomRoleBaseId",
                principalTable: "UserRoles",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_Users_PermissionGroups_CustomRoleId",
                table: "Users",
                column: "CustomRoleId",
                principalTable: "PermissionGroups",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_PermissionGroups_UserRoles_CustomRoleBaseId",
                table: "PermissionGroups");

            migrationBuilder.DropForeignKey(
                name: "FK_Users_PermissionGroups_CustomRoleId",
                table: "Users");

            migrationBuilder.DropIndex(
                name: "IX_Users_CustomRoleId",
                table: "Users");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Users_CustomRole",
                table: "Users");

            migrationBuilder.DropIndex(
                name: "IX_PermissionGroups_CustomRoleBaseId",
                table: "PermissionGroups");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PermissionGroups_RoleType",
                table: "PermissionGroups");

            migrationBuilder.DropColumn(
                name: "CustomRoleId",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "CustomRoleBaseId",
                table: "PermissionGroups");
        }
    }
}
