using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using BookEase.Models;

namespace BookEase.Services
{
    public class PayMongoService
    {
        private readonly HttpClient _httpClient;
        private readonly string _secretKey;
        private readonly string _baseUrl;
        private readonly ILogger<PayMongoService> _logger;

        public PayMongoService(HttpClient httpClient, IConfiguration configuration, ILogger<PayMongoService> logger)
        {
            _httpClient = httpClient;
            _secretKey = configuration["PayMongo:SecretKey"] ?? throw new ArgumentNullException("PayMongo:SecretKey is not configured");
            _baseUrl = configuration["PayMongo:BaseUrl"] ?? "https://api.paymongo.com/v1";
            _logger = logger;

            // Set Basic auth header using the secret key
            var authBytes = Encoding.ASCII.GetBytes($"{_secretKey}:");
            _httpClient.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Basic", Convert.ToBase64String(authBytes));
        }

        /// <summary>
        /// Creates a PayMongo Checkout Session and returns the checkout URL for redirect.
        /// </summary>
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
                    amount = (int)(item.Price * 100), // PayMongo expects amount in centavos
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
                            payment_method_types = new[]
                            {
                                "card",
                                "gcash",
                                "grab_pay",
                                "paymaya"
                            },
                            success_url = successUrl,
                            cancel_url = cancelUrl,
                            description = description ?? "BookEase Order",
                            send_email_receipt = true
                        }
                    }
                };

                var jsonPayload = JsonSerializer.Serialize(payload);
                var content = new StringContent(jsonPayload, Encoding.UTF8, "application/json");

                _logger.LogInformation("Creating PayMongo checkout session...");

                var response = await _httpClient.PostAsync($"{_baseUrl}/checkout_sessions", content);
                var responseBody = await response.Content.ReadAsStringAsync();

                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogError("PayMongo API error: {StatusCode} - {Body}", response.StatusCode, responseBody);
                    return null;
                }

                // Parse the response to get the checkout_url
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

        /// <summary>
        /// Retrieves a checkout session by ID to check payment status.
        /// </summary>
        public async Task<JsonDocument?> RetrieveCheckoutSessionAsync(string checkoutSessionId)
        {
            try
            {
                var response = await _httpClient.GetAsync($"{_baseUrl}/checkout_sessions/{checkoutSessionId}");
                var responseBody = await response.Content.ReadAsStringAsync();

                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogError("PayMongo API error retrieving session: {StatusCode} - {Body}", response.StatusCode, responseBody);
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
    }
}
