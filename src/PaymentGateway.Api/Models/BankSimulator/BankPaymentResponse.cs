namespace PaymentGateway.Api.Models.BankSimulator;

public class BankPaymentResponse
{
    public bool Authorized { get; set; }
    public string AuthorizationCode { get; set; } = string.Empty;
}