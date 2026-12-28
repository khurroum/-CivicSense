
using System.ComponentModel.DataAnnotations;
using CivicSense.DataAccess;
using CivicSense.DataAccess.Interface;
using CivicSense.Entities;
using CivicSense.Facade.DTOs;
using CivicSense.Facade.Interface;
using Microsoft.EntityFrameworkCore;

namespace CivicSense.Facade.Implementation
{
    public class IssueService : IIssueService
    {
        private readonly IIssueRepository _issues;
        private readonly IUserRepository _users;
        private readonly ICategoryRepository _categories;
        private readonly IIssueAssignmentRepository _assignments;
        private readonly IIssueStatusHistoryRepository _history;
        private readonly ApplicationDbContext _context;

        public IssueService(
            IIssueRepository issues,
            IUserRepository users,
            ICategoryRepository categories,
            IIssueAssignmentRepository assignments,
            IIssueStatusHistoryRepository history,
            ApplicationDbContext context)
        {
            _issues = issues;
            _users = users;
            _categories = categories;
            _assignments = assignments;
            _history = history;
            _context = context;
        }

        // ==========================================
        // CREATE ISSUE
        // ==========================================
        public async Task<IssueDto> CreateAsync(
            IssueCreateDto dto,
            int actorId)
        {
            var user = await FacadeValidation
                .GetActiveUserAsync(_users, actorId);

            if (user.Role != UserRoleLookup.Resident)
            {
                throw new UnauthorizedAccessException(
                    "Only residents can submit issues.");
            }

            FacadeValidation.Validate(dto);

            ValidateIssueInput(
                dto.Title,
                dto.Description,
                dto.Address,
                dto.Latitude,
                dto.Longitude);

            if (dto.IssueType != IssueTypeLookup.PublicCivic &&
                dto.IssueType != IssueTypeLookup.PersonalPrivate)
            {
                throw new ValidationException(
                    "Invalid issue type.");
            }

            await ValidateCategoryAsync(dto.CategoryId);

            // CIVICSENSE_PRIVATE_TYPE_VALIDATE
            string? requestedPrivateType = null;
            bool privateTypeWasCustom = false;

            if (dto.IssueType == IssueTypeLookup.PersonalPrivate)
            {
                var resolvedType =
                    PrivateServiceTypeCatalog.Resolve(
                        dto.RequestedServiceType,
                        dto.CustomServiceType);

                requestedPrivateType = resolvedType.Name;
                privateTypeWasCustom = resolvedType.IsCustom;

                if (!privateTypeWasCustom &&
                    !PrivateServiceTypeCatalog.IsStandard(
                        requestedPrivateType) &&
                    !await _context.ServiceProviders
                        .AsNoTracking()
                        .AnyAsync(p =>
                            p.IsActive &&
                            p.ServiceType == requestedPrivateType))
                {
                    throw new ValidationException(
                        "Select a valid service category " +
                        "or use Other to specify a new type.");
                }
            }

            var now = DateTime.UtcNow;

            var issue = new Issue
            {
                ReporterId = user.Id,
                CategoryId = dto.CategoryId,
                Title = dto.Title.Trim(),
                Description = dto.Description.Trim(),
                Address = dto.Address.Trim(),
                Latitude = dto.Latitude,
                Longitude = dto.Longitude,
                IssueType = dto.IssueType,
                Status = IssueStatusLookup.Reported,
                Priority = IssuePriorityLookup.Medium,

                // A new public report must be approved
                // before entering the review queue.
                ModerationStatus =
                    IssueModerationStatusLookup.Pending,

                ModerationReason = null,
                ModeratedById = null,
                ModeratedAt = null,

                IsArchived = false,
                CreatedAt = now
            };

            await using var transaction =
                await _context.Database.BeginTransactionAsync();

            await _issues.AddAsync(issue);

            await _history.AddAsync(new IssueStatusHistory
            {
                IssueId = issue.Id,
                OldStatus = null,
                NewStatus = IssueStatusLookup.Reported,
                ChangedById = user.Id,
                Note = "Issue reported by resident.",
                ChangedAt = now
            });

            if (issue.IssueType == IssueTypeLookup.PublicCivic)
            {
                _context.Set<IssueModerationAudit>().Add(
                    new IssueModerationAudit
                    {
                        IssueId = issue.Id,
                        OldStatus = null,
                        NewStatus =
                            IssueModerationStatusLookup.Pending,
                        ChangedById = user.Id,
                        Note = "Submission awaiting approval.",
                        ChangedAt = now
                    });

                await _context.SaveChangesAsync();
            }

            // CIVICSENSE_PRIVATE_TYPE_SAVE
            if (dto.IssueType == IssueTypeLookup.PersonalPrivate)
            {
                _context.Set<PrivateServiceNeed>().Add(
                    new PrivateServiceNeed
                    {
                        IssueId = issue.Id,
                        RequestedServiceType =
                            requestedPrivateType!,
                        IsCustomType = privateTypeWasCustom,
                        Status = PrivateServiceNeed.Pending,
                        CreatedAt = now
                    });

                await _context.SaveChangesAsync();
            }

            await transaction.CommitAsync();

            return Map(issue);
        }

        // ==========================================
        // GET MY ISSUES
        // ==========================================
        public async Task<List<IssueDto>> GetMyIssuesAsync(
            int actorId)
        {
            await FacadeValidation.GetActiveUserAsync(
                _users, actorId);

            var issues = await _issues
                .GetByReporterAsync(actorId);

            return issues.Select(Map).ToList();
        }

        // ==========================================
        // GET ISSUE DETAILS
        // ==========================================
        public async Task<IssueDto?> GetByIdAsync(
            int issueId,
            int actorId)
        {
            var user = await FacadeValidation
                .GetActiveUserAsync(_users, actorId);

            var issue = await _issues.GetByIdAsync(issueId);

            if (issue == null || issue.IsArchived)
                return null;

            bool isOwner = issue.ReporterId == user.Id;

            if (isOwner)
            {
                var dto = Map(issue);

                // Only the owner receives the saved
                // workflow rejection explanation.
                if (issue.Status == IssueStatusLookup.Rejected)
                {
                    dto.RejectionReason =
                        await _context.IssueStatusHistories
                            .AsNoTracking()
                            .Where(h =>
                                h.IssueId == issueId &&
                                h.Issue.ReporterId == actorId &&
                                h.NewStatus ==
                                    IssueStatusLookup.Rejected)
                            .OrderByDescending(h => h.ChangedAt)
                            .ThenByDescending(h => h.Id)
                            .Select(h => h.Note)
                            .FirstOrDefaultAsync();
                }

                return dto;
            }

            if (issue.IssueType ==
                IssueTypeLookup.PersonalPrivate)
            {
                throw new UnauthorizedAccessException(
                    "Private issues cannot be viewed by other users.");
            }

            // Admin may inspect public civic submissions,
            // including those awaiting approval.
            if (user.Role == UserRoleLookup.Admin)
                return Map(issue);

            // Assigned Staff may view approved civic issues.
            if (user.Role == UserRoleLookup.Staff &&
                issue.ModerationStatus ==
                    IssueModerationStatusLookup.Approved)
            {
                var assignment = await _assignments
                    .GetActiveByIssueAsync(issueId);

                if (assignment?.StaffId == user.Id)
                    return Map(issue);
            }

            throw new UnauthorizedAccessException(
                "You cannot access this issue.");
        }

        // ==========================================
        // UPDATE / RESUBMIT ISSUE
        // ==========================================
        public Task<bool> UpdateAsync(
            int issueId,
            IssueUpdateDto dto,
            int actorId)
        {
            return UpdateCoreAsync(
                issueId, dto, actorId, null, null);
        }

        // Updates the issue, evidence metadata and
        // moderation history in one database transaction.
        // Physical files are handled separately.
        public Task<bool> UpdateWithEvidenceAsync(
            int issueId,
            IssueUpdateDto dto,
            int actorId,
            IReadOnlyCollection<int> withdrawEvidenceIds,
            IReadOnlyCollection<IssueImage> newEvidence)
        {
            ArgumentNullException.ThrowIfNull(withdrawEvidenceIds);
            ArgumentNullException.ThrowIfNull(newEvidence);

            return UpdateCoreAsync(
                issueId,
                dto,
                actorId,
                withdrawEvidenceIds,
                newEvidence);
        }

        private async Task<bool> UpdateCoreAsync(
            int issueId,
            IssueUpdateDto dto,
            int actorId,
            IReadOnlyCollection<int>? withdrawEvidenceIds,
            IReadOnlyCollection<IssueImage>? newEvidence)
        {
            var user = await FacadeValidation
                .GetActiveUserAsync(_users, actorId);

            if (user.Role != UserRoleLookup.Resident)
            {
                throw new UnauthorizedAccessException(
                    "Only residents can edit their issues.");
            }

            FacadeValidation.Validate(dto);

            ValidateIssueInput(
                dto.Title,
                dto.Description,
                dto.Address,
                dto.Latitude,
                dto.Longitude);

            if (dto.RowVersion == null ||
                dto.RowVersion.Length != 8)
            {
                throw new ValidationException(
                    "Invalid issue version. Reload the issue.");
            }

            var issue = await _issues.GetByIdAsync(issueId);

            if (issue == null || issue.IsArchived)
                return false;

            if (issue.ReporterId != user.Id)
            {
                throw new UnauthorizedAccessException(
                    "Only the reporter can edit this issue.");
            }

            // Editing is allowed before normal work begins.
            if (issue.Status != IssueStatusLookup.Reported &&
                issue.Status != IssueStatusLookup.NeedsInformation)
            {
                throw new ValidationException(
                    "This issue cannot be edited in its current status.");
            }

            if (issue.RowVersion == null ||
                !issue.RowVersion.SequenceEqual(dto.RowVersion))
            {
                throw new DbUpdateConcurrencyException(
                    "Another user modified this issue. " +
                    "Reload the latest version.");
            }

            await ValidateCategoryAsync(dto.CategoryId);

            var entry = _context.Entry(issue);

            if (entry.State == EntityState.Detached)
            {
                _context.Issues.Attach(issue);
            }

            _context.Entry(issue)
                .Property(x => x.RowVersion)
                .OriginalValue = dto.RowVersion.ToArray();

            var now = DateTime.UtcNow;

            byte previousStatus = issue.Status;
            byte previousModeration = issue.ModerationStatus;

            bool publicIssue =
                issue.IssueType == IssueTypeLookup.PublicCivic;

            await using var transaction =
                await _context.Database.BeginTransactionAsync();

            // Update only Resident-editable fields.
            issue.Title = dto.Title.Trim();
            issue.Description = dto.Description.Trim();
            issue.Address = dto.Address.Trim();
            issue.CategoryId = dto.CategoryId;
            issue.Latitude = dto.Latitude;
            issue.Longitude = dto.Longitude;
            issue.UpdatedAt = now;

            if (publicIssue)
            {
                issue.ModerationStatus =
                    IssueModerationStatusLookup.Pending;

                issue.ModerationReason = null;
                issue.ModeratedById = null;
                issue.ModeratedAt = null;

                if (previousStatus ==
                    IssueStatusLookup.NeedsInformation)
                {
                    issue.Status =
                        IssueStatusLookup.Reported;
                }

                if (previousModeration !=
                    IssueModerationStatusLookup.Pending)
                {
                    _context.Set<IssueModerationAudit>().Add(
                        new IssueModerationAudit
                        {
                            IssueId = issue.Id,
                            OldStatus = previousModeration,
                            NewStatus =
                                IssueModerationStatusLookup.Pending,
                            ChangedById = user.Id,
                            Note = "Issue edited and resubmitted.",
                            ChangedAt = now
                        });
                }

                if (previousStatus != issue.Status)
                {
                    _context.IssueStatusHistories.Add(
                        new IssueStatusHistory
                        {
                            IssueId = issue.Id,
                            OldStatus = previousStatus,
                            NewStatus = issue.Status,
                            ChangedById = user.Id,
                            Note = "Issue updated and resubmitted.",
                            ChangedAt = now
                        });
                }
            }

            if (withdrawEvidenceIds != null &&
                newEvidence != null)
            {
                var removeIds = withdrawEvidenceIds
                    .Distinct()
                    .ToList();

                var current = await _context.IssueImages
                    .Where(x =>
                        x.IssueId == issueId &&
                        x.IsCurrent &&
                        !x.IsWithdrawn)
                    .ToListAsync();

                if (removeIds.Any(id =>
                    !current.Any(x => x.Id == id)))
                {
                    throw new ValidationException(
                        "A selected picture is no longer part of the report.");
                }

                if (current.Count - removeIds.Count +
                    newEvidence.Count > 5)
                {
                    throw new ValidationException(
                        "The report cannot have more than five active pictures.");
                }

                if (newEvidence.Any(x =>
                    x.IssueId != issueId ||
                    x.UploadedById != user.Id ||
                    !x.IsCurrent ||
                    x.IsWithdrawn))
                {
                    throw new ValidationException(
                        "The new evidence metadata is invalid.");
                }

                int nextRevision =
                    (await _context.IssueImages
                        .Where(x => x.IssueId == issueId)
                        .MaxAsync(x => (int?)x.RevisionNumber) ?? 0) + 1;

                foreach (var image in current.Where(x =>
                    removeIds.Contains(x.Id)))
                {
                    image.IsCurrent = false;
                    image.IsWithdrawn = true;
                    image.WithdrawnAt = now;
                    image.WithdrawnById = user.Id;
                }

                foreach (var image in newEvidence)
                {
                    image.RevisionNumber = nextRevision;
                    _context.IssueImages.Add(image);
                }
            }

            // The repository update retains the SQL Server
            // RowVersion concurrency check.
            await _issues.UpdateAsync(issue);

            // Save moderation and evidence metadata
            // before committing the same transaction.
            await _context.SaveChangesAsync();

            await transaction.CommitAsync();

            return true;
        }

        // ==========================================
        // ARCHIVE ISSUE
        // ==========================================
        public async Task<bool> ArchiveAsync(
            int issueId,
            int actorId)
        {
            var user = await FacadeValidation
                .GetActiveUserAsync(_users, actorId);

            if (user.Role != UserRoleLookup.Resident)
            {
                throw new UnauthorizedAccessException(
                    "Only residents can archive their issues.");
            }

            var issue = await _issues.GetByIdAsync(issueId);

            if (issue == null || issue.IsArchived)
                return false;

            if (issue.ReporterId != user.Id)
            {
                throw new UnauthorizedAccessException(
                    "Only the reporter can archive this issue.");
            }

            bool workflowCompleted =
                issue.Status == IssueStatusLookup.Resolved ||
                issue.Status == IssueStatusLookup.Rejected;

            bool submissionRejected =
                issue.IssueType ==
                    IssueTypeLookup.PublicCivic &&
                issue.ModerationStatus ==
                    IssueModerationStatusLookup.Rejected;

            if (!workflowCompleted && !submissionRejected)
            {
                throw new ValidationException(
                    "Only completed or rejected reports can be archived.");
            }

            // An open "not complete" report must be decided first.
            bool waitingForAdmin =
                issue.Status == IssueStatusLookup.Resolved &&
                await _context.IssueVerifications.AnyAsync(v =>
                    v.IssueId == issueId &&
                    !v.IsComplete &&
                    v.AdminDecision == null);

            if (waitingForAdmin)
            {
                throw new ValidationException(
                    "An administrator is checking this issue. " +
                    "You can archive it after the decision.");
            }

            issue.IsArchived = true;
            issue.UpdatedAt = DateTime.UtcNow;

            await _issues.UpdateAsync(issue);

            return true;
        }

        // ==========================================
        // VALIDATION
        // ==========================================
        private async Task ValidateCategoryAsync(int categoryId)
        {
            var category = await _categories
                .GetByIdAsync(categoryId);

            if (category == null || !category.IsActive)
            {
                throw new ValidationException(
                    "Please select an active issue category.");
            }
        }

        private static void ValidateIssueInput(
            string title,
            string description,
            string address,
            decimal? latitude,
            decimal? longitude)
        {
            if (string.IsNullOrWhiteSpace(title) ||
                title.Trim().Length < 5)
            {
                throw new ValidationException(
                    "Issue title must have at least 5 characters.");
            }

            if (string.IsNullOrWhiteSpace(description) ||
                description.Trim().Length < 10)
            {
                throw new ValidationException(
                    "Description must have at least 10 characters.");
            }

            if (string.IsNullOrWhiteSpace(address))
            {
                throw new ValidationException(
                    "Address is required.");
            }

            if (latitude.HasValue != longitude.HasValue)
            {
                throw new ValidationException(
                    "Latitude and longitude must both be supplied.");
            }

            if (latitude.HasValue &&
                (latitude.Value < -90 || latitude.Value > 90))
            {
                throw new ValidationException(
                    "Invalid latitude.");
            }

            if (longitude.HasValue &&
                (longitude.Value < -180 || longitude.Value > 180))
            {
                throw new ValidationException(
                    "Invalid longitude.");
            }
        }

        // ==========================================
        // ENTITY TO DTO
        // ==========================================
        private static IssueDto Map(Issue issue)
        {
            return new IssueDto
            {
                Id = issue.Id,
                ReporterId = issue.ReporterId,
                CategoryId = issue.CategoryId,
                Title = issue.Title,
                Description = issue.Description,
                Address = issue.Address,
                Latitude = issue.Latitude,
                Longitude = issue.Longitude,
                IssueType = issue.IssueType,
                Status = issue.Status,
                Priority = issue.Priority,
                CreatedAt = issue.CreatedAt,
                RowVersion = issue.RowVersion?.ToArray()
                    ?? Array.Empty<byte>()
            };
        }
    }
}
