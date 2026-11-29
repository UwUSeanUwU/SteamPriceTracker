using SteamPriceTracker.Models;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SteamPriceTracker.Services {
    public class SteamStoreService {
        private readonly HttpClient _httpClient;
        public SteamStoreService(HttpClient httpClient) {
            _httpClient = httpClient;
        }
        public async Task<TrackedGame?> FetchGameDetailsAsync(int appId, string countryCode = "ph") {
            var builder = new UriBuilder("https", "store.steampowered.com") {
                Path = "/api/appdetails",
                Query = $"appids={appId}&cc={countryCode}"
            };

            using var request = new HttpRequestMessage(HttpMethod.Get, builder.Uri);
            request.Headers.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64)");

            using var httpResponse = await _httpClient.SendAsync(request);
            if (!httpResponse.IsSuccessStatusCode) {
                return null;
            }

            var response = await httpResponse.Content.ReadAsStringAsync();

            using var doc = JsonDocument.Parse(response);
            var root = doc.RootElement;

            if (!root.TryGetProperty(appId.ToString(), out var appNode) ||
                !appNode.GetProperty("success").GetBoolean()) {
                return null;
            }

            var data = appNode.GetProperty("data");
            var name = data.GetProperty("name").GetString() ?? $"App {appId}";

            if (!data.TryGetProperty("price_overview", out var priceNode)) {
                return new TrackedGame {
                    AppId = appId,
                    Name = name,
                    InitialPrice = 0,
                    FinalPrice = 0,
                    DiscountPercent = 0,
                    Currency = "FREE",
                    LastChecked = DateTime.Now
                };
            }

            return new TrackedGame {
                AppId = appId,
                Name = name,
                Currency = priceNode.GetProperty("currency").GetString() ?? "PHP",
                InitialPrice = priceNode.GetProperty("initial").GetDecimal() / 100m,
                FinalPrice = priceNode.GetProperty("final").GetDecimal() / 100m,
                DiscountPercent = priceNode.GetProperty("discount_percent").GetInt32(),
                LastChecked = DateTime.Now
            };
        }

        public async Task<List<int>> FetchSpecialAppIdsAsync(string? searchTerm = null, string? genreTagId = null, string countryCode = "ph") {
            var queryParams = new List<string>
            {
        "query",
        "specials=1",
        "ignore_preferences=1",
        "start=0",
        "count=100",
        $"cc={countryCode}"
    };

            if (!string.IsNullOrWhiteSpace(searchTerm)) {
                queryParams.Add($"term={Uri.EscapeDataString(searchTerm.Trim())}");
            }

            if (!string.IsNullOrWhiteSpace(genreTagId)) {
                queryParams.Add($"tags={Uri.EscapeDataString(genreTagId.Trim())}");
            }

            var builder = new UriBuilder("https", "store.steampowered.com") {
                Path = "/search/results/",
                Query = string.Join("&", queryParams)
            };

            using var request = new HttpRequestMessage(HttpMethod.Get, builder.Uri);
            request.Headers.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64)");

            using var httpResponse = await _httpClient.SendAsync(request);
            if (!httpResponse.IsSuccessStatusCode)
                return new List<int>();

            var rawResponse = await httpResponse.Content.ReadAsStringAsync();

            // Handles both raw HTML (starts with '<') and JSON-escaped HTML (has \"data-ds-appid\")
            var unescaped = rawResponse.Replace("\\\"", "\"");

            var appIds = new HashSet<int>();
            var matches = Regex.Matches(unescaped, @"data-ds-appid=""([\d,]+)""");

            foreach (Match match in matches) {
                foreach (Group group in match.Groups.Cast<Group>().Skip(1)) {
                    foreach (var rawId in group.Value.Split(',', StringSplitOptions.RemoveEmptyEntries)) {
                        if (int.TryParse(rawId.Trim(), out int id)) {
                            appIds.Add(id);
                        }
                    }
                }
            }

            return appIds.ToList();
        }

        public async Task<CatalogGame?> FetchCatalogGameAsync(int appId, string countryCode = "ph") {
            var builder = new UriBuilder("https", "store.steampowered.com") {
                Path = "/api/appdetails",
                Query = $"appids={appId}&cc={countryCode}"
            };

            using var request = new HttpRequestMessage(HttpMethod.Get, builder.Uri);
            request.Headers.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64)");

            using var httpResponse = await _httpClient.SendAsync(request);
            if (!httpResponse.IsSuccessStatusCode)
                return null;

            var json = await httpResponse.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(json);

            if (!doc.RootElement.TryGetProperty(appId.ToString(), out var appNode) ||
                !appNode.GetProperty("success").GetBoolean()) {
                return null;
            }

            var data = appNode.GetProperty("data");

            if (!data.TryGetProperty("price_overview", out var priceNode)) {
                return null; // Skip free/unpriced items for the deals catalog
            }

            // Extract Developers
            var developers = data.TryGetProperty("developers", out var devArray)
                ? string.Join(", ", devArray.EnumerateArray().Select(d => d.GetString()))
                : "Unknown";

            // Extract Publishers
            var publishers = data.TryGetProperty("publishers", out var pubArray)
                ? string.Join(", ", pubArray.EnumerateArray().Select(p => p.GetString()))
                : "Unknown";

            // Extract Genres
            var genres = data.TryGetProperty("genres", out var genreArray)
                ? string.Join(", ", genreArray.EnumerateArray().Select(g => g.GetProperty("description").GetString()))
                : "Uncategorized";

            return new CatalogGame {
                AppId = appId,
                Name = data.GetProperty("name").GetString() ?? $"App {appId}",
                HeaderImage = data.TryGetProperty("header_image", out var img) ? img.GetString() ?? "" : "",
                Developers = developers,
                Publishers = publishers,
                Genres = genres,
                Currency = priceNode.GetProperty("currency").GetString() ?? "PHP",
                InitialPrice = priceNode.GetProperty("initial").GetDecimal() / 100m,
                FinalPrice = priceNode.GetProperty("final").GetDecimal() / 100m,
                DiscountPercent = priceNode.GetProperty("discount_percent").GetInt32(),
                LastUpdated = DateTime.Now
            };
        }
    }
}
