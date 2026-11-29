namespace SteamPriceTracker.Models {
    public class TrackedGame {
        public int Id { get; set; }
        public int AppId { get; set; }
        public string Name { get; set; } = string.Empty;
        public decimal InitialPrice { get; set; }
        public decimal FinalPrice { get; set; }
        public int DiscountPercent { get; set; }
        public string Currency { get; set; } = "PHP";
        public DateTime LastChecked { get; set; }
    }
}
