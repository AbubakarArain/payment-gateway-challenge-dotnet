using System.Text.Json;
using PaymentGateway.Api.Models.BankSimulator;

namespace PaymentGateway.Api.Services;

/// <summary>
/// Responsible for communicating with the acquiring bank simulator.
/// Sends payment requests to the bank and returns the bank's response.
/// If the bank is unavailable or returns an error, null is returned and the payment is treated as Declined.
/// Never logs or exposes the full card number - only the last four digits are used in logs for security.
/// </summary>
public class BankClient : IBankClient
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<BankClient> _logger;

    public BankClient(HttpClient httpClient, ILogger<BankClient> logger)
    {
        _httpClient = httpClient;
        _logger = logger;
    }

    public async Task<BankPaymentResponse?> ProcessPaymentAsync(BankPaymentRequest request)
    {
        try
        {
            var lastFourDigits = request.CardNumber.Substring(request.CardNumber.Length - 4);
            _logger.LogInformation("Sending payment request to bank for card ending {LastFour}", lastFourDigits);

            var payload = new
            {
                card_number = request.CardNumber,
                expiry_date = request.ExpiryDate,
                currency = request.Currency,
                amount = request.Amount,
                cvv = request.Cvv
            };

            // Make request to the bank simulator 
            var response = await _httpClient.PostAsync(
                "/payments",
                new StringContent(
                    JsonSerializer.Serialize(payload),
                    System.Text.Encoding.UTF8,
                    "application/json"
                )
            );
            
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("Bank returned non-success status code {StatusCode}", response.StatusCode);
                return null;
            }

            var result = await response.Content.ReadFromJsonAsync<BankPaymentResponse>(new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
            });
            
            _logger.LogInformation("Bank response received: Authorized={Authorized}", result?.Authorized);

            return result;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error communicating with bank simulator");
            return null;
        }
    }
}