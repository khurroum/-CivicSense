
using CivicSense.DataAccess.Interface;
using CivicSense.Entities;
using Microsoft.EntityFrameworkCore;

namespace CivicSense.DataAccess.Implementation
{
    public class IssueWorkflowQueryRepository
        : IIssueWorkflowQueryRepository
    {
        private readonly ApplicationDbContext _context;

        public IssueWorkflowQueryRepository(
            ApplicationDbContext context)
        {
            _context = context;
        }

        // ==========================================
        // ADMIN REVIEW QUEUE
        // ==========================================
        public Task<List<Issue>> GetAdminQueueAsync()
        {
            return _context.Issues
                .AsNoTracking()
                .AsSplitQuery()
                .Include(x => x.Reporter)
                .Include(x => x.Category)
                .Include(x => x.Assignments
                    .Where(a => a.IsActive))
                    .ThenInclude(a => a.Staff)
                .Where(x =>
                    !x.IsArchived &&
                    x.IssueType ==
                        IssueTypeLookup.PublicCivic &&

                    // Approval is mandatory.
                    x.ModerationStatus ==
                        IssueModerationStatusLookup.Approved &&

                    (
                        x.Status == IssueStatusLookup.Reported ||
                        x.Status == IssueStatusLookup.UnderReview ||
                        x.Status ==
                            IssueStatusLookup.NeedsInformation ||
                        x.Status == IssueStatusLookup.Reopened
                    ))
                .OrderBy(x => x.CreatedAt)
                .ToListAsync();
        }

        // ==========================================
        // STAFF ASSIGNMENTS
        // ==========================================
        public Task<List<IssueAssignment>>
            GetActiveAssignmentsForStaffAsync(int staffId)
        {
            return _context.IssueAssignments
                .AsNoTracking()
                .AsSplitQuery()
                .Include(x => x.Issue)
                    .ThenInclude(x => x.Category)
                .Include(x => x.Issue)
                    .ThenInclude(x => x.Reporter)
                .Where(x =>
                    x.StaffId == staffId &&
                    x.IsActive &&
                    !x.Issue.IsArchived &&
                    x.Issue.IssueType ==
                        IssueTypeLookup.PublicCivic &&
                    x.Issue.ModerationStatus ==
                        IssueModerationStatusLookup.Approved)
                .OrderByDescending(x => x.AssignedAt)
                .ToListAsync();
        }

        // ==========================================
        // STAFF SELECTION
        // ==========================================
        public Task<List<User>> GetActiveStaffAsync()
        {
            return _context.Users
                .AsNoTracking()
                .Where(x =>
                    x.IsActive &&
                    x.Role == UserRoleLookup.Staff)
                .OrderBy(x => x.FullName)
                .ToListAsync();
        }

        // ==========================================
        // ISSUE WORKFLOW HISTORY
        // ==========================================
        public Task<List<IssueStatusHistory>>
            GetHistoryByIssueAsync(int issueId)
        {
            return _context.IssueStatusHistories
                .AsNoTracking()
                .Include(x => x.ChangedBy)
                .Where(x => x.IssueId == issueId)
                .OrderBy(x => x.ChangedAt)
                .ThenBy(x => x.Id)
                .ToListAsync();
        }
    }
}
