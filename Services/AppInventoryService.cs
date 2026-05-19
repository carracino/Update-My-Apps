using UpdateMyApps.Models;

namespace UpdateMyApps.Services;

public sealed class AppInventoryService
{
    private readonly RegistryInventoryReader _registryReader = new();
    private readonly WingetClient _wingetClient = new();

    public async Task<IReadOnlyList<AppInventoryItem>> GetInstalledAppsAsync()
    {
        var registryApps = _registryReader.ReadInstalledApplications();
        var apps = new Dictionary<string, AppInventoryItem>(StringComparer.OrdinalIgnoreCase);

        foreach (var app in registryApps)
        {
            AddOrMerge(apps, app);
        }

        if (await _wingetClient.IsAvailableAsync())
        {
            foreach (var app in await _wingetClient.ListInstalledAsync())
            {
                AddOrMerge(apps, app);
            }

            foreach (var update in await _wingetClient.ListUpdatesAsync())
            {
                var key = FindMatchingKey(apps, update);
                if (key is not null)
                {
                    var existing = apps[key];
                    existing.PackageId = update.PackageId ?? existing.PackageId;
                    existing.MarkUpdated(update.AvailableVersion ?? "", update.Source);
                }
                else
                {
                    update.Status = "Update available";
                    update.IsSelected = true;
                    AddOrMerge(apps, update);
                }
            }
        }
        else
        {
            foreach (var app in apps.Values)
            {
                app.Status = string.IsNullOrWhiteSpace(app.UpdateUrl) ? "Installed" : "Vendor page available";
            }
        }

        return apps.Values
            .Where(app => !string.IsNullOrWhiteSpace(app.Name))
            .OrderBy(app => app.Name)
            .ToList();
    }

    private static void AddOrMerge(IDictionary<string, AppInventoryItem> apps, AppInventoryItem incoming)
    {
        var key = MakeKey(incoming);
        var nameKey = $"name:{NormalizeName(incoming.Name)}";
        if (!apps.ContainsKey(key) && !string.Equals(key, nameKey, StringComparison.OrdinalIgnoreCase) && apps.ContainsKey(nameKey))
        {
            var matchedByName = apps[nameKey];
            Merge(matchedByName, incoming);
            apps.Remove(nameKey);
            apps[MakeKey(matchedByName)] = matchedByName;
            return;
        }

        if (apps.TryGetValue(key, out var existing))
        {
            Merge(existing, incoming);
        }
        else
        {
            apps[key] = incoming;
        }
    }

    private static void Merge(AppInventoryItem existing, AppInventoryItem incoming)
    {
        existing.PackageId ??= incoming.PackageId;
        existing.Publisher ??= incoming.Publisher;
        existing.UpdateUrl ??= incoming.UpdateUrl;
        if (string.IsNullOrWhiteSpace(existing.InstalledVersion))
        {
            existing.InstalledVersion = incoming.InstalledVersion;
        }

        if (!string.IsNullOrWhiteSpace(incoming.AvailableVersion))
        {
            existing.MarkUpdated(incoming.AvailableVersion, incoming.Source);
        }
        else if (!string.Equals(incoming.Source, "Registry", StringComparison.OrdinalIgnoreCase))
        {
            existing.Source = incoming.Source;
        }
    }

    private static string MakeKey(AppInventoryItem app)
    {
        if (!string.IsNullOrWhiteSpace(app.PackageId))
        {
            return $"id:{app.PackageId}";
        }

        return $"name:{NormalizeName(app.Name)}";
    }

    private static string? FindMatchingKey(IDictionary<string, AppInventoryItem> apps, AppInventoryItem update)
    {
        if (!string.IsNullOrWhiteSpace(update.PackageId))
        {
            var idKey = $"id:{update.PackageId}";
            if (apps.ContainsKey(idKey))
            {
                return idKey;
            }
        }

        var normalizedName = NormalizeName(update.Name);
        return apps.Keys.FirstOrDefault(key =>
            key.StartsWith("name:", StringComparison.OrdinalIgnoreCase)
            && string.Equals(key[5..], normalizedName, StringComparison.OrdinalIgnoreCase));
    }

    private static string NormalizeName(string value)
    {
        return new string(value
            .Where(ch => char.IsLetterOrDigit(ch) || char.IsWhiteSpace(ch))
            .ToArray())
            .Trim()
            .ToLowerInvariant();
    }
}
