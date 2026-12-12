
using System.Linq;
using System.Threading.Tasks;
using CivicSense.DataAccess;
using CivicSense.Entities;
using Microsoft.EntityFrameworkCore;

namespace CivicSense.Web.UI.Security
{
    public static class ProviderEligibility
    {
        public const string ProviderRoleName =
            "Service Provider";

        // Only verified providers with an active
        // Resident-based Service Provider role qualify.
        public static IQueryable<CivicSense.Entities.ServiceProvider>
            Eligible(ApplicationDbContext db)
        {
            return db.ServiceProviders.Where(p =>
                p.IsActive &&
                p.IsVerified &&
                p.User.IsActive &&
                p.User.Role == UserRoleLookup.Resident &&
                p.User.CustomRoleId.HasValue &&
                db.PermissionGroups.Any(g =>
                    g.Id == p.User.CustomRoleId.Value &&
                    g.IsActive &&
                    g.CustomRoleBaseId ==
                        UserRoleLookup.Resident &&
                    g.Name == ProviderRoleName));
        }

        // Used before approving an application.
        // Approval is not permitted until the
        // correct custom role is assigned.
        public static Task<bool> HasProviderRoleAsync(
            ApplicationDbContext db,
            int userId)
        {
            return db.Users
                .AsNoTracking()
                .AnyAsync(u =>
                    u.Id == userId &&
                    u.IsActive &&
                    u.Role == UserRoleLookup.Resident &&
                    u.CustomRoleId.HasValue &&
                    db.PermissionGroups.Any(g =>
                        g.Id == u.CustomRoleId.Value &&
                        g.IsActive &&
                        g.CustomRoleBaseId ==
                            UserRoleLookup.Resident &&
                        g.Name == ProviderRoleName));
        }

        public static Task<bool> IsEligibleAsync(
            ApplicationDbContext db,
            int userId)
        {
            return Eligible(db)
                .AsNoTracking()
                .AnyAsync(p => p.UserId == userId);
        }

        public static Task<bool> IsEligibleProviderAsync(
            ApplicationDbContext db,
            int providerId)
        {
            return Eligible(db)
                .AsNoTracking()
                .AnyAsync(p => p.Id == providerId);
        }
    }
}
