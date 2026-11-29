using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using SteamPriceTracker.Data;
using SteamPriceTracker.Models;
using SteamPriceTracker.Services;

namespace SteamPriceTracker.Pages {
    public class BrowseModel : PageModel {
        private readonly AppDbContext _db;
        private readonly SteamStoreService _steamService;

        public BrowseModel(AppDbContext db, SteamStoreService steamService) {
            _db = db;
            _steamService = steamService;
        }

        public List<CatalogGame> Games { get; set; } = new();
        public Dictionary<string, string> SteamGenres { get; } = new()
{
        { "Action", "19" },
        { "Adventure", "21" },
        { "RPG", "122" },
        { "Strategy", "9" },
        { "Simulation", "599" },
        { "Indie", "492" },
        { "Casual", "597" },
        { "Sports", "701" },
        { "Racing", "699" },
        { "Horror", "1667" },
        { "Open World", "1695" },
        { "Co-op", "1685" }
    };

        [BindProperty(SupportsGet = true)]
        public string? SearchName { get; set; }

        [BindProperty(SupportsGet = true)]
        public string? SearchStudio { get; set; }

        [BindProperty(SupportsGet = true)]
        public string? SelectedGenre { get; set; }

        [BindProperty(SupportsGet = true)]
        public int MinDiscount { get; set; } = 30;

        [TempData]
        public string? StatusMessage { get; set; }

        public async Task OnGetAsync() {
            // Combine Game Name and Developer/Publisher for Steam's search query
            var searchTerm = string.Join(" ", new[] { SearchName, SearchStudio }
                .Where(s => !string.IsNullOrWhiteSpace(s)));

            // Look up the Steam Tag ID if a genre was selected
            string? tagId = null;
            if (!string.IsNullOrWhiteSpace(SelectedGenre) && SteamGenres.TryGetValue(SelectedGenre, out var mappedId)) {
                tagId = mappedId;
            }

            // Fetch a fresh matching dataset from Steam API
            var liveIds = await _steamService.FetchSpecialAppIdsAsync(searchTerm, tagId);
            StatusMessage = $"Steam API Search -> Term: '{searchTerm}', Tag: '{tagId ?? "None"}' | Returned {liveIds.Count} matching deals.";

            var existingGames = await _db.CatalogGames.ToDictionaryAsync(g => g.AppId);

            foreach (var appId in liveIds) {
                // Fetch fresh details if not in DB or older than 2 hours
                if (!existingGames.TryGetValue(appId, out var existing) ||
                    existing.LastUpdated < DateTime.Now.AddHours(-2)) {
                    var details = await _steamService.FetchCatalogGameAsync(appId);
                    if (details == null)
                        continue;

                    if (existing == null) {
                        _db.CatalogGames.Add(details);
                        existingGames[appId] = details;
                    }
                    else {
                        existing.Name = details.Name;
                        existing.HeaderImage = details.HeaderImage;
                        existing.InitialPrice = details.InitialPrice;
                        existing.FinalPrice = details.FinalPrice;
                        existing.DiscountPercent = details.DiscountPercent;
                        existing.Developers = details.Developers;
                        existing.Publishers = details.Publishers;
                        existing.Genres = details.Genres;
                        existing.LastUpdated = DateTime.Now;
                    }
                }
            }

            await _db.SaveChangesAsync();

            // Filter the resulting dataset strictly by all user criteria
            var query = _db.CatalogGames
                .Where(g => g.DiscountPercent >= MinDiscount)
                .AsQueryable();

            // If Steam returned specific AppIDs for this search, restrict results to those matches
            if (liveIds.Any()) {
                query = query.Where(g => liveIds.Contains(g.AppId));
            }

            if (!string.IsNullOrWhiteSpace(SearchName)) {
                var term = SearchName.Trim().ToLower();
                query = query.Where(g => g.Name.ToLower().Contains(term));
            }

            if (!string.IsNullOrWhiteSpace(SearchStudio)) {
                var studio = SearchStudio.Trim().ToLower();
                query = query.Where(g =>
                    g.Developers.ToLower().Contains(studio) ||
                    g.Publishers.ToLower().Contains(studio));
            }

            if (!string.IsNullOrWhiteSpace(SelectedGenre)) {
                // Match either the Genre text or the live AppIDs returned by Steam for that Tag
                var genreLower = SelectedGenre.ToLower();
                query = query.Where(g => g.Genres.ToLower().Contains(genreLower) || liveIds.Contains(g.AppId));
            }

            Games = await query
                .OrderByDescending(g => g.DiscountPercent)
                .ToListAsync();
        }

        public async Task<IActionResult> OnPostTrackAsync(int appId) {
            var exists = await _db.TrackedGames.AnyAsync(g => g.AppId == appId);
            if (!exists) {
                var catalogItem = await _db.CatalogGames.FirstOrDefaultAsync(g => g.AppId == appId);
                if (catalogItem != null) {
                    _db.TrackedGames.Add(new TrackedGame {
                        AppId = catalogItem.AppId,
                        Name = catalogItem.Name,
                        InitialPrice = catalogItem.InitialPrice,
                        FinalPrice = catalogItem.FinalPrice,
                        DiscountPercent = catalogItem.DiscountPercent,
                        Currency = catalogItem.Currency,
                        LastChecked = DateTime.Now
                    });
                    await _db.SaveChangesAsync();
                    StatusMessage = $"Added '{catalogItem.Name}' to your watchlist!";
                }
            }
            return RedirectToPage("/BrowseModel", new { SearchName, SearchStudio, SelectedGenre, MinDiscount });
        }
    }
}

