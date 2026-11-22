using CivicSense.DataAccess.Interface;
using CivicSense.Entities;
using Microsoft.EntityFrameworkCore;

namespace CivicSense.DataAccess.Implementation
{
    public class PermissionRepository : IPermissionRepository
    {
        private readonly ApplicationDbContext _context;

        public PermissionRepository(ApplicationDbContext context)
        {
            _context = context;
        }

        public Task<bool> HasPermissionAsync(
            int userId, string permissionCode)
        {
            return _context.Permissions
                .AsNoTracking()
                .AnyAsync(p =>
                    p.Name == permissionCode &&
                    p.IsActive &&

                    _context.Users.Any(u =>
                        u.Id == userId &&
                        u.IsActive &&
                        (
                            p.Name != PermissionCodes.ManageAccess ||
                            (
                                u.Role == UserRoleLookup.Admin &&
                                u.CustomRoleId == null
                            )
                        )) &&

                    // Individual denial overrides every grant.
                    !_context.UserPermissions.Any(up =>
                        up.UserId == userId &&
                        up.PermissionId == p.Id &&
                        up.IsActive &&
                        !up.IsAllowed) &&

                    (
                        // Direct permission.
                        _context.UserPermissions.Any(up =>
                            up.UserId == userId &&
                            up.PermissionId == p.Id &&
                            up.IsActive &&
                            up.IsAllowed)

                        ||

                        _context.PermissionGroupMaps.Any(m =>
                            m.PermissionId == p.Id &&
                            m.IsActive &&

                            _context.PermissionGroups.Any(g =>
                                g.Id == m.PermissionGroupId &&
                                g.IsActive &&

                                (
                                    // Built-in role inheritance.
                                    _context.Users.Any(u =>
                                        u.Id == userId &&
                                        u.IsActive &&
                                        u.CustomRoleId == null &&
                                        g.DefaultRoleId == u.Role)

                                    ||

                                    // Selected custom role.
                                    _context.Users.Any(u =>
                                        u.Id == userId &&
                                        u.IsActive &&
                                        u.CustomRoleId == g.Id &&
                                        g.CustomRoleBaseId == u.Role)

                                    ||

                                    // Optional permission groups.
                                    (
                                        g.DefaultRoleId == null &&
                                        g.CustomRoleBaseId == null &&

                                        _context.UserPermissions.Any(up =>
                                            up.UserId == userId &&
                                            up.PermissionGroupId == g.Id &&
                                            up.IsActive &&
                                            up.IsAllowed)
                                    )
                                )
                            )
                        )
                    ));
        }
    }
}