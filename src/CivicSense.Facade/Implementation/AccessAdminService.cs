using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text.Json;
using CivicSense.DataAccess.Interface;
using CivicSense.Entities;
using CivicSense.Facade.DTOs;
using CivicSense.Facade.Interface;
using CivicSense.Framework.Security;
using Microsoft.EntityFrameworkCore;

namespace CivicSense.Facade.Implementation
{
    public class AccessAdminService : IAccessAdminService
    {
        private readonly IAccessAdminRepository _repository;
        private readonly IPermissionService _permissions;

        public AccessAdminService(
            IAccessAdminRepository repository,
            IPermissionService permissions)
        {
            _repository = repository;
            _permissions = permissions;
        }

        private sealed record Catalog(
            List<Permission> Permissions,
            List<PermissionGroup> Groups,
            List<PermissionGroupMap> Maps);

        private async Task<Catalog> LoadCatalogAsync()
        {
            return new Catalog(
                await _repository.GetPermissionsAsync(),
                await _repository.GetGroupsAsync(),
                await _repository.GetMapsAsync());
        }

        private async Task RequireManagerAsync(int actorId)
        {
            if (!await _repository.IsActiveAdminAsync(actorId))
            {
                throw new UnauthorizedAccessException(
                    "Administrator access is required.");
            }

            await _permissions.RequireAsync(
                actorId, PermissionCodes.ManageAccess);
        }

        private static bool IsRole(PermissionGroup group)
        {
            return group.DefaultRoleId.HasValue ||
                   group.CustomRoleBaseId.HasValue;
        }

        private static bool IsProtected(Permission permission)
        {
            return permission.Name ==
                PermissionCodes.ManageAccess;
        }

        private static string RoleName(PermissionGroup role)
        {
            return role.DefaultRoleId.HasValue
                ? UserRoleLookup.NameOf(role.DefaultRoleId)
                : role.Name;
        }

        private static byte? BaseRole(PermissionGroup group)
        {
            return group.DefaultRoleId ?? group.CustomRoleBaseId;
        }

        // =============================================
        // USER DIRECTORY
        // =============================================

        public async Task<List<AccessUserDto>> GetUsersAsync(
            int actorId)
        {
            await RequireManagerAsync(actorId);

            var users = await _repository.GetUsersAsync();
            var groups = await _repository.GetGroupsAsync();

            return users.Select(user => new AccessUserDto
            {
                Id = user.Id,
                FullName = user.FullName,
                Email = user.Email,
                Role = user.Role,
                CustomRoleId = user.CustomRoleId,
                CustomRoleName = groups.FirstOrDefault(g =>
                    g.Id == user.CustomRoleId &&
                    g.CustomRoleBaseId == user.Role)?.Name,
                IsActive = user.IsActive
            }).ToList();
        }

        // =============================================
        // ROLES AND GROUPS
        // =============================================

        public async Task<List<AccessGroupDto>> GetGroupsAsync(
            int actorId)
        {
            await RequireManagerAsync(actorId);

            var groups = await _repository.GetGroupsAsync();

            return groups.Select(g => new AccessGroupDto
            {
                Id = g.Id,
                Name = g.Name,
                Tag = g.Tag,
                DefaultRoleId = g.DefaultRoleId,
                CustomRoleBaseId = g.CustomRoleBaseId,
                IsActive = g.IsActive
            }).ToList();
        }

        public async Task<GroupAdminPageDto> GetGroupPageAsync(
            int id, int actorId)
        {
            await RequireManagerAsync(actorId);

            if (id < 0)
                throw new KeyNotFoundException();

            var page = new GroupAdminPageDto { Id = id };
            var catalog = await LoadCatalogAsync();

            var maps = catalog.Maps
                .Where(x => x.PermissionGroupId == id)
                .ToList();

            if (id > 0)
            {
                var group = catalog.Groups
                    .SingleOrDefault(x => x.Id == id)
                    ?? throw new KeyNotFoundException(
                        "Role or group not found.");

                page.DefaultRoleId = group.DefaultRoleId;

                page.Form = new GroupAdminInputDto
                {
                    Name = group.Name,
                    Tag = group.Tag,
                    CustomRoleBaseId = group.CustomRoleBaseId,
                    IsActive = group.IsActive,

                    PermissionIds = catalog.Permissions
                        .Where(p => p.IsActive &&
                            !IsProtected(p) &&
                            maps.Any(m =>
                                m.PermissionId == p.Id &&
                                m.IsActive))
                        .Select(p => p.Id)
                        .ToArray(),

                    Version = GroupVersion(group, maps)
                };
            }

            page.Permissions = catalog.Permissions
                .Select(p => new PermissionOptionDto
                {
                    Id = p.Id,
                    Code = p.Name,
                    Label = p.DisplayText,
                    IsActive = p.IsActive,
                    IsReserved = IsProtected(p),
                    IsSelected = maps.Any(m =>
                        m.PermissionId == p.Id &&
                        m.IsActive)
                }).ToList();

            return page;
        }

        // =============================================
        // CREATE OR UPDATE ROLE / GROUP
        // =============================================

        public async Task<int> SaveGroupAsync(
            int id,
            GroupAdminInputDto dto,
            int actorId)
        {
            await using var transaction =
                await _repository.BeginWriteAsync();

            await RequireManagerAsync(actorId);

            FacadeValidation.Validate(dto);

            if (id < 0)
                throw new KeyNotFoundException();

            string name = dto.Name.Trim();

            if (name.Length < 2)
                throw new ValidationException(
                    "Name must contain at least 2 characters.");

            if (await _repository.GroupNameExistsAsync(name, id))
                throw new ValidationException(
                    "This role or group name already exists.");

            if (dto.CustomRoleBaseId.HasValue &&
                dto.CustomRoleBaseId != UserRoleLookup.Resident &&
                dto.CustomRoleBaseId != UserRoleLookup.Staff)
            {
                throw new ValidationException(
                    "Invalid custom role classification.");
            }

            var catalog = await LoadCatalogAsync();

            var permittedIds = catalog.Permissions
                .Where(p => p.IsActive && !IsProtected(p))
                .Select(p => p.Id)
                .ToHashSet();

            var selected = ToSet(dto.PermissionIds);

            RequireSubset(selected, permittedIds);

            PermissionGroup group;
            var maps = new List<PermissionGroupMap>();

            if (id == 0)
            {
                group = new PermissionGroup
                {
                    Name = name,
                    Tag = dto.Tag?.Trim(),
                    DefaultRoleId = null,
                    CustomRoleBaseId = dto.CustomRoleBaseId,
                    IsActive = dto.IsActive
                };

                _repository.Add(group);
                await _repository.SaveAsync();
            }
            else
            {
                group = await _repository.GetGroupAsync(
                    id, tracking: true)
                    ?? throw new KeyNotFoundException(
                        "Role or group not found.");

                maps = await _repository.GetMapsAsync(
                    id, tracking: true);

                RequireVersion(
                    dto.Version, GroupVersion(group, maps));

                if (group.CustomRoleBaseId != dto.CustomRoleBaseId)
                {
                    throw new ValidationException(
                        "The type of an existing role or group cannot be changed.");
                }

                if (group.DefaultRoleId == UserRoleLookup.Admin &&
                    !dto.IsActive)
                {
                    throw new ValidationException(
                        "The default Admin role is protected.");
                }

                group.Name = name;
                group.Tag = dto.Tag?.Trim();
                group.IsActive = dto.IsActive;
            }

            foreach (var map in maps)
            {
                // Preserve protected or disabled catalogue entries.
                if (!permittedIds.Contains(map.PermissionId))
                    continue;

                map.IsActive = selected.Contains(map.PermissionId);
            }

            foreach (int permissionId in selected)
            {
                if (maps.Any(x => x.PermissionId == permissionId))
                    continue;

                _repository.Add(new PermissionGroupMap
                {
                    PermissionGroupId = group.Id,
                    PermissionId = permissionId,
                    IsActive = true
                });
            }

            await _repository.SaveAsync();
            await transaction.CommitAsync();

            return group.Id;
        }

        // =============================================
        // LOAD USER AND EFFECTIVE PERMISSIONS
        // =============================================

        public async Task<UserAdminPageDto> GetUserPageAsync(
            int id, int actorId)
        {
            await RequireManagerAsync(actorId);

            if (id < 0)
                throw new KeyNotFoundException();

            var catalog = await LoadCatalogAsync();

            var page = new UserAdminPageDto
            {
                Id = id,
                CanEdit = id != actorId
            };

            User? user = null;
            var grants = new List<UserPermission>();

            if (id > 0)
            {
                user = await _repository.GetUserAsync(id)
                    ?? throw new KeyNotFoundException(
                        "User not found.");

                grants = await _repository.GetGrantsAsync(id);

                page.Form = new UserAdminInputDto
                {
                    FullName = user.FullName,
                    Email = user.Email,
                    Role = user.Role,
                    IsActive = user.IsActive,
                    Version = UserVersion(user, grants, catalog)
                };
            }

            int defaultRoleId = catalog.Groups
                .FirstOrDefault(g =>
                    g.DefaultRoleId == page.Form.Role)?.Id ?? 0;

            int selectedRoleId =
                user?.CustomRoleId ?? defaultRoleId;

            page.Form.RoleGroupId = selectedRoleId;

            page.Roles = catalog.Groups
                .Where(g =>
                    IsRole(g) &&
                    (g.IsActive || g.Id == selectedRoleId) &&
                    (id == 0 || BaseRole(g) == user!.Role))
                .Select(g => new RoleOptionDto
                {
                    Id = g.Id,
                    Name = RoleName(g),
                    BaseRole = BaseRole(g)!.Value,
                    IsActive = g.IsActive,
                    IsCustom = g.CustomRoleBaseId.HasValue
                }).ToList();

            var explicitGroups = grants
                .Where(x =>
                    x.PermissionGroupId.HasValue &&
                    x.IsActive &&
                    x.IsAllowed)
                .Select(x => x.PermissionGroupId!.Value)
                .ToHashSet();

            page.Groups = catalog.Groups
                .Where(g => !IsRole(g))
                .Select(g => new GroupOptionDto
                {
                    Id = g.Id,
                    Name = g.Name,
                    IsActive = g.IsActive,
                    IsSelected = explicitGroups.Contains(g.Id)
                })
                .ToList();

            page.Form.GroupIds = page.Groups
                .Where(g => g.IsActive && g.IsSelected)
                .Select(g => g.Id)
                .ToArray();

            var effectiveGroups = catalog.Groups
                .Where(g => g.IsActive &&
                    (
                        g.Id == selectedRoleId &&
                        BaseRole(g) == page.Form.Role
                        ||
                        !IsRole(g) &&
                        explicitGroups.Contains(g.Id)
                    ))
                .ToList();

            foreach (var permission in catalog.Permissions)
            {
                var direct = grants.FirstOrDefault(g =>
                    g.PermissionId == permission.Id &&
                    g.IsActive);

                var sources = effectiveGroups
                    .Where(g => catalog.Maps.Any(m =>
                        m.PermissionGroupId == g.Id &&
                        m.PermissionId == permission.Id &&
                        m.IsActive))
                    .Select(g => g.Name);

                bool allowed = id > 0 &&
                    await _permissions.HasPermissionAsync(
                        id, permission.Name);

                page.Permissions.Add(new PermissionOptionDto
                {
                    Id = permission.Id,
                    Label = permission.DisplayText,
                    Code = permission.Name,
                    IsActive = permission.IsActive,
                    IsReserved = IsProtected(permission),
                    DirectState = direct == null
                        ? "Inherit"
                        : direct.IsAllowed ? "Allow" : "Deny",

                    InheritedFrom = string.Join(", ", sources),
                    EffectiveAllowed = allowed
                });
            }

            page.Form.AllowIds = page.Permissions
                .Where(p =>
                    p.IsActive &&
                    !p.IsReserved &&
                    p.DirectState == "Allow")
                .Select(p => p.Id)
                .ToArray();

            page.Form.DenyIds = page.Permissions
                .Where(p =>
                    p.IsActive &&
                    !p.IsReserved &&
                    p.DirectState == "Deny")
                .Select(p => p.Id)
                .ToArray();

            return page;
        }

        // =============================================
        // CREATE OR EDIT USER ACCOUNT
        // =============================================

        public async Task<int> SaveUserAsync(
            int id,
            UserAdminInputDto dto,
            int actorId)
        {
            await using var transaction =
                await _repository.BeginWriteAsync();

            await RequireManagerAsync(actorId);
            FacadeValidation.Validate(dto);

            if (id < 0)
                throw new KeyNotFoundException();

            if (id == actorId)
                throw new ValidationException(
                    "You cannot modify your own account here.");

            string fullName = dto.FullName.Trim();
            string email = dto.Email.Trim().ToLowerInvariant();

            if (fullName.Length < 2)
                throw new ValidationException(
                    "Full name must contain at least 2 characters.");

            if (await _repository.EmailExistsAsync(email, id))
                throw new ValidationException(
                    "Email already belongs to another account.");

            var catalog = await LoadCatalogAsync();

            User? existingUser = null;
            var grants = new List<UserPermission>();

            if (id > 0)
            {
                existingUser = await _repository.GetUserAsync(
                    id, tracking: true)
                    ?? throw new KeyNotFoundException(
                        "User not found.");

                grants = await _repository.GetGrantsAsync(
                    id, tracking: true);

                RequireVersion(
                    dto.Version,
                    UserVersion(existingUser, grants, catalog));

                if (dto.Role != existingUser.Role)
                    throw new ValidationException(
                        "Existing account classification cannot be changed.");

                if (!string.IsNullOrEmpty(dto.Password) ||
                    !string.IsNullOrEmpty(dto.ConfirmPassword))
                {
                    throw new ValidationException(
                        "Password changes require a separate process.");
                }

                if (existingUser.IsActive &&
                    !dto.IsActive &&
                    await _repository.HasOpenWorkAsync(id))
                {
                    throw new ValidationException(
                        "This account still has active work.");
                }
            }

            var role = dto.RoleGroupId > 0
                ? catalog.Groups.FirstOrDefault(g =>
                    g.Id == dto.RoleGroupId && IsRole(g))
                : catalog.Groups.FirstOrDefault(g =>
                    g.DefaultRoleId == dto.Role);

            if (role == null)
                throw new ValidationException(
                    "Please select a valid role.");

            byte classification = BaseRole(role)
                ?? throw new ValidationException(
                    "Invalid role classification.");

            if (!UserRoleLookup.IsDefined(classification))
                throw new ValidationException(
                    "Unknown account classification.");

            if (role.CustomRoleBaseId == UserRoleLookup.Admin)
                throw new ValidationException(
                    "Custom Admin classifications are not supported.");

            if (existingUser != null &&
                existingUser.Role != classification)
            {
                throw new ValidationException(
                    "Select a role matching the existing account classification.");
            }

            int? customRoleId = role.CustomRoleBaseId.HasValue
                ? role.Id
                : null;

            bool keepingCurrentRole =
                existingUser != null &&
                existingUser.Role == classification &&
                existingUser.CustomRoleId == customRoleId;

            if (!role.IsActive && !keepingCurrentRole)
                throw new ValidationException(
                    "An inactive role cannot be assigned.");

            var groupIds = ToSet(dto.GroupIds);
            var allowIds = ToSet(dto.AllowIds);
            var denyIds = ToSet(dto.DenyIds);

            var permittedGroups = catalog.Groups
                .Where(g => !IsRole(g) && g.IsActive)
                .Select(g => g.Id)
                .ToHashSet();

            var permittedPermissions = catalog.Permissions
                .Where(p => p.IsActive && !IsProtected(p))
                .Select(p => p.Id)
                .ToHashSet();

            RequireSubset(groupIds, permittedGroups);

            if (!dto.PreserveDirectPermissions)
            {
                RequireSubset(allowIds, permittedPermissions);
                RequireSubset(denyIds, permittedPermissions);

                if (allowIds.Overlaps(denyIds))
                    throw new ValidationException(
                        "A permission cannot be both allowed and denied.");
            }

            User user;

            if (existingUser == null)
            {
                if (string.IsNullOrEmpty(dto.Password) ||
                    dto.Password.Length < 12 ||
                    dto.Password.Length > 128 ||
                    dto.Password != dto.ConfirmPassword)
                {
                    throw new ValidationException(
                        "Provide matching passwords of 12 to 128 characters.");
                }

                user = new User
                {
                    FullName = fullName,
                    Email = email,
                    PasswordHash =
                        PasswordHelper.HashPassword(dto.Password),
                    Role = classification,
                    CustomRoleId = customRoleId,
                    IsActive = dto.IsActive,
                    CreatedAt = DateTime.UtcNow
                };

                _repository.Add(user);
                await _repository.SaveAsync();
            }
            else
            {
                user = existingUser;
                user.FullName = fullName;
                user.Email = email;
                user.CustomRoleId = customRoleId;
                user.IsActive = dto.IsActive;
                user.UpdatedAt = DateTime.UtcNow;
            }

            // Update optional group memberships.
            foreach (var grant in grants.Where(g =>
                g.PermissionGroupId.HasValue))
            {
                grant.IsAllowed = true;
                grant.IsActive = groupIds.Contains(
                    grant.PermissionGroupId!.Value);
            }

            foreach (int groupId in groupIds)
            {
                if (grants.Any(g =>
                    g.PermissionGroupId == groupId))
                    continue;

                _repository.Add(new UserPermission
                {
                    UserId = user.Id,
                    PermissionGroupId = groupId,
                    IsAllowed = true,
                    IsActive = true
                });
            }

            // Backward-compatible direct permission updates.
            // The profile page preserves these overrides.
            if (!dto.PreserveDirectPermissions)
            {
                foreach (int permissionId in permittedPermissions)
                {
                    bool? allowed = allowIds.Contains(permissionId)
                        ? true
                        : denyIds.Contains(permissionId)
                            ? false
                            : null;

                    SetDirect(
                        user.Id,
                        permissionId,
                        allowed,
                        grants);
                }
            }

            await _repository.SaveAsync();
            await transaction.CommitAsync();

            return user.Id;
        }

        // =============================================
        // SAVE THE INDIVIDUAL PERMISSION CHECKLIST
        // =============================================

        public async Task SaveChecklistAsync(
            int userId,
            PermissionChecklistDto dto,
            int actorId)
        {
            await using var transaction =
                await _repository.BeginWriteAsync();

            await RequireManagerAsync(actorId);
            FacadeValidation.Validate(dto);

            if (userId <= 0)
                throw new KeyNotFoundException();

            if (userId == actorId)
                throw new ValidationException(
                    "You cannot modify your own permissions.");

            var user = await _repository.GetUserAsync(
                userId, tracking: true)
                ?? throw new KeyNotFoundException(
                    "User not found.");

            if (!user.IsActive)
                throw new ValidationException(
                    "Reactivate this account before editing permissions.");

            var grants = await _repository.GetGrantsAsync(
                userId, tracking: true);

            var catalog = await LoadCatalogAsync();

            RequireVersion(
                dto.Version,
                UserVersion(user, grants, catalog));

            var available = catalog.Permissions
                .Where(p => p.IsActive && !IsProtected(p))
                .ToList();

            var availableIds = available
                .Select(p => p.Id)
                .ToHashSet();

            var selected = ToSet(dto.SelectedPermissionIds);
            var reset = ToSet(dto.ResetPermissionIds);

            RequireSubset(selected, availableIds);
            RequireSubset(reset, availableIds);

            foreach (var permission in available)
            {
                // Reset removes the individual override and
                // restores inheritance from role and groups.
                if (reset.Contains(permission.Id))
                {
                    SetDirect(
                        userId, permission.Id, null, grants);

                    continue;
                }

                bool current = await _permissions
                    .HasPermissionAsync(userId, permission.Name);

                bool desired = selected.Contains(permission.Id);

                // Unchanged checkboxes keep their inheritance.
                if (current == desired)
                    continue;

                // Checked = direct grant.
                // Unchecked = direct denial.
                SetDirect(
                    userId, permission.Id, desired, grants);
            }

            user.UpdatedAt = DateTime.UtcNow;

            await _repository.SaveAsync();
            await transaction.CommitAsync();
        }

        private void SetDirect(
            int userId,
            int permissionId,
            bool? allowed,
            List<UserPermission> grants)
        {
            var grant = grants.FirstOrDefault(x =>
                x.PermissionId == permissionId);

            if (grant == null)
            {
                if (!allowed.HasValue)
                    return;

                grant = new UserPermission
                {
                    UserId = userId,
                    PermissionId = permissionId,
                    PermissionGroupId = null,
                    IsAllowed = allowed.Value,
                    IsActive = true
                };

                _repository.Add(grant);
                grants.Add(grant);

                return;
            }

            grant.IsActive = allowed.HasValue;

            if (allowed.HasValue)
                grant.IsAllowed = allowed.Value;
        }

        // =============================================
        // VALIDATION AND STALE-FORM PROTECTION
        // =============================================

        private static HashSet<int> ToSet(int[]? values)
        {
            return (values ?? Array.Empty<int>()).ToHashSet();
        }

        private static void RequireSubset(
            HashSet<int> selected,
            HashSet<int> allowed)
        {
            if (!selected.IsSubsetOf(allowed))
                throw new ValidationException(
                    "An invalid, inactive or protected item was selected.");
        }

        private static string Stamp(object data)
        {
            byte[] bytes =
                JsonSerializer.SerializeToUtf8Bytes(data);

            return Convert.ToHexString(
                SHA256.HashData(bytes));
        }

        private static void RequireVersion(
            string? submitted,
            string current)
        {
            if (string.IsNullOrEmpty(submitted) ||
                !string.Equals(
                    submitted,
                    current,
                    StringComparison.Ordinal))
            {
                throw new DbUpdateConcurrencyException(
                    "Permissions changed after this page was opened.");
            }
        }

        private static string GroupVersion(
            PermissionGroup group,
            List<PermissionGroupMap> maps)
        {
            return Stamp(new
            {
                group.Id,
                group.Name,
                group.Tag,
                group.DefaultRoleId,
                group.CustomRoleBaseId,
                group.IsActive,

                Maps = maps.OrderBy(x => x.Id)
                    .Select(x => new
                    {
                        x.Id,
                        x.PermissionId,
                        x.IsActive
                    })
                    .ToArray()
            });
        }

        private static string UserVersion(
            User user,
            List<UserPermission> grants,
            Catalog catalog)
        {
            return Stamp(new
            {
                user.Id,
                user.FullName,
                user.Email,
                user.Role,
                user.CustomRoleId,
                user.IsActive,

                Grants = grants
                    .OrderBy(x => x.Id)
                    .Select(x => new
                    {
                        x.Id,
                        x.PermissionId,
                        x.PermissionGroupId,
                        x.IsAllowed,
                        x.IsActive
                    }).ToArray(),

                Groups = catalog.Groups
                    .OrderBy(x => x.Id)
                    .Select(x => new
                    {
                        x.Id,
                        x.Name,
                        x.DefaultRoleId,
                        x.CustomRoleBaseId,
                        x.IsActive
                    }).ToArray(),

                Maps = catalog.Maps
                    .OrderBy(x => x.Id)
                    .Select(x => new
                    {
                        x.Id,
                        x.PermissionGroupId,
                        x.PermissionId,
                        x.IsActive
                    }).ToArray(),

                Permissions = catalog.Permissions
                    .OrderBy(x => x.Id)
                    .Select(x => new
                    {
                        x.Id,
                        x.Name,
                        x.IsActive
                    }).ToArray()
            });
        }
    }
}