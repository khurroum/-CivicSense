namespace CivicSense.Facade.DTOs
{
    // Filled from the "SslCommerz" section of the settings.
    public class SslCommerzSettings
    {
        public string StoreId { get; set; } = string.Empty;
        public string StorePassword { get; set; } = string.Empty;

        // true: test payments only. false: real money.
        public bool Sandbox { get; set; } = true;

        // Leave empty to use the official SSLCommerz address.
        public string? BaseUrl { get; set; }

        public bool IsConfigured =>
            !string.IsNullOrWhiteSpace(StoreId) &&
            !string.IsNullOrWhiteSpace(StorePassword);

        public Uri Address => new(
            !string.IsNullOrWhiteSpace(BaseUrl)
                ? BaseUrl
                : Sandbox
                    ? "https://sandbox.sslcommerz.com"
                    : "https://securepay.sslcommerz.com");
    }

    public class SslCommerzOrder
    {
        public string TransactionId { get; set; } = string.Empty;
        public decimal Amount { get; set; }
        public string ProductName { get; set; } = string.Empty;
        public string CustomerName { get; set; } = string.Empty;
        public string CustomerEmail { get; set; } = string.Empty;
        public string? CustomerPhone { get; set; }

        // The browser comes back here after paying,
        // failing or cancelling.
        public string ReturnUrl { get; set; } = string.Empty;

        // SSLCommerz calls this address itself. It must be
        // reachable from the internet, so it is empty on localhost.
        public string? NotifyUrl { get; set; }
    }

    // What SSLCommerz itself says about one transaction.
    public class SslCommerzPayment
    {
        public string Status { get; set; } = string.Empty;
        public string TransactionId { get; set; } = string.Empty;
        public string ValidationId { get; set; } = string.Empty;
        public decimal Amount { get; set; }
        public string Currency { get; set; } = string.Empty;
        public string? BankTransactionId { get; set; }
        public string? CardType { get; set; }
        public bool IsRisky { get; set; }

        public bool IsPaid => Status is "VALID" or "VALIDATED";
    }

    public class SslCommerzException : Exception
    {
        public SslCommerzException(
            string message, Exception? inner = null)
            : base(message, inner)
        {
        }
    }

    public class OnlinePaymentResultDto
    {
        public int ServiceRequestId { get; set; }
        public byte Status { get; set; }
        public string? Note { get; set; }
    }
}
