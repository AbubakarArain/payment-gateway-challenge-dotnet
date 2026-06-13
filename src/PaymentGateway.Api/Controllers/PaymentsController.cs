using Microsoft.AspNetCore.Mvc;
using PaymentGateway.Api.Models;
using PaymentGateway.Api.Models.Requests;
using PaymentGateway.Api.Models.Responses;
using PaymentGateway.Api.Services;

namespace PaymentGateway.Api.Controllers;

[Route("api/[controller]")]
[ApiController]
public class PaymentsController : ControllerBase
{
    private readonly IPaymentService _paymentService;
    private readonly ILogger<PaymentsController> _logger;

    public PaymentsController(IPaymentService paymentService, ILogger<PaymentsController> logger)
    {
        _paymentService = paymentService;
        _logger = logger;
    }
    
    [HttpGet("{id}")]
    public ActionResult<GetPaymentResponse> GetPayment(Guid id)
    {
        _logger.LogInformation("GET /api/payments/{PaymentId} request received", id);

        var response = _paymentService.GetPayment(id);

        if (response == null)
            return NotFound();

        return Ok(response);
    }
    
    [HttpPost]
    public async Task<ActionResult<PostPaymentResponse>> ProcessPayment([FromBody] PostPaymentRequest request)
    {
        _logger.LogInformation("POST /api/payments request received");

        var response = await _paymentService.ProcessPaymentAsync(request);

        // 400 if request data was invalid - we never called the bank
        // 200 for both Authorized and Declined - request was valid, bank made a decision
        if (response.Status == PaymentStatus.Rejected)
            return BadRequest(response);

        return Ok(response);
    }
}