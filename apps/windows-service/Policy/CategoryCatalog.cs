namespace FocusForge.Service.Policy;

public static class CategoryCatalog
{
    private static readonly IReadOnlyDictionary<string, string[]> Categories =
        new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            ["adult"] = [
                "pornhub.com", "xvideos.com", "xnxx.com", "redtube.com", "youporn.com",
                "xhamster.com", "spankbang.com", "tube8.com", "beeg.com", "brazzers.com"
            ],
            ["social"] = [
                "facebook.com", "instagram.com", "x.com", "twitter.com", "tiktok.com",
                "reddit.com", "snapchat.com", "pinterest.com", "threads.net"
            ],
            ["entertainment"] = [
                "netflix.com", "hulu.com", "primevideo.com", "disneyplus.com", "twitch.tv"
            ],
            ["gambling"] = [
                "bet365.com", "stake.com", "betway.com", "draftkings.com", "fanduel.com"
            ],
            ["games"] = [
                "steampowered.com", "epicgames.com", "roblox.com", "miniclip.com", "crazygames.com"
            ],
            ["shopping"] = [
                "amazon.com", "ebay.com", "walmart.com", "flipkart.com", "aliexpress.com"
            ],
            ["news"] = [
                "cnn.com", "bbc.com", "foxnews.com", "nytimes.com", "news.google.com"
            ]
        };

    public static IReadOnlyList<string> GetDomains(string category) =>
        Categories.TryGetValue(category, out var domains)
            ? domains
            : throw new InvalidOperationException("Unknown built-in category.");
}
