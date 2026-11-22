using System.ComponentModel.DataAnnotations;
using CivicSense.DataAccess;
using CivicSense.DataAccess.Implementation;
using CivicSense.Entities;
using CivicSense.Facade.DTOs;
using CivicSense.Facade.Implementation;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CivicSense.Tests
{
    public class CustomRoleIntegrationTests
    {
        [Fact]
        public async Task CustomRolesAndPermissionChecklist_ShouldWork()
        {
            var connectionString =
                @"Server=(localdb)\MSSQLLocalDB;" +
                $"Database=CivicSense_Roles_{Guid.NewGuid():N};" +
                "Trusted_Connection=True;" +
                "TrustServerCertificate=True;";

            var options =
                new DbContextOptionsBuilder<ApplicationDbContext>()
                    .UseSqlServer(connectionString)
                    .Options;

            await using var db =
                new ApplicationDbContext(options);

            try
            {
                await db.Database.MigrateAsync();

                var admin = new User
                {
                    FullName = "Test Administrator",
                    Email = "role-admin@example.test",
                    PasswordHash = "TEST_ONLY",
                    Role = UserRoleLookup.Admin,
                    IsActive = true
                };

                db.Users.Add(admin);
                await db.SaveChangesAsync();

                var permissionService = new PermissionService(
                    new PermissionRepository(db));

                var accessService = new AccessAdminService(
                    new AccessAdminRepository(db),
                    permissionService);

                var permission = await db.Permissions
                    .SingleAsync(x =>
                        x.Name == PermissionCodes.ManageCategories);

                var protectedPermission = await db.Permissions
                    .SingleAsync(x =>
                        x.Name == PermissionCodes.ManageAccess);

                // Create a custom role with Category permission.
                int roleId =
                    await accessService.SaveGroupAsync(
                        0,
                        new GroupAdminInputDto
                        {
                            Name = "Category Officer",
                            CustomRoleBaseId =
                                UserRoleLookup.Staff,
                            PermissionIds =
                                new[] { permission.Id }
                        },
                        admin.Id);

                const string password =
                    "RoleTestPassword!2026";

                // Create an account using the custom role.
                int userId =
                    await accessService.SaveUserAsync(
                        0,
                        new UserAdminInputDto
                        {
                            FullName = "Test Category Officer",
                            Email = "officer@example.test",
                            Password = password,
                            ConfirmPassword = password,
                            RoleGroupId = roleId
                        },
                        admin.Id);

                var user = await db.Users
                    .AsNoTracking()
                    .SingleAsync(x => x.Id == userId);

                Assert.Equal(
                    UserRoleLookup.Staff,
                    user.Role);

                Assert.Equal<int?>(
                    roleId,
                    user.CustomRoleId);

                Assert.True(
                    await permissionService.HasPermissionAsync(
                        userId,
                        PermissionCodes.ManageCategories));

                // Custom role does not grant Access.Manage.
                Assert.False(
                    await permissionService.HasPermissionAsync(
                        userId,
                        PermissionCodes.ManageAccess));

                // Check the selected role in the user directory.
                var accounts =
                    await accessService.GetUsersAsync(admin.Id);

                Assert.Equal(
                    "Category Officer",
                    accounts.Single(x => x.Id == userId).RoleName);

                // Uncheck inherited permission.
                var page =
                    await accessService.GetUserPageAsync(
                        userId, admin.Id);

                await accessService.SaveChecklistAsync(
                    userId,
                    new PermissionChecklistDto
                    {
                        Version = page.Form.Version!,
                        SelectedPermissionIds =
                            Array.Empty<int>()
                    },
                    admin.Id);

                Assert.False(
                    await permissionService.HasPermissionAsync(
                        userId,
                        PermissionCodes.ManageCategories));

                page = await accessService.GetUserPageAsync(
                    userId, admin.Id);

                Assert.Equal(
                    "Deny",
                    page.Permissions
                        .Single(x => x.Id == permission.Id)
                        .DirectState);

                // Remove denial and restore inheritance.
                await accessService.SaveChecklistAsync(
                    userId,
                    new PermissionChecklistDto
                    {
                        Version = page.Form.Version!,
                        ResetPermissionIds =
                            new[] { permission.Id }
                    },
                    admin.Id);

                Assert.True(
                    await permissionService.HasPermissionAsync(
                        userId,
                        PermissionCodes.ManageCategories));

                // Create an optional permission group.
                int groupId =
                    await accessService.SaveGroupAsync(
                        0,
                        new GroupAdminInputDto
                        {
                            Name = "Additional Category Managers",
                            PermissionIds =
                                new[] { permission.Id }
                        },
                        admin.Id);

                page = await accessService.GetUserPageAsync(
                    userId, admin.Id);

                page.Form.GroupIds = new[] { groupId };

                await accessService.SaveUserAsync(
                    userId, page.Form, admin.Id);

                // Remove permission from custom role.
                var rolePage =
                    await accessService.GetGroupPageAsync(
                        roleId, admin.Id);

                rolePage.Form.PermissionIds =
                    Array.Empty<int>();

                await accessService.SaveGroupAsync(
                    roleId,
                    rolePage.Form,
                    admin.Id);

                // Optional group still grants the permission.
                Assert.True(
                    await permissionService.HasPermissionAsync(
                        userId,
                        PermissionCodes.ManageCategories));

                // Remove the optional group.
                page = await accessService.GetUserPageAsync(
                    userId, admin.Id);

                page.Form.GroupIds = Array.Empty<int>();

                await accessService.SaveUserAsync(
                    userId, page.Form, admin.Id);

                Assert.False(
                    await permissionService.HasPermissionAsync(
                        userId,
                        PermissionCodes.ManageCategories));

                // Add permission directly through the checklist.
                page = await accessService.GetUserPageAsync(
                    userId, admin.Id);

                await accessService.SaveChecklistAsync(
                    userId,
                    new PermissionChecklistDto
                    {
                        Version = page.Form.Version!,
                        SelectedPermissionIds =
                            new[] { permission.Id }
                    },
                    admin.Id);

                Assert.True(
                    await permissionService.HasPermissionAsync(
                        userId,
                        PermissionCodes.ManageCategories));

                // Reject protected permissions in a custom role.
                await Assert.ThrowsAsync<ValidationException>(
                    () => accessService.SaveGroupAsync(
                        0,
                        new GroupAdminInputDto
                        {
                            Name = "Invalid Protected Role",
                            CustomRoleBaseId =
                                UserRoleLookup.Staff,
                            PermissionIds =
                                new[] { protectedPermission.Id }
                        },
                        admin.Id));

                // Reject unauthorized administration.
                await Assert.ThrowsAsync<
                    UnauthorizedAccessException>(
                    () => accessService.GetUsersAsync(userId));

                // A role cannot be assigned as an optional group.
                page = await accessService.GetUserPageAsync(
                    userId, admin.Id);

                page.Form.GroupIds = new[] { roleId };

                await Assert.ThrowsAsync<ValidationException>(
                    () => accessService.SaveUserAsync(
                        userId, page.Form, admin.Id));

                // Public registration still creates a Resident.
                var accountService = new AccountService(
                    new UserRepository(db));

                var registered =
                    await accountService.RegisterAsync(
                        new RegisterDto
                        {
                            FullName = "Registered Resident",
                            Email = "registered@example.test",
                            Password = password,
                            ConfirmPassword = password
                        });

                var resident = await db.Users
                    .AsNoTracking()
                    .SingleAsync(x =>
                        x.Id == registered.Id);

                Assert.Equal(
                    UserRoleLookup.Resident,
                    resident.Role);

                Assert.Null(resident.CustomRoleId);
            }
            finally
            {
                db.ChangeTracker.Clear();

                await db.Database.EnsureDeletedAsync();
            }
        }
    }
}