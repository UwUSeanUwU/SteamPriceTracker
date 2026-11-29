using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using SteamPriceTracker.Data;
using SteamPriceTracker.Models;
using SteamPriceTracker.Services;

namespace SteamPriceTracker.Pages {
    public class IndexModel : PageModel {
        private readonly AppDbContext _db;
        private readonly SteamStoreService _steamService;

        public IndexModel(AppDbContext dbContext, SteamStoreService steamStoreService) {
            _db = dbContext;
            _steamService = steamStoreService;
        }

        public List<TrackedGame> Games { get; set; } = new();

        [BindProperty]
        public int NewAppId { get; set; }

        public string? ErrorMessage { get; set; }
        public async Task OnGetAsync() {
            Games = await _db.TrackedGames.OrderByDescending(g => g.DiscountPercent).ToListAsync();
        }

        public async Task<IActionResult> OnPostAddAsync() {
            if (NewAppId <= 0)
                return RedirectToPage();

            var existing = await _db.TrackedGames.FirstOrDefaultAsync(g => g.AppId == NewAppId);
            if (existing == null) {
                var gameData = await _steamService.FetchGameDetailsAsync(NewAppId);
                if (gameData != null) {
                    _db.TrackedGames.Add(gameData);
                    await _db.SaveChangesAsync();
                }
                else {
                    ErrorMessage = $"Could not find a Steam game with AppID {NewAppId}.";
                    await OnGetAsync();
                    return Page();
                }
            }
            return RedirectToPage();
        }

        public async Task<IActionResult> OnPostRefreshAsync() {
            var allGames = await _db.TrackedGames.ToListAsync();
            foreach (var game in allGames) {
                var updatedGame = await _steamService.FetchGameDetailsAsync(game.AppId);
                if (updatedGame != null) {
                    game.InitialPrice = updatedGame.InitialPrice;
                    game.FinalPrice = updatedGame.FinalPrice;
                    game.DiscountPercent = updatedGame.DiscountPercent;
                    game.LastChecked = DateTime.Now;
                }
                await Task.Delay(300);
            }
            await _db.SaveChangesAsync();
            return RedirectToPage();
        }

        public async Task<IActionResult> OnPostDeleteAsync(int appId) {
            var gameToDelete = await _db.TrackedGames.FindAsync(appId);
            if (gameToDelete != null) {
                _db.TrackedGames.Remove(gameToDelete);
                await _db.SaveChangesAsync();
            }
            return RedirectToPage();
        }
    }
}
