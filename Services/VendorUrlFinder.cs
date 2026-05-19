using UpdateMyApps.Models;

namespace UpdateMyApps.Services;

public static class VendorUrlFinder
{
    public static string BuildSearchUrl(AppInventoryItem app)
    {
        var query = $"{app.Publisher} {app.Name} download update latest version".Trim();
        return $"https://www.bing.com/search?q={Uri.EscapeDataString(query)}";
    }
}
