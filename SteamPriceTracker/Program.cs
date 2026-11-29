using Microsoft.EntityFrameworkCore;
using SteamPriceTracker.Data;
using SteamPriceTracker.Services;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddRazorPages(options => {
    options.Conventions.AddPageRoute("/BrowseModel", "");
});
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlite("Data Source=steamtracker.db")
);

builder.Services.AddMemoryCache();
builder.Services.AddHttpClient<SteamStoreService>();

var app = builder.Build();

using (var scope = app.Services.CreateScope()) {
    var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    dbContext.Database.EnsureCreated();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();
app.MapRazorPages();
app.Run();
