using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using BookEase.Models;

namespace BookEase.Services
{
    public interface IPayMongoService
    {
        /// <summary>
        /// Creates a checkout session from a simple CheckoutRequest (amount, description, email).
        /// Returns the PayMongo checkout URL for redirect.
        /// </summary>
        Task<PayMongoCheckoutResult> CreateCheckoutSessionAsync(CheckoutRequest request);

        /// <summary>
        /// Creates a checkout session from a list of cart items (line-item based).
        /// Returns the PayMongo checkout URL for redirect.
        /// </summary>
        Task<string?> CreateCheckoutSessionAsync(
            List<CartItem> cartItems,
            string successUrl,
            string cancelUrl,
            string? description = null);

        /// <summary>
        /// Retrieves a checkout session by ID to check payment status.
        /// </summary>
        Task<JsonDocument?> RetrieveCheckoutSessionAsync(string checkoutSessionId);
    }

    /// <summary>
    /// Represents the result of a PayMongo checkout session creation.
    /// </summary>
    public class PayMongoCheckoutResult
    {
        public bool Success { get; set; }
        public string? CheckoutUrl { get; set; }
        public string? CheckoutSessionId { get; set; }
        public string? ErrorMessage { get; set; }
    }

    public class PayMongoService : IPayMongoService
    {
        private readonly HttpClient _httpClient;
        private readonly string _secretKey;
        private readonly string _baseUrl;
        private readonly string _successUrl;
        private readonly string _cancelUrl;
        private readonly ILogger<PayMongoService> _logger;

        private static readonly JsonSerializerOptions SnakeCaseOptions = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
        };

        public PayMongoService(HttpClient httpClient, IConfiguration configuration, ILogger<PayMongoService> logger)
        {
            _httpClient = httpClient;
            _secretKey = configuration["PayMongo:SecretKey"]
                         ?? throw new ArgumentNullException("PayMongo:SecretKey is not configured");
            _baseUrl = configuration["PayMongo:BaseUrl"] ?? "https://api.paymongo.com/v1";
            _successUrl = configuration["PayMongo:SuccessUrl"] ?? "http://localhost:5240/Cart/CheckoutSuccess";
            _cancelUrl = configuration["PayMongo:CancelUrl"] ?? "http://localhost:5240/Cart/CheckoutCancel";
            _logger = logger;

            var authBytes = Encoding.ASCII.GetBytes($"{_secretKey}:");
            _httpClient.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Basic", Convert.ToBase64String(authBytes));
        }

        /// <inheritdoc />
        public async Task<PayMongoCheckoutResult> CreateCheckoutSessionAsync(CheckoutRequest request)
        {
            try
            {
                // Convert decimal pesos to integer centavos (e.g. 100.50 -> 10050)
                var amountInCents = (int)(request.Amount * 100);

                var payload = new
                {
                    data = new
                    {
                        attributes = new
                        {
                            line_items = new[]
                            {
                                new
                                {
                                    currency = "PHP",
                                    amount = amountInCents,
                                    name = request.Description,
                                    quantity = 1
                                }
                            },
                            payment_method_types = new[] { "card", "gcash", "paymaya" },
                            description = request.Description,
                            send_email_receipt = true,
                            success_url = _successUrl,
                            cancel_url = _cancelUrl,
                            billing = new
                            {
                                email = request.CustomerEmail
                            }
                        }
                    }
                };

                var jsonPayload = JsonSerializer.Serialize(payload, SnakeCaseOptions);
                var content = new StringContent(jsonPayload, Encoding.UTF8, "application/json");

                _logger.LogInformation(
                    "Creating PayMongo checkout session — Amount: {Amount} PHP ({Cents} centavos), Email: {Email}",
                    request.Amount, amountInCents, request.CustomerEmail);

                var response = await _httpClient.PostAsync($"{_baseUrl}/checkout_sessions", content);
                var responseBody = await response.Content.ReadAsStringAsync();

                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogError("PayMongo API error: {StatusCode} — {Body}", response.StatusCode, responseBody);
                    return new PayMongoCheckoutResult
                    {
                        Success = false,
                        ErrorMessage = $"PayMongo returned {(int)response.StatusCode}: {ExtractErrorMessage(responseBody)}"
                    };
                }

                using var doc = JsonDocument.Parse(responseBody);
                var dataElement = doc.RootElement.GetProperty("data");

                var checkoutUrl = dataElement
                    .GetProperty("attributes")
                    .GetProperty("checkout_url")
                    .GetString();

                var sessionId = dataElement.GetProperty("id").GetString();

                _logger.LogInformation(
                    "PayMongo checkout session created. ID: {Id}, URL: {Url}", sessionId, checkoutUrl);

                return new PayMongoCheckoutResult
                {
                    Success = true,
                    CheckoutUrl = checkoutUrl,
                    CheckoutSessionId = sessionId
                };
            }
            catch (HttpRequestException ex)
            {
                _logger.LogError(ex, "HTTP error calling PayMongo API");
                return new PayMongoCheckoutResult
                {
                    Success = false,
                    ErrorMessage = "Unable to reach PayMongo. Please try again later."
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error creating PayMongo checkout session");
                return new PayMongoCheckoutResult
                {
                    Success = false,
                    ErrorMessage = "An unexpected error occurred while creating the payment session."
                };
            }
        }

        /// <inheritdoc />
        public async Task<string?> CreateCheckoutSessionAsync(
            List<CartItem> cartItems,
            string successUrl,
            string cancelUrl,
            string? description = null)
        {
            try
            {
                var lineItems = cartItems.Select(item => new
                {
                    currency = "PHP",
                    amount = (int)(item.Price * 100),
                    name = item.Title,
                    quantity = item.Quantity
                }).ToArray();

                var payload = new
                {
                    data = new
                    {
                        attributes = new
                        {
                            line_items = lineItems,
                            payment_method_types = new[] { "card", "gcash", "grab_pay", "paymaya" },
                            success_url = successUrl,
                            cancel_url = cancelUrl,
                            description = description ?? "BookEase Order",
                            send_email_receipt = true
                        }
                    }
                };

                var jsonPayload = JsonSerializer.Serialize(payload);
                var content = new StringContent(jsonPayload, Encoding.UTF8, "application/json");

                _logger.LogInformation("Creating PayMongo checkout session (cart-based)...");

                var response = await _httpClient.PostAsync($"{_baseUrl}/checkout_sessions", content);
                var responseBody = await response.Content.ReadAsStringAsync();

                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogError("PayMongo API error: {StatusCode} — {Body}", response.StatusCode, responseBody);
                    return null;
                }

                using var doc = JsonDocument.Parse(responseBody);
                var checkoutUrl = doc.RootElement
                    .GetProperty("data")
                    .GetProperty("attributes")
                    .GetProperty("checkout_url")
                    .GetString();

                _logger.LogInformation("PayMongo checkout session created. URL: {Url}", checkoutUrl);
                return checkoutUrl;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to create PayMongo checkout session");
                return null;
            }
        }

        /// <inheritdoc />
        public async Task<JsonDocument?> RetrieveCheckoutSessionAsync(string checkoutSessionId)
        {
            try
            {
                var response = await _httpClient.GetAsync($"{_baseUrl}/checkout_sessions/{checkoutSessionId}");
                var responseBody = await response.Content.ReadAsStringAsync();

                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogError("PayMongo API error retrieving session: {StatusCode} — {Body}",
                        response.StatusCode, responseBody);
                    return null;
                }

                return JsonDocument.Parse(responseBody);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to retrieve PayMongo checkout session {Id}", checkoutSessionId);
                return null;
            }
        }

        /// <summary>
        /// Attempts to extract a human-readable error message from PayMongo's JSON error response.
        /// </summary>
        private static string ExtractErrorMessage(string responseBody)
        {
            try
            {
                using var doc = JsonDocument.Parse(responseBody);
                if (doc.RootElement.TryGetProperty("errors", out var errors) && errors.GetArrayLength() > 0)
                {
                    var first = errors[0];
                    var detail = first.TryGetProperty("detail", out var d) ? d.GetString() : null;
                    var code = first.TryGetProperty("code", out var c) ? c.GetString() : null;
                    return detail ?? code ?? "Unknown error";
                }
            }
            catch { }
            return "Unknown error";
        }
    }
}
