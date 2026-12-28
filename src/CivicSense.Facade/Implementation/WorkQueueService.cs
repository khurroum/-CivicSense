using CivicSense.DataAccess;
using CivicSense.Entities;
using CivicSense.Facade.DTOs;
using CivicSense.Facade.Interface;
using Microsoft.EntityFrameworkCore;

namespace CivicSense.Facade.Implementation
{
    // Serial numbers are never saved. They are counted from the open
    // jobs every time, so they move up by themselves when a job is
    // finished, cancelled or given to somebody else.
    public class WorkQueueService : IWorkQueueService
    {
        private readonly ApplicationDbContext _db;

        public WorkQueueService(ApplicationDbContext db)
        {
            _db = db;
        }

        public async Task<List<QueuePlaceDto>> GetProviderQueuesAsync(
            params int[] providerIds)
        {
            var requests = await _db.ServiceRequests
                .AsNoTracking()
                .Where(x =>
                    providerIds.Contains(x.ServiceProviderId) &&
                    (x.Status == ServiceRequestStatusLookup.Pending ||
                     x.Status == ServiceRequestStatusLookup.Accepted ||
                     x.Status == ServiceRequestStatusLookup.InProgress))
                .Select(x => new
                {
                    x.Id,
                    x.ServiceProviderId,
                    x.Status,
                    x.CreatedAt,

                    // A job moved from another provider joins the
                    // queue at the time it was moved.
                    AssignedAt = _db.Set<PrivateServiceNeed>()
                        .Where(n => n.ServiceRequestId == x.Id)
                        .Select(n => n.ReviewedAt)
                        .FirstOrDefault()
                })
                .ToListAsync();

            return Arrange(requests.Select(x => (
                x.ServiceProviderId,
                x.Id,
                x.Status == ServiceRequestStatusLookup.InProgress,
                x.AssignedAt ?? x.CreatedAt)));
        }

        public async Task<List<QueuePlaceDto>> GetStaffQueuesAsync(
            params int[] staffIds)
        {
            var assignments = await _db.IssueAssignments
                .AsNoTracking()
                .Where(x =>
                    staffIds.Contains(x.StaffId) &&
                    x.IsActive &&
                    !x.Issue.IsArchived &&
                    x.Issue.IssueType == IssueTypeLookup.PublicCivic &&
                    x.Issue.ModerationStatus ==
                        IssueModerationStatusLookup.Approved &&
                    (x.Issue.Status == IssueStatusLookup.Assigned ||
                     x.Issue.Status == IssueStatusLookup.InProgress))
                .Select(x => new
                {
                    x.StaffId,
                    x.IssueId,
                    x.Issue.Status,
                    x.AssignedAt
                })
                .ToListAsync();

            return Arrange(assignments.Select(x => (
                x.StaffId,
                x.IssueId,
                x.Status == IssueStatusLookup.InProgress,
                x.AssignedAt)));
        }

        public async Task<Dictionary<int, QueuePlaceDto>>
            GetIssuePlacesAsync(int reporterId)
        {
            var requests = await _db.ServiceRequests
                .AsNoTracking()
                .Where(x =>
                    x.IssueId.HasValue &&
                    x.Issue!.ReporterId == reporterId &&
                    (x.Status == ServiceRequestStatusLookup.Pending ||
                     x.Status == ServiceRequestStatusLookup.Accepted ||
                     x.Status == ServiceRequestStatusLookup.InProgress))
                .Select(x => new
                {
                    x.Id,
                    IssueId = x.IssueId!.Value,
                    x.ServiceProviderId
                })
                .ToListAsync();

            var assignments = await _db.IssueAssignments
                .AsNoTracking()
                .Where(x =>
                    x.IsActive &&
                    x.Issue.ReporterId == reporterId)
                .Select(x => new { x.IssueId, x.StaffId })
                .ToListAsync();

            var places = new Dictionary<int, QueuePlaceDto>();

            var providerQueues = (await GetProviderQueuesAsync(
                    requests.Select(x => x.ServiceProviderId)
                        .Distinct().ToArray()))
                .ToDictionary(x => x.JobId);

            foreach (var request in requests)
            {
                if (providerQueues.TryGetValue(
                    request.Id, out var place))
                {
                    places[request.IssueId] = place;
                }
            }

            var staffQueues = (await GetStaffQueuesAsync(
                    assignments.Select(x => x.StaffId)
                        .Distinct().ToArray()))
                .ToDictionary(x => (x.WorkerId, x.JobId));

            foreach (var assignment in assignments)
            {
                if (staffQueues.TryGetValue(
                    (assignment.StaffId, assignment.IssueId),
                    out var place))
                {
                    places[assignment.IssueId] = place;
                }
            }

            return places;
        }

        // Started work is in front, because the worker chose it.
        // Everything else waits in the order it was assigned.
        public static List<QueuePlaceDto> Arrange(
            IEnumerable<(int WorkerId, int JobId,
                bool Started, DateTime Since)> jobs)
        {
            var places = new List<QueuePlaceDto>();

            foreach (var worker in jobs.GroupBy(x => x.WorkerId))
            {
                var ordered = worker
                    .OrderByDescending(x => x.Started)
                    .ThenBy(x => x.Since)
                    .ThenBy(x => x.JobId)
                    .ToList();

                places.AddRange(ordered.Select((job, index) =>
                    new QueuePlaceDto
                    {
                        WorkerId = job.WorkerId,
                        JobId = job.JobId,
                        Serial = index + 1,
                        Total = ordered.Count,
                        Started = job.Started
                    }));
            }

            return places;
        }
    }
}
