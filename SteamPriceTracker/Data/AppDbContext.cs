using Microsoft.EntityFrameworkCore;
using SteamPriceTracker.Models;
namespace SteamPriceTracker.Data {
    public class AppDbContext : DbContext {
        public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }
        public DbSet<TrackedGame> TrackedGames => Set<TrackedGame>();
    }
}
