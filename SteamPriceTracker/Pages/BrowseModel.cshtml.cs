using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using SteamPriceTracker.Data;
using SteamPriceTracker.Models;
using SteamPriceTracker.Services;

namespace SteamPriceTracker.Pages;

public class BrowseModel : PageModel {
    private readonly AppDbContext _db;
    private readonly SteamStoreService _steamService;
    private const int PageSize = 24;

    public BrowseModel(AppDbContext db, SteamStoreService steamService) {
        _db = db;
        _steamService = steamService;
    }

    public List<CatalogGame> Games { get; set; } = new();
    public Dictionary<string, string> CommunityTags { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public Dictionary<string, string> SteamGenres { get; } = new(StringComparer.OrdinalIgnoreCase){
        { "Action", "19" },
        { "Adventure", "21" },
        { "Casual", "597" },
        { "Early Access", "493" },
        { "Free To Play", "113" },
        { "Gore", "4345" },
        { "Indie", "492" },
        { "Massively Multiplayer", "128" },
        { "Nudity", "6650" },
        { "Racing", "699" },
        { "RPG", "122" },
        { "Sexual Content", "12095" },
        { "Simulation", "599" },
        { "Sports", "701" },
        { "Strategy", "9" },
        { "Violent", "4667" }
    };

    [BindProperty(SupportsGet = true)]
    public string? SearchName { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? SearchStudio { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? SelectedGenre { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? SelectedTags { get; set; } // Supports multiple tags, e.g., "Open World, Co-op"

    [BindProperty(SupportsGet = true)]
    public int MinDiscount { get; set; } = 30;

    [BindProperty(SupportsGet = true)]
    public int CurrentPage { get; set; } = 1;

    public bool HasNextPage { get; set; }
    public bool HasPreviousPage => CurrentPage > 1;

    [TempData]
    public string? StatusMessage { get; set; }

    public async Task OnGetAsync() {
        if (CurrentPage < 1)
            CurrentPage = 1;


        // 1. Load all 400+ official Steam community tags (cached in memory for 24h)
        CommunityTags = await _steamService.FetchAllCommunityTagsAsync();

        // 2. Build search term and resolve all selected Genre + Community Tag IDs
        var searchTerm = string.Join(" ", new[] { SearchName, SearchStudio }
            .Where(s => !string.IsNullOrWhiteSpace(s)));

        var resolvedTagIds = new List<string>();
        var matchedTagNames = new List<string>();

        if (!string.IsNullOrWhiteSpace(SelectedGenre) && SteamGenres.TryGetValue(SelectedGenre.Trim(), out var genreId)) {
            resolvedTagIds.Add(genreId);
            matchedTagNames.Add(SelectedGenre.Trim());
        }

        if (!string.IsNullOrWhiteSpace(SelectedTags)) {
            var tagInputs = SelectedTags.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            foreach (var tagName in tagInputs) {
                if (CommunityTags.TryGetValue(tagName, out var tagId)) {
                    resolvedTagIds.Add(tagId);
                    matchedTagNames.Add(tagName);
                }
            }
        }

        // 3. Query Steam's Search API for the current page offset
        int pagesNeeded = Math.Max(3, (CurrentPage * PageSize / 20) + 2);
        var allMatchingIds = await _steamService.FetchSpecialAppIdsAsync(
            searchTerm: searchTerm,
            tagIds: resolvedTagIds,
            minDiscount: MinDiscount,
            maxPagesToScan: pagesNeeded
        );

        int skipCount = (CurrentPage - 1) * PageSize;
        var pageIds = allMatchingIds
            .Skip(skipCount)
            .Take(PageSize)
            .ToList();

        HasNextPage = allMatchingIds.Count > skipCount + PageSize;

        // 4. Fetch & cache game details for the AppIDs on this page
        var existingGames = await _db.CatalogGames.ToDictionaryAsync(g => g.AppId);
        int newlyFetched = 0;

        foreach (var appId in pageIds) {
            if (!existingGames.TryGetValue(appId, out var existing) ||
                existing.LastUpdated < DateTime.Now.AddHours(-2)) {
                var details = await _steamService.FetchCatalogGameAsync(appId);
                if (details == null)
                    continue;

                if (existing == null) {
                    _db.CatalogGames.Add(details);
                    existingGames[appId] = details;
                    newlyFetched++;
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

                await Task.Delay(200);
            }
        }

        await _db.SaveChangesAsync();

        // 5. Filter cached results strictly to this page's dataset and user criteria
        var query = _db.CatalogGames
            .Where(g => pageIds.Contains(g.AppId) && g.DiscountPercent >= MinDiscount)
            .AsQueryable();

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

        Games = await query
            .OrderByDescending(g => g.DiscountPercent)
            .ToListAsync();

        var tagSummary = matchedTagNames.Any() ? string.Join(", ", matchedTagNames) : "All";
        StatusMessage = $"Page {CurrentPage} | Tags: [{tagSummary}] | Steam returned {pageIds.Count} deals ({newlyFetched} newly cached).";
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
        return RedirectToPage("/BrowseModel", new { SearchName, SearchStudio, SelectedGenre, SelectedTags, MinDiscount, CurrentPage });
    }
}
