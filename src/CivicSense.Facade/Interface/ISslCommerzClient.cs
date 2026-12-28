using CivicSense.Facade.DTOs;

namespace CivicSense.Facade.Interface
{
    public interface ISslCommerzClient
    {
        // Returns the address of the SSLCommerz payment page.
        Task<string> StartAsync(SslCommerzOrder order);

        // Null when SSLCommerz does not know the transaction.
        Task<SslCommerzPayment?> FindAsync(
            string transactionId, string? validationId);
    }
}
