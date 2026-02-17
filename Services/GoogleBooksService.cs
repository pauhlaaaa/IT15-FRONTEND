using System.Text.Json;
using BookEase.Models;

namespace BookEase.Services
{
    public interface IGoogleBooksService
    {
        Task<List<GoogleBookResult>> SearchBooksAsync(string query, int maxResults = 20);
    }

    public class GoogleBooksService : IGoogleBooksService
    {
        private readonly HttpClient _httpClient;
        private readonly ILogger<GoogleBooksService> _logger;
        private const string BaseUrl = "https://www.googleapis.com/books/v1/volumes";

        public GoogleBooksService(HttpClient httpClient, ILogger<GoogleBooksService> logger)
        {
            _httpClient = httpClient;
            _logger = logger;
        }

        public async Task<List<GoogleBookResult>> SearchBooksAsync(string query, int maxResults = 20)
        {
            if (string.IsNullOrWhiteSpace(query))
                return new List<GoogleBookResult>();

            try
            {
                var encodedQuery = Uri.EscapeDataString(query);
                var url = $"{BaseUrl}?q={encodedQuery}&maxResults={maxResults}&printType=books";

                _logger.LogInformation("Searching Google Books API: {Query}", query);

                var response = await _httpClient.GetAsync(url);
                response.EnsureSuccessStatusCode();

                var json = await response.Content.ReadAsStringAsync();

                var apiResponse = JsonSerializer.Deserialize<GoogleBooksApiResponse>(json, new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                });

                if (apiResponse?.Items == null || apiResponse.Items.Count == 0)
                {
                    _logger.LogInformation("No results found for query: {Query}", query);
                    return new List<GoogleBookResult>();
                }

                var books = apiResponse.Items
                    .Where(item => item.VolumeInfo != null)
                    .Select(item => MapToGoogleBookResult(item))
                    .ToList();

                _logger.LogInformation("Found {Count} books for query: {Query}", books.Count, query);
                return books;
            }
            catch (HttpRequestException ex)
            {
                _logger.LogError(ex, "HTTP error calling Google Books API for query: {Query}", query);
                return new List<GoogleBookResult>();
            }
            catch (JsonException ex)
            {
                _logger.LogError(ex, "JSON deserialization error for query: {Query}", query);
                return new List<GoogleBookResult>();
            }
        }

        private static GoogleBookResult MapToGoogleBookResult(GoogleBooksApiItem item)
        {
            var vol = item.VolumeInfo!;

            // Safely handle nullable imageLinks -- prefer thumbnail, fallback to smallThumbnail
            var thumbnailUrl = vol.ImageLinks?.Thumbnail
                            ?? vol.ImageLinks?.SmallThumbnail
                            ?? string.Empty;

            // Convert HTTP to HTTPS for image URLs
            if (thumbnailUrl.StartsWith("http://"))
                thumbnailUrl = "https://" + thumbnailUrl[7..];

            return new GoogleBookResult
            {
                Id = item.Id,
                Title = vol.Title ?? "Untitled",
                Authors = vol.Authors ?? new List<string>(),
                Description = TruncateDescription(vol.Description, 200),
                ThumbnailUrl = thumbnailUrl,
                PublishedDate = vol.PublishedDate ?? "Unknown",
                Category = vol.Categories?.FirstOrDefault() ?? "General",
                Publisher = vol.Publisher ?? "Unknown Publisher",
                PageCount = vol.PageCount,
                InfoLink = vol.InfoLink ?? string.Empty
            };
        }

        private static string TruncateDescription(string? description, int maxLength)
        {
            if (string.IsNullOrEmpty(description))
                return "No description available.";

            if (description.Length <= maxLength)
                return description;

            return description[..maxLength].TrimEnd() + "...";
        }
    }
}
