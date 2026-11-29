using SteamPriceTracker.Models;
using System.Text.Json;

namespace SteamPriceTracker.Services {
    public class SteamStoreService {
        private readonly HttpClient _httpClient;
        public SteamStoreService(HttpClient httpClient) {
            _httpClient = httpClient;
        }
        public async Task<TrackedGame?> FetchGameDetailsAsync(int appId, string countryCode = "ph") {
            var url = $"https://steampowered.com{appId}&cc={countryCode}";
            var response = await _httpClient.GetStringAsync(url);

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
