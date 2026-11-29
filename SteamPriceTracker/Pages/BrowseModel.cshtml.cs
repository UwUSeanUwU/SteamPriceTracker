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
        public List<string> AvailableGenres { get; set; } = new();

        [BindProperty(SupportsGet = true)]
        public string? SearchName { get; set; }

        [BindProperty(SupportsGet = true)]
        public string? SearchStudio { get; set; }

        [BindProperty(SupportsGet = true)]
        public string? SelectedGenre { get; set; }

        [BindProperty(SupportsGet = true)]
        public int MinDiscount { get; set; } = 30; // Default: "Significant discount" >= 30%

        public async Task OnGetAsync() {
            // Build distinct genre dropdown list from cached games
            var allGenresRaw = await _db.CatalogGames.Select(g => g.Genres).ToListAsync();
            AvailableGenres = allGenresRaw
                .SelectMany(g => g.Split(',', StringSplitOptions.RemoveEmptyEntries))
                .Select(g => g.Trim())
                .Distinct()
                .OrderBy(g => g)
                .ToList();

            // Start query filtered by minimum discount
            var query = _db.CatalogGames
                .Where(g => g.DiscountPercent >= MinDiscount)
                .AsQueryable();

            // Filter by Game Name
            if (!string.IsNullOrWhiteSpace(SearchName)) {
                var term = SearchName.Trim().ToLower();
                query = query.Where(g => g.Name.ToLower().Contains(term));
            }

            // Filter by Publisher OR Developer
            if (!string.IsNullOrWhiteSpace(SearchStudio)) {
                var studio = SearchStudio.Trim().ToLower();
                query = query.Where(g =>
                    g.Developers.ToLower().Contains(studio) ||
                    g.Publishers.ToLower().Contains(studio));
            }

            // Filter by Genre
            if (!string.IsNullOrWhiteSpace(SelectedGenre)) {
                query = query.Where(g => g.Genres.Contains(SelectedGenre));
            }

            Games = await query
                .OrderByDescending(g => g.DiscountPercent).ToListAsync();
        }

        // Syncs current Steam specials into your local catalog
        public async Task<IActionResult> OnPostSyncDealsAsync() {
            var specialIds = await _steamService.FetchSpecialAppIdsAsync();

            foreach (var appId in specialIds) {
                var details = await _steamService.FetchCatalogGameAsync(appId);
                if (details == null)
                    continue;

                var existing = await _db.CatalogGames.FirstOrDefaultAsync(g => g.AppId == appId);
                if (existing == null) {
                    _db.CatalogGames.Add(details);
                }
                else {
                    existing.InitialPrice = details.InitialPrice;
                    existing.FinalPrice = details.FinalPrice;
                    existing.DiscountPercent = details.DiscountPercent;
                    existing.Developers = details.Developers;
                    existing.Publishers = details.Publishers;
                    existing.Genres = details.Genres;
                    existing.LastUpdated = DateTime.Now;
                }

                await Task.Delay(300); // Respect Steam API rate limits
            }

            await _db.SaveChangesAsync();
            return RedirectToPage();
        }

        // Lets you add a deal directly to your main Tracked Games list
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
                }
            }
            return RedirectToPage("/Index");
        }
    }
}
