namespace SteamPriceTracker.Models {
    public class CatalogGame {
        public int Id { get; set; }
        public int AppId { get; set; }
        public string Name { get; set; } = string.Empty;
        public string HeaderImage { get; set; } = string.Empty;
        public string Developers { get; set; } = string.Empty;
        public string Publishers { get; set; } = string.Empty;
        public string Genres { get; set; } = string.Empty;
        public decimal InitialPrice { get; set; }
        public decimal FinalPrice { get; set; }
        public int DiscountPercent { get; set; }
        public string Currency { get; set; } = "PHP";
        public DateTime LastUpdated { get; set; }
    }
}
