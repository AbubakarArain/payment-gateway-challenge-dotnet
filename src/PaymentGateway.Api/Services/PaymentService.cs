using PaymentGateway.Api.Models;
using PaymentGateway.Api.Models.BankSimulator;
using PaymentGateway.Api.Models.Requests;
using PaymentGateway.Api.Models.Responses;

namespace PaymentGateway.Api.Services;

/// <summary>
/// REQUIREMENT: The payment gateway is responsible for:
/// 1. Validating requests - if invalid, return Rejected without calling the bank
/// 2. Forwarding valid requests to the acquiring bank
/// 3. Returning Authorized or Declined based on the bank's response
/// 4. Storing payments so they can be retrieved later
/// </summary>
public class PaymentService : IPaymentService
{
    private readonly IBankClient _bankClient;
    private readonly PaymentsRepository _repository;
    private readonly ILogger<PaymentService> _logger;

    // REQUIREMENT: Only USD, EUR, GBP are supported.
    private static readonly HashSet<string> SupportedCurrencies = new() { "USD", "EUR", "GBP" };

    public PaymentService(IBankClient bankClient, PaymentsRepository repository, ILogger<PaymentService> logger)
    {
        _bankClient = bankClient;
        _repository = repository;
        _logger = logger;
    }

    public async Task<PostPaymentResponse> ProcessPaymentAsync(PostPaymentRequest request)
    {
        // Get the last 4 numbers from the card
        var cardLastFour = request.CardNumber.Length >= 4
            ? request.CardNumber.Substring(request.CardNumber.Length - 4)
            : request.CardNumber;

        _logger.LogInformation("Processing payment request for card ending {LastFour}", cardLastFour);

        // REQUIREMENT: Rejected - invalid information supplied, bank is never called.
        var validationError = ValidateRequest(request);
        if (validationError != null)
        {
            _logger.LogWarning("Payment rejected due to validation error: {Error}", validationError);
            
            return new PostPaymentResponse
            {
                Id = Guid.NewGuid(),
                Status = PaymentStatus.Rejected
            };
        }

        // REQUIREMENT: Forward valid requests to the acquiring bank.
        // Bank expects snake_case fields and MM/YYYY expiry format.
        var bankRequest = new BankPaymentRequest
        {
            CardNumber = request.CardNumber,
            ExpiryDate = $"{request.ExpiryMonth:D2}/{request.ExpiryYear}",
            Currency = request.Currency,
            Amount = request.Amount,
            Cvv = request.Cvv
        };

        var bankResponse = await _bankClient.ProcessPaymentAsync(bankRequest);

        // REQUIREMENT: Return Authorized or Declined based on the bank's response.
        var payment = new PostPaymentResponse
        {
            Id = Guid.NewGuid(),
            Status = bankResponse?.Authorized == true ? PaymentStatus.Authorized : PaymentStatus.Declined,
            CardNumberLastFour = request.CardNumber.Length >= 4
                ? request.CardNumber.Substring(request.CardNumber.Length - 4)
                : request.CardNumber,
            ExpiryMonth = request.ExpiryMonth,
            ExpiryYear = request.ExpiryYear,
            Currency = request.Currency.ToUpper(),
            Amount = request.Amount
        };

        // REQUIREMENT: Store the payment so it can be retrieved later by id.
        _repository.Add(payment);

        _logger.LogInformation("Payment {PaymentId} processed with status {Status}", payment.Id, payment.Status);

        return payment;
    }

    // REQUIREMENT: A merchant should be able to retrieve details of a previously made payment.
    public GetPaymentResponse? GetPayment(Guid id)
    {
        _logger.LogInformation("Retrieving payment {PaymentId}", id);

        var payment = _repository.Get(id);
        if (payment == null)
        {
            _logger.LogWarning("Payment {PaymentId} not found", id);
            return null;
        }
        
        return new GetPaymentResponse
        {
            Id = payment.Id,
            Status = payment.Status,
            CardNumberLastFour = payment.CardNumberLastFour,
            ExpiryMonth = payment.ExpiryMonth,
            ExpiryYear = payment.ExpiryYear,
            Currency = payment.Currency,
            Amount = payment.Amount
        };
    }
    
    // Validations
    private string? ValidateRequest(PostPaymentRequest request)
    {
        // REQUIREMENT: Card number - required, 14-19 numeric characters
        if (string.IsNullOrEmpty(request.CardNumber) ||
            request.CardNumber.Length < 14 ||
            request.CardNumber.Length > 19 ||
            !request.CardNumber.All(char.IsDigit))
            return "Invalid card number";

        // REQUIREMENT: Expiry month - required, value between 1-12
        if (request.ExpiryMonth < 1 || request.ExpiryMonth > 12)
            return "Invalid expiry month";

        // REQUIREMENT: Expiry year - the combination of month + year must be in the future.
        // AddMonths(1) makes the card valid through the last day of the expiry month
        // e.g. a card expiring 06/2026 is valid until 30/06/2026 not 01/06/2026.
        var expiryDate = new DateTime(request.ExpiryYear, request.ExpiryMonth, 1).AddMonths(1);
        if (expiryDate <= DateTime.UtcNow)
            return "Card has expired";

        // REQUIREMENT: Currency - required, 3 characters, one of USD/EUR/GBP
        if (string.IsNullOrEmpty(request.Currency) ||
            request.Currency.Length != 3 ||
            !SupportedCurrencies.Contains(request.Currency.ToUpper()))
            return "Invalid or unsupported currency";

        // REQUIREMENT: Amount - required, must be a positive integer (minor currency unit)
        if (request.Amount <= 0)
            return "Amount must be greater than zero";

        // REQUIREMENT: CVV - required, 3-4 numeric characters
        if (string.IsNullOrEmpty(request.Cvv) ||
            request.Cvv.Length < 3 ||
            request.Cvv.Length > 4 ||
            !request.Cvv.All(char.IsDigit))
            return "Invalid CVV";

        return null;
    }
}