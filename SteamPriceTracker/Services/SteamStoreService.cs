using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Caching.Memory;
using SteamPriceTracker.Models;

namespace SteamPriceTracker.Services;

public class SteamStoreService {
    private readonly HttpClient _httpClient;
    private readonly IMemoryCache _cache;
    private const string SteamHost = "store.steampowered.com";
    public SteamStoreService(HttpClient httpClient, IMemoryCache cache) {
        _httpClient = httpClient;
        _cache = cache;
    }

    public async Task<Dictionary<string, string>> FetchAllCommunityTagsAsync() {
        const string cacheKey = "SteamAllCommunityTags";

        if (_cache.TryGetValue(cacheKey, out Dictionary<string, string>? cachedTags) && cachedTags != null) {
            return cachedTags;
        }

        var builder = new UriBuilder("https", SteamHost) {
            Path = "/tagdata/populartags/english"
        };

        using var request = new HttpRequestMessage(HttpMethod.Get, builder.Uri);
        request.Headers.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64)");

        using var httpResponse = await _httpClient.SendAsync(request);
        if (!httpResponse.IsSuccessStatusCode) {
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        var json = await httpResponse.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(json);

        var tags = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var item in doc.RootElement.EnumerateArray()) {
            if (item.TryGetProperty("name", out var nameProp) &&
                item.TryGetProperty("tagid", out var idProp)) {
                var name = nameProp.GetString();
                var id = idProp.GetInt32().ToString();

                if (!string.IsNullOrWhiteSpace(name) && !tags.ContainsKey(name)) {
                    tags[name] = id;
                }
            }
        }

        var sortedTags = tags
            .OrderBy(kvp => kvp.Key)
            .ToDictionary(kvp => kvp.Key, kvp => kvp.Value, StringComparer.OrdinalIgnoreCase);

        _cache.Set(cacheKey, sortedTags, TimeSpan.FromHours(24));
        return sortedTags;
    }

    public async Task<List<int>> FetchSpecialAppIdsAsync(
        string? searchTerm = null,
        List<string>? tagIds = null,
        int minDiscount = 1,
        int maxPagesToScan = 5,
        string countryCode = "ph") {

        var appIds = new List<int>();
        var seenIds = new HashSet<int>();
        int steamOffset = 0;
        const int steamBatchSize = 100;

        for (int page = 0; page < maxPagesToScan; page++) {
            var queryParams = new List<string>
            {
            "query",
            "specials=1",
            "ignore_preferences=1",
            $"start={steamOffset}",
            $"count={steamBatchSize}",
            $"cc={countryCode}"
        };

            if (!string.IsNullOrWhiteSpace(searchTerm)) {
                queryParams.Add($"term={Uri.EscapeDataString(searchTerm.Trim())}");
            }

            if (tagIds != null && tagIds.Any()) {
                queryParams.Add($"tags={string.Join(",", tagIds.Distinct())}");
            }

            var builder = new UriBuilder("https", SteamHost) {
                Path = "/search/results/",
                Query = string.Join("&", queryParams)
            };

            using var request = new HttpRequestMessage(HttpMethod.Get, builder.Uri);
            request.Headers.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64)");

            using var httpResponse = await _httpClient.SendAsync(request);
            if (!httpResponse.IsSuccessStatusCode)
                break;

            var rawResponse = await httpResponse.Content.ReadAsStringAsync();
            var unescaped = rawResponse.Replace("\\\"", "\"");

            var rowMatches = Regex.Matches(unescaped, @"<a\b[^>]*data-ds-appid=""([\d,]+)""[^>]*>[\s\S]*?</a>");
            if (rowMatches.Count == 0)
                break;

            foreach (Match row in rowMatches) {
                var rowHtml = row.Value;

                int rowDiscount = 0;
                var discountAttr = Regex.Match(rowHtml, @"data-discount=""(\d+)""");
                if (discountAttr.Success) {
                    foreach (Group g in discountAttr.Groups.Cast<Group>().Skip(1)) {
                        int.TryParse(g.Value, out rowDiscount);
                    }
                }
                else {
                    var discountText = Regex.Match(rowHtml, @"-(\d+)%");
                    if (discountText.Success) {
                        foreach (Group g in discountText.Groups.Cast<Group>().Skip(1)) {
                            int.TryParse(g.Value, out rowDiscount);
                        }
                    }
                }

                if (rowDiscount < minDiscount)
                    continue;

                var idAttr = Regex.Match(rowHtml, @"data-ds-appid=""([\d,]+)""");
                if (idAttr.Success) {
                    foreach (Group group in idAttr.Groups.Cast<Group>().Skip(1)) {
                        foreach (var rawId in group.Value.Split(',', StringSplitOptions.RemoveEmptyEntries)) {
                            if (int.TryParse(rawId.Trim(), out int id) && seenIds.Add(id)) {
                                appIds.Add(id);
                            }
                        }
                    }
                }
            }

            steamOffset += steamBatchSize;
            //await Task.Delay(150);
        }

        return appIds;
    }

    public async Task<CatalogGame?> FetchCatalogGameAsync(int appId, string countryCode = "ph") {
        var builder = new UriBuilder("https", SteamHost) {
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
            return null;
        }

        var developers = data.TryGetProperty("developers", out var devArray)
            ? string.Join(", ", devArray.EnumerateArray().Select(d => d.GetString()))
            : "Unknown";

        var publishers = data.TryGetProperty("publishers", out var pubArray)
            ? string.Join(", ", pubArray.EnumerateArray().Select(p => p.GetString()))
            : "Unknown";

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

    public async Task<TrackedGame?> FetchGameDetailsAsync(int appId, string countryCode = "ph") {
        var catalog = await FetchCatalogGameAsync(appId, countryCode);
        if (catalog == null)
            return null;

        return new TrackedGame {
            AppId = catalog.AppId,
            Name = catalog.Name,
            InitialPrice = catalog.InitialPrice,
            FinalPrice = catalog.FinalPrice,
            DiscountPercent = catalog.DiscountPercent,
            Currency = catalog.Currency,
            LastChecked = DateTime.Now
        };
    }
}
