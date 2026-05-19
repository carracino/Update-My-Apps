using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using UpdateMyApps.Models;

namespace UpdateMyApps.Services;

public sealed class WingetClient
{
    public async Task<bool> IsAvailableAsync()
    {
        var result = await RunAsync("--version");
        var isAvailable = result.ExitCode == 0 && !string.IsNullOrWhiteSpace(result.Output);
        AppLogger.Info($"winget availability: available={isAvailable}, exitCode={result.ExitCode}, output={SingleLine(result.Output)}");
        return isAvailable;
    }

    public async Task<IReadOnlyList<AppInventoryItem>> ListInstalledAsync()
    {
        var result = await RunAsync("list --accept-source-agreements --disable-interactivity");
        if (result.ExitCode != 0)
        {
            AppLogger.Warn($"winget list failed: exitCode={result.ExitCode}, output={result.Output}");
            return [];
        }

        var apps = ParseTable(result.Output, expectAvailableColumn: false, commandName: "winget list");
        AppLogger.Info($"winget list parsed {apps.Count} installed application rows.");
        return apps;
    }

    public async Task<IReadOnlyList<AppInventoryItem>> ListUpdatesAsync()
    {
        var result = await RunAsync("upgrade --accept-source-agreements --disable-interactivity");
        if (result.ExitCode != 0)
        {
            AppLogger.Warn($"winget upgrade failed: exitCode={result.ExitCode}, output={result.Output}");
            return [];
        }

        AppLogger.Info($"winget upgrade raw output:{Environment.NewLine}{result.Output}");
        var apps = ParseTable(result.Output, expectAvailableColumn: true, commandName: "winget upgrade");
        AppLogger.Info($"winget upgrade parsed {apps.Count} update rows.");
        return apps;
    }

    public async Task<WingetResult> UpgradeAsync(AppInventoryItem app, bool elevated)
    {
        var arguments = BuildUpgradeArguments(app);
        AppLogger.Info($"Starting winget update for '{app.Name}' with arguments: {arguments}");
        var result = await RunAsync(arguments);
        AppLogger.Info($"Finished winget update for '{app.Name}': exitCode={result.ExitCode}, output={result.Output}");
        return result;
    }

    public static string BuildUpgradeArguments(AppInventoryItem app)
    {
        var id = EscapeArgument(app.PackageId ?? app.Name);
        var source = string.IsNullOrWhiteSpace(app.Source) || app.Source == "Registry"
            ? ""
            : $" --source {EscapeArgument(app.Source)}";

        return $"upgrade --id {id} --exact{source} --accept-package-agreements --accept-source-agreements --disable-interactivity";
    }

    private static async Task<WingetResult> RunAsync(string arguments)
    {
        var startInfo = new ProcessStartInfo("winget", arguments)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        try
        {
            using var process = Process.Start(startInfo);
            if (process is null)
            {
                return new WingetResult(-1, "Unable to start winget.");
            }

            var output = await process.StandardOutput.ReadToEndAsync();
            var error = await process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            var combinedOutput = $"{output}{Environment.NewLine}{error}";
            AppLogger.Info($"winget {arguments}: exitCode={process.ExitCode}");
            return new WingetResult(process.ExitCode, combinedOutput);
        }
        catch (Exception ex)
        {
            AppLogger.Error($"winget {arguments} failed to start or complete.", ex);
            return new WingetResult(-1, ex.Message);
        }
    }

    private static IReadOnlyList<AppInventoryItem> ParseTable(string output, bool expectAvailableColumn, string commandName)
    {
        var lines = CleanOutput(output)
            .Replace("\r", "\n")
            .Split('\n')
            .Select(line => line.TrimEnd())
            .Where(line => !string.IsNullOrWhiteSpace(line))
            .ToList();

        AppLogger.Info($"{commandName}: cleaned output has {lines.Count} non-empty lines.");

        var headerIndex = lines.FindIndex(line => line.Contains("Name", StringComparison.OrdinalIgnoreCase)
            && line.Contains("Id", StringComparison.OrdinalIgnoreCase)
            && line.Contains("Version", StringComparison.OrdinalIgnoreCase));

        if (headerIndex < 0 || headerIndex + 1 >= lines.Count)
        {
            AppLogger.Warn($"{commandName}: table header was not found. Cleaned output:{Environment.NewLine}{string.Join(Environment.NewLine, lines)}");
            return [];
        }

        var header = lines[headerIndex];
        var separator = lines.Skip(headerIndex + 1).FirstOrDefault(IsSeparatorLine);
        if (separator is null)
        {
            AppLogger.Warn($"{commandName}: table separator was not found after header '{header}'.");
            return [];
        }

        var columns = GetColumnsFromSeparator(header, separator);
        AppLogger.Info($"{commandName}: header='{header}'");
        AppLogger.Info($"{commandName}: separator='{separator}'");
        AppLogger.Info($"{commandName}: columns={string.Join(", ", columns.Select(column => $"{column.Name}[{column.Start},{column.End?.ToString() ?? "end"}]"))}");

        if (!columns.Any(column => column.Name.Equals("Name", StringComparison.OrdinalIgnoreCase))
            || !columns.Any(column => column.Name.Equals("Id", StringComparison.OrdinalIgnoreCase))
            || !columns.Any(column => column.Name.Equals("Version", StringComparison.OrdinalIgnoreCase)))
        {
            AppLogger.Warn($"{commandName}: required columns were not detected.");
            return [];
        }

        if (expectAvailableColumn && !columns.Any(column => column.Name.Equals("Available", StringComparison.OrdinalIgnoreCase)))
        {
            AppLogger.Warn($"{commandName}: Available column was not detected, so update rows cannot be trusted.");
            return [];
        }

        var apps = new List<AppInventoryItem>();

        foreach (var line in lines.Skip(headerIndex + 2))
        {
            if (line.StartsWith("-", StringComparison.Ordinal) || line.Contains("upgrades available", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var name = GetColumnValue(line, columns, "Name");
            var id = GetColumnValue(line, columns, "Id");
            var version = GetColumnValue(line, columns, "Version");
            var available = expectAvailableColumn ? GetColumnValue(line, columns, "Available") : null;
            var source = GetColumnValue(line, columns, "Source");

            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(id))
            {
                AppLogger.Warn($"{commandName}: skipped row because Name or Id was blank. Row='{line}', Name='{name}', Id='{id}'");
                continue;
            }

            AppLogger.Info($"{commandName}: parsed row Name='{name}', Id='{id}', Version='{version}', Available='{available}', Source='{source}'");
            apps.Add(new AppInventoryItem
            {
                Name = name,
                PackageId = id,
                InstalledVersion = version,
                AvailableVersion = available,
                Source = string.IsNullOrWhiteSpace(source) ? "winget" : source,
                Status = expectAvailableColumn ? "Update available" : "Installed",
                IsSelected = expectAvailableColumn
            });
        }

        return apps;
    }

    private static IReadOnlyList<WingetColumn> GetColumnsFromSeparator(string header, string separator)
    {
        var headerMatches = Regex.Matches(header, @"\S+");
        var headerColumns = headerMatches
            .Select(match => new { Name = NormalizeColumnName(match.Value), Start = match.Index })
            .Where(column => IsKnownColumn(column.Name))
            .OrderBy(column => column.Start)
            .ToList();

        if (headerColumns.Count >= 3)
        {
            return headerColumns
                .Select((column, index) => new WingetColumn(
                    column.Name,
                    column.Start,
                    index + 1 < headerColumns.Count ? headerColumns[index + 1].Start : null))
                .ToList();
        }

        var matches = Regex.Matches(separator, "-+");
        var columns = new List<WingetColumn>();

        for (var i = 0; i < matches.Count; i++)
        {
            var start = matches[i].Index;
            var nextStart = i + 1 < matches.Count ? matches[i + 1].Index : (int?)null;
            var headerText = Slice(header, start, nextStart);
            var name = NormalizeColumnName(headerText);

            if (!string.IsNullOrWhiteSpace(name))
            {
                columns.Add(new WingetColumn(name, start, nextStart));
            }
        }

        return columns;
    }

    private static string Slice(string value, int start, int? end)
    {
        if (start < 0 || start >= value.Length)
        {
            return "";
        }

        var length = end is null || end <= start || end > value.Length
            ? value.Length - start
            : end.Value - start;

        return value.Substring(start, length).Trim();
    }

    private static string GetColumnValue(string line, IReadOnlyList<WingetColumn> columns, string name)
    {
        var column = columns.FirstOrDefault(column => column.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        return column is null ? "" : Slice(line, column.Start, column.End);
    }

    private static bool IsSeparatorLine(string line)
    {
        var trimmed = line.Trim();
        return trimmed.Count(ch => ch == '-') >= 3
            && trimmed.All(ch => ch == '-' || char.IsWhiteSpace(ch));
    }

    private static string NormalizeColumnName(string value)
    {
        value = value.Trim();
        return value switch
        {
            var name when name.Equals("Name", StringComparison.OrdinalIgnoreCase) => "Name",
            var name when name.Equals("Id", StringComparison.OrdinalIgnoreCase) => "Id",
            var name when name.Equals("Version", StringComparison.OrdinalIgnoreCase) => "Version",
            var name when name.Equals("Available", StringComparison.OrdinalIgnoreCase) => "Available",
            var name when name.Equals("Source", StringComparison.OrdinalIgnoreCase) => "Source",
            _ => value
        };
    }

    private static bool IsKnownColumn(string value)
    {
        return value is "Name" or "Id" or "Version" or "Available" or "Source";
    }

    private static string CleanOutput(string output)
    {
        var withoutAnsi = Regex.Replace(output, @"\u001b\[[0-9;?]*[ -/]*[@-~]", "");
        var builder = new StringBuilder(withoutAnsi.Length);

        foreach (var ch in withoutAnsi)
        {
            if (ch is '\r' or '\n' or '\t' || !char.IsControl(ch))
            {
                builder.Append(ch);
            }
        }

        return builder.ToString();
    }

    private static string SingleLine(string value)
    {
        return CleanOutput(value).Replace("\r", " ").Replace("\n", " ").Trim();
    }

    private static string EscapeArgument(string value)
    {
        return $"\"{value.Replace("\"", "\\\"", StringComparison.Ordinal)}\"";
    }
}

public sealed record WingetResult(int ExitCode, string Output);

internal sealed record WingetColumn(string Name, int Start, int? End);
