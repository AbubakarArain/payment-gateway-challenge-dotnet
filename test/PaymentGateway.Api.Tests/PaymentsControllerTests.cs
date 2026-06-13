using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PaymentGateway.Api.Models;
using PaymentGateway.Api.Models.BankSimulator;
using PaymentGateway.Api.Models.Requests;
using PaymentGateway.Api.Models.Responses;
using PaymentGateway.Api.Services;

namespace PaymentGateway.Api.Tests;

public class PaymentsControllerTests
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        Converters = { new JsonStringEnumConverter() },
        PropertyNameCaseInsensitive = true
    };

    // setup mock for the bank client
    private HttpClient CreateClient(IBankClient? bankClient = null, PaymentsRepository? repository = null)
    {
        var factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.ConfigureServices(services =>
                {
                    services.RemoveAll<IBankClient>();
                    services.AddSingleton(bankClient ?? DefaultBankClientMock().Object);

                    if (repository != null)
                    {
                        services.RemoveAll<PaymentsRepository>();
                        services.AddSingleton(repository);
                    }
                });
            });

        return factory.CreateClient();
    }

    // Default mock - override per test as needed
    private static Mock<IBankClient> DefaultBankClientMock()
    {
        var mock = new Mock<IBankClient>();
        mock.Setup(b => b.ProcessPaymentAsync(It.IsAny<BankPaymentRequest>()))
            .ReturnsAsync(new BankPaymentResponse { Authorized = true, AuthorizationCode = Guid.NewGuid().ToString() });
        return mock;
    }

    // Shared request object - override per test as needed
    private PostPaymentRequest ValidRequest() => new PostPaymentRequest
    {
        CardNumber = "2222405343248877",
        ExpiryMonth = 4,
        ExpiryYear = 2030,
        Currency = "GBP",
        Amount = 100,
        Cvv = "123"
    };

    [Fact]
    public async Task RetrievesAPaymentSuccessfully()
    {
        var payment = new PostPaymentResponse
        {
            Id = Guid.NewGuid(),
            ExpiryYear = 2030,
            ExpiryMonth = 4,
            Amount = 100,
            CardNumberLastFour = "8877",
            Currency = "GBP"
        };
        var repository = new PaymentsRepository();
        repository.Add(payment);
        var client = CreateClient(repository: repository);

        var response = await client.GetAsync($"/api/Payments/{payment.Id}");
        var paymentResponse = await response.Content.ReadFromJsonAsync<GetPaymentResponse>(JsonOptions);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(paymentResponse);
    }

    [Fact]
    public async Task Returns404IfPaymentNotFound()
    {
        var client = CreateClient();

        var response = await client.GetAsync($"/api/Payments/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    // REQUIREMENT: Merchant receives Authorized when the bank approves.
    // Also checks only the last four digits of the card are returned.
    [Fact]
    public async Task ProcessPayment_ValidRequest_ReturnsAuthorized()
    {
        var bankMock = new Mock<IBankClient>();
        bankMock.Setup(b => b.ProcessPaymentAsync(It.IsAny<BankPaymentRequest>()))
            .ReturnsAsync(new BankPaymentResponse { Authorized = true, AuthorizationCode = "auth-123" });

        var client = CreateClient(bankMock.Object);

        var response = await client.PostAsJsonAsync("/api/payments", ValidRequest());
        var payment = await response.Content.ReadFromJsonAsync<PostPaymentResponse>(JsonOptions);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(payment);
        Assert.Equal(PaymentStatus.Authorized, payment.Status);
        Assert.Equal("8877", payment.CardNumberLastFour);
    }

    // REQUIREMENT: Merchant receives Declined when the bank rejects the payment.
    // Request was valid so we still return 200.
    [Fact]
    public async Task ProcessPayment_BankDeclines_ReturnsDeclined()
    {
        var bankMock = new Mock<IBankClient>();
        bankMock.Setup(b => b.ProcessPaymentAsync(It.IsAny<BankPaymentRequest>()))
            .ReturnsAsync(new BankPaymentResponse { Authorized = false });

        var client = CreateClient(bankMock.Object);

        var response = await client.PostAsJsonAsync("/api/payments", ValidRequest());
        var payment = await response.Content.ReadFromJsonAsync<PostPaymentResponse>(JsonOptions);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(PaymentStatus.Declined, payment!.Status);
    }

    // REQUIREMENT: Rejected - card number must be 14-19 numeric characters.
    [Fact]
    public async Task ProcessPayment_InvalidCardNumber_ReturnsRejected()
    {
        var client = CreateClient();
        var request = ValidRequest();
        request.CardNumber = "123"; // too short

        var response = await client.PostAsJsonAsync("/api/payments", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    // REQUIREMENT: Rejected - expiry month + year must be in the future.
    [Fact]
    public async Task ProcessPayment_ExpiredCard_ReturnsRejected()
    {
        var client = CreateClient();
        var request = ValidRequest();
        request.ExpiryYear = 2020;

        var response = await client.PostAsJsonAsync("/api/payments", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    // REQUIREMENT: Rejected - currency must be 3 chars and one of USD, EUR, GBP.
    [Fact]
    public async Task ProcessPayment_InvalidCurrency_ReturnsRejected()
    {
        var client = CreateClient();
        var request = ValidRequest();
        request.Currency = "ABC";

        var response = await client.PostAsJsonAsync("/api/payments", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    // REQUIREMENT: Rejected - CVV must be 3-4 numeric characters.
    [Fact]
    public async Task ProcessPayment_InvalidCvv_ReturnsRejected()
    {
        var client = CreateClient();
        var request = ValidRequest();
        request.Cvv = "AB";

        var response = await client.PostAsJsonAsync("/api/payments", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    // REQUIREMENT: Full round trip - POST a payment then GET it back by id.
    [Fact]
    public async Task GetPayment_AfterProcessing_ReturnsCorrectDetails()
    {
        var bankMock = new Mock<IBankClient>();
        bankMock.Setup(b => b.ProcessPaymentAsync(It.IsAny<BankPaymentRequest>()))
            .ReturnsAsync(new BankPaymentResponse { Authorized = true, AuthorizationCode = "auth-123" });

        var client = CreateClient(bankMock.Object);

        var postResponse = await client.PostAsJsonAsync("/api/payments", ValidRequest());
        var payment = await postResponse.Content.ReadFromJsonAsync<PostPaymentResponse>(JsonOptions);

        var getResponse = await client.GetAsync($"/api/payments/{payment!.Id}");
        var retrieved = await getResponse.Content.ReadFromJsonAsync<GetPaymentResponse>(JsonOptions);

        Assert.Equal(HttpStatusCode.OK, getResponse.StatusCode);
        Assert.NotNull(retrieved);
        Assert.Equal(payment.Id, retrieved.Id);
        Assert.Equal(PaymentStatus.Authorized, retrieved.Status);
    }

    // REQUIREMENT: If the bank is unreachable (e.g. 503), treat as Declined rather than 500.
    [Fact]
    public async Task ProcessPayment_BankUnavailable_ReturnsDeclined()
    {
        var bankMock = new Mock<IBankClient>();
        bankMock.Setup(b => b.ProcessPaymentAsync(It.IsAny<BankPaymentRequest>()))
            .ReturnsAsync((BankPaymentResponse?)null);

        var client = CreateClient(bankMock.Object);

        var response = await client.PostAsJsonAsync("/api/payments", ValidRequest());
        var payment = await response.Content.ReadFromJsonAsync<PostPaymentResponse>(JsonOptions);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(PaymentStatus.Declined, payment!.Status);
    }
}