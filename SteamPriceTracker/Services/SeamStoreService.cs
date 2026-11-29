using SteamPriceTracker.Models;
using System.Text.Json;

namespace SteamPriceTracker.Services {
    public class SteamStoreService {
        private readonly HttpClient _httpClient;
        public SteamStoreService(HttpClient httpClient) {
            _httpClient = httpClient;
        }
        public async Task<TrackedGame?> FetchGameDetailsAsync(int appId, string countryCode = "ph") {
            //var builder = new UriBuilder("https", "://steampowered.com") {
            //    Path = "/api/appdetails",
            //    Query = $"appids={appId}&cc={countryCode}"
            //};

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
    }
}
