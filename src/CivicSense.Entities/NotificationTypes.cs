namespace CivicSense.Entities
{
    // Types used by the issue verification steps.
    public static class NotificationTypes
    {
        public const string IssueStatus = "IssueStatus";

        // To the reporter: please check the finished work.
        public const string VerifyCompletion = "VerifyCompletion";

        // To administrators: the reporter said "not complete".
        public const string CompletionDisputed =
            "CompletionDisputed";

        // To the resident: no provider is available yet.
        public const string WaitingForProvider =
            "PrivateServiceWaiting";

        // To administrators: a waiting request can now be assigned.
        public const string ProviderNowAvailable =
            "ProviderNowAvailable";
    }
}
