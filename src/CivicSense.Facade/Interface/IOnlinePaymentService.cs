using CivicSense.Facade.DTOs;

namespace CivicSense.Facade.Interface
{
    public interface IOnlinePaymentService
    {
        Task<string> StartAsync(
            int serviceRequestId,
            int actorId,
            string returnUrl,
            string? notifyUrl);

        // Asks SSLCommerz about the transaction and saves its answer.
        Task<OnlinePaymentResultDto?> ConfirmAsync(
            string? transactionId, string? validationId);

        // Asks again about a payment that is still open.
        Task<OnlinePaymentResultDto?> CheckRequestAsync(
            int serviceRequestId);
    }
}
