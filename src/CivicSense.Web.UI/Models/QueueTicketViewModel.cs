using CivicSense.Entities;
using CivicSense.Facade.DTOs;

namespace CivicSense.Web.UI.Models
{
    // The ticket at the top of an issue: a serial number, or a note
    // that the issue still waits for somebody to do the work.
    public sealed class QueueTicketViewModel
    {
        public QueuePlaceDto? Place { get; private set; }

        // Shown on the ticket when there is no serial number yet.
        public string StubText { get; private set; } = string.Empty;

        public string Title { get; private set; } = string.Empty;
        public string Text { get; private set; } = string.Empty;
        public string? Note { get; private set; }

        // Private issue: null when there is nothing to wait for.
        public static QueueTicketViewModel? ForPrivate(
            PrivateServiceNeed? need,
            QueuePlaceDto? place,
            string? providerName,
            bool isOwner)
        {
            if (need == null)
                return null;

            if (need.Status == PrivateServiceNeed.WaitingForProvider)
            {
                return new QueueTicketViewModel
                {
                    StubText = "Pending",
                    Title = isOwner
                        ? "Pending, we will notify you later"
                        : "Pending, the resident will be notified later",
                    Text = "No provider for " +
                        need.RequestedServiceType +
                        " is available right now.",
                    Note = isOwner
                        ? "Your request stays open. You get a notification and a serial number as soon as a provider is assigned."
                        : "The request stays open until an administrator assigns a provider."
                };
            }

            if (need.Status == PrivateServiceNeed.Pending)
            {
                return new QueueTicketViewModel
                {
                    StubText = "In review",
                    Title = "Waiting for an administrator",
                    Text = "An administrator is choosing a provider for " +
                        need.RequestedServiceType + ".",
                    Note = "The serial number appears here after a provider is assigned."
                };
            }

            return place == null
                ? null
                : ForPlace(place, providerName ?? "The provider", isOwner);
        }

        public static QueueTicketViewModel? ForRequest(
            QueuePlaceDto? place,
            string providerName,
            bool isCustomer)
        {
            return place == null
                ? null
                : ForPlace(
                    place,
                    isCustomer ? providerName : "Your business",
                    isCustomer);
        }

        public static QueueTicketViewModel? ForPublic(
            QueuePlaceDto? place,
            bool isOwner)
        {
            return place == null
                ? null
                : ForPlace(place, "The staff member", isOwner);
        }

        private static QueueTicketViewModel ForPlace(
            QueuePlaceDto place, string worker, bool isOwner)
        {
            string whose = isOwner ? "yours" : "this one";

            return new QueueTicketViewModel
            {
                Place = place,

                Title = place.Started
                    ? "Work has started"
                    : place.Ahead == 0
                        ? isOwner ? "You are next" : "This job is next"
                        : place.Ahead == 1
                            ? $"1 job is ahead of {whose}"
                            : $"{place.Ahead} jobs are ahead of {whose}",

                Text = place.Started
                    ? $"{worker} is working on it now."
                    : $"{worker} has {place.Total} open " +
                      (place.Total == 1 ? "job." : "jobs."),

                Note = place.Started
                    ? null
                    : "The serial number changes when a job is finished " +
                      "or when another job is started first."
            };
        }
    }
}
