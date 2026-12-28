using CivicSense.Facade.DTOs;

namespace CivicSense.Web.UI.Models
{
    public sealed class WorkRecordsViewModel
    {
        public const int PageSize = 25;

        public bool Providers { get; init; }
        public bool CanSeeProviders { get; init; }

        // Everybody, with the jobs of the chosen period.
        public List<WorkPersonDto> People { get; init; } = new();

        // Filters
        public string? Period { get; init; }
        public WorkPersonDto? Person { get; init; }
        public string? Search { get; init; }
        public WorkResult? Result { get; init; }

        // The job list, newest first, before the result filter.
        public List<WorkJobDto> Found { get; init; } = new();

        public List<WorkJobDto> Jobs { get; init; } = new();
        public int Page { get; init; }

        public int JobCount => Result == null
            ? Found.Count : Found.Count(x => x.Result == Result);

        public int PageCount =>
            Math.Max(1, (JobCount + PageSize - 1) / PageSize);

        public string Who => Providers ? "providers" : "staff";

        // "Rakib was given the most work, 8 jobs. ..."
        public string? Summary
        {
            get
            {
                var active = People.Where(x => x.IsActive).ToList();

                if (active.Count < 2)
                    return null;

                int most = active.Max(x => x.Jobs.Count);
                int least = active.Min(x => x.Jobs.Count);

                if (most == least)
                {
                    return most == 0 ? null
                        : $"Everyone was given the same amount of work, {CountText(most)} each.";
                }

                return Names(active, most) + $" given the most work, {CountText(most)}. " +
                       Names(active, least) + $" given the least, {CountText(least)}.";
            }
        }

        private string Names(List<WorkPersonDto> active, int count)
        {
            var names = active
                .Where(x => x.Jobs.Count == count)
                .Select(x => x.Name).ToList();

            return names.Count switch
            {
                1 => names[0] + " was",
                2 => $"{names[0]} and {names[1]} were each",
                _ => $"{names.Count} {(Providers ? "providers" : "staff members")} were each"
            };
        }

        private static string CountText(int count) =>
            count == 0 ? "no jobs" : count == 1 ? "1 job" : $"{count} jobs";

        // How long the work took, or null.
        public static string? Duration(WorkJobDto job)
        {
            if (job.FinishedAt == null || job.FinishedAt < job.GivenAt)
                return null;

            var time = job.FinishedAt.Value - job.GivenAt;

            if (time.TotalHours < 1) return "in under an hour";
            if (time.TotalDays < 1)
                return (int)time.TotalHours == 1
                    ? "in 1 hour" : $"in {(int)time.TotalHours} hours";

            return (int)time.TotalDays == 1
                ? "in 1 day" : $"in {(int)time.TotalDays} days";
        }
    }
}
