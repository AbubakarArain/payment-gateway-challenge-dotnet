using PaymentGateway.Api.Models.BankSimulator;

namespace PaymentGateway.Api.Services;

public interface IBankClient
{
    Task<BankPaymentResponse?> ProcessPaymentAsync(BankPaymentRequest request);
}