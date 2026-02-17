using BookEase.Models;
using BookEase.Services;
using Microsoft.AspNetCore.Mvc;

namespace BookEase.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class PaymentController : ControllerBase
    {
        private readonly IPayMongoService _payMongoService;
        private readonly ILogger<PaymentController> _logger;

        public PaymentController(IPayMongoService payMongoService, ILogger<PaymentController> logger)
        {
            _payMongoService = payMongoService;
            _logger = logger;
        }

        /// <summary>
        /// Creates a PayMongo Checkout Session for GCash, Maya, or Card payment.
        /// Returns the checkout_url for the client to redirect the user.
        /// 
        /// POST /api/payment/checkout
        /// Body: { "amount": 150.00, "description": "Order #123", "customerEmail": "user@example.com" }
        /// </summary>
        [HttpPost("checkout")]
        public async Task<IActionResult> CreateCheckout([FromBody] CheckoutRequest request)
        {
            if (!ModelState.IsValid)
            {
                var errors = ModelState.Values
                    .SelectMany(v => v.Errors)
                    .Select(e => e.ErrorMessage)
                    .ToList();

                return BadRequest(new { success = false, errors });
            }

            _logger.LogInformation(
                "Payment checkout requested — Amount: {Amount} PHP, Email: {Email}, Description: {Description}",
                request.Amount, request.CustomerEmail, request.Description);

            var result = await _payMongoService.CreateCheckoutSessionAsync(request);

            if (!result.Success)
            {
                _logger.LogWarning("Checkout session creation failed: {Error}", result.ErrorMessage);
                return StatusCode(502, new
                {
                    success = false,
                    message = result.ErrorMessage
                });
            }

            return Ok(new
            {
                success = true,
                checkoutUrl = result.CheckoutUrl,
                checkoutSessionId = result.CheckoutSessionId
            });
        }

        /// <summary>
        /// Retrieves the status of an existing checkout session.
        /// 
        /// GET /api/payment/session/{id}
        /// </summary>
        [HttpGet("session/{id}")]
        public async Task<IActionResult> GetSession(string id)
        {
            if (string.IsNullOrWhiteSpace(id))
                return BadRequest(new { success = false, message = "Session ID is required." });

            var doc = await _payMongoService.RetrieveCheckoutSessionAsync(id);

            if (doc == null)
                return NotFound(new { success = false, message = "Checkout session not found or could not be retrieved." });

            var data = doc.RootElement.GetProperty("data");
            var attributes = data.GetProperty("attributes");

            var status = attributes.TryGetProperty("payment_intent", out var pi)
                         && pi.TryGetProperty("attributes", out var piAttr)
                         && piAttr.TryGetProperty("status", out var piStatus)
                ? piStatus.GetString()
                : attributes.TryGetProperty("status", out var sessionStatus)
                    ? sessionStatus.GetString()
                    : "unknown";

            return Ok(new
            {
                success = true,
                sessionId = data.GetProperty("id").GetString(),
                status,
                checkoutUrl = attributes.TryGetProperty("checkout_url", out var url) ? url.GetString() : null
            });
        }
    }
}
