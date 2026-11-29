using Microsoft.EntityFrameworkCore;
using SteamPriceTracker.Models;
namespace SteamPriceTracker.Data {
    public class AppDbContext : DbContext {
        public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }
        public DbSet<TrackedGame> TrackedGames => Set<TrackedGame>();
        public DbSet<CatalogGame> CatalogGames => Set<CatalogGame>();
        protected override void OnModelCreating(ModelBuilder modelBuilder) {
            modelBuilder.Entity<CatalogGame>().HasIndex(g => g.AppId).IsUnique();
            modelBuilder.Entity<TrackedGame>().HasIndex(g => g.AppId).IsUnique();
        }
    }
}
