using System.Globalization;
using System.Security.Cryptography;
using ImoutoRebirth.Backup.Core.Archives;
using ImoutoRebirth.Backup.Core.Configuration;
using ImoutoRebirth.Common;

namespace ImoutoRebirth.Backup.Core.RetentionPolicy;

public static class History
{
    public static IReadOnlyCollection<BackupItem> Scan(string folder)
    {
        if (!Directory.Exists(folder))
            return [];

        return Directory.EnumerateFiles(folder, "*" + BackupArchive.Extension)
            .Select(Inspect).OrderByDescending(x => x.Date).ToArray();
    }

    private static BackupItem Inspect(string path)
    {
        var file = new FileInfo(path);
        try
        {
            if (!file.Attributes.HasFlag(FileAttributes.ReparsePoint))
                return new(path, file.Length, BackupArchive.Inspect(path));
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            return new(path, file.Exists ? file.Length : 0, null);
        }

        return new(path, 0, null);
    }

    public static IReadOnlyCollection<BackupItem> Classify(
        IReadOnlyCollection<BackupItem> all,
        Guid installation,
        Catalog catalog,
        Retention policy)
    {
        var candidates = new List<BackupItem>();
        var duplicates = all.GroupBy(x => x.Id).Where(x => x.Count() > 1).Select(x => x.Key).ToHashSet();
        foreach (var item in all.OrderByDescending(x => x.Date))
        {
            item.Reasons.Clear();
            var reason = item.Header switch
            {
                null => "Unreadable",
                _ when catalog.Corrupt.Contains(item.Id) => "Unreadable",
                _ when item.Header.InstallationId != installation => "Other installation",
                _ when duplicates.Contains(item.Id) => "Duplicate",
                _ when catalog.Pinned.Contains(item.Id) => "Pinned",
                { Kind: "Manual" } => "Manual",
                _ when !catalog.Verified.ContainsKey(item.Id) => "Unverified",
                _ => null
            };
            if (reason == null)
            {
                candidates.Add(item);
            }
            else
            {
                item.Reasons.Add(reason);
            }
        }

        Keep(candidates, policy.Yearly, "Yearly", d => d.Year);
        Keep(candidates, policy.Monthly, "Monthly", d => (d.Year, d.Month));
        Keep(candidates, policy.Weekly, "Weekly", d => (ISOWeek.GetYear(d), ISOWeek.GetWeekOfYear(d)));
        Keep(candidates, policy.Daily, "Daily", d => d.Date);

        return candidates.Where(x => x.Reasons.None() && catalog.Verified.ContainsKey(x.Id)).ToArray();
    }

    private static void Keep<T>(IEnumerable<BackupItem> items, int? count, string reason, Func<DateTime, T> key)
    {
        foreach (var item in items.DistinctBy(x => key(x.Date)).Take(count ?? int.MaxValue))
            item.Reasons.Add(reason);
    }

    public static bool CanRotate(IReadOnlyCollection<BackupItem> all, Catalog catalog)
    {
        var retained = all.Where(x => x.Reasons.Any(reason => reason is "Daily" or "Weekly" or "Monthly" or "Yearly")).ToArray();
        return retained.Any() && retained.All(x =>
            catalog.Verified.TryGetValue(x.Id, out var hash) && x.Fingerprint() == hash);
    }

    public static IReadOnlyCollection<BackupItem> Cleanup(BackupSettings settings, Guid installation, bool preview)
    {
        var catalog = Storage.LoadCatalog();
        var all = Scan(settings.Folder);
        var expired = Classify(all, installation, catalog, settings.Retention);

        if (preview || expired.None())
            return expired;

        if (!CanRotate(all, catalog))
            return [];

        foreach (var item in expired)
        {
            if (item.Fingerprint() == catalog.Verified[item.Id])
                File.Delete(item.Path);
        }

        return expired;
    }
}

public record BackupItem(string Path, long Size, Manifest? Header)
{
    public List<string> Reasons { get; } = [];

    public Guid Id => Header?.BackupId ?? Guid.Empty;

    public DateTime Date => Header?.CreatedAtUtc.LocalDateTime ?? File.GetLastWriteTime(Path);

    public string Category => Reasons.FirstOrDefault() ?? "Expired";

    public string Fingerprint()
    {
        using var file = File.OpenRead(Path);
        return Convert.ToHexString(SHA256.HashData(file));
    }
}

public record Catalog
{
    public HashSet<Guid> Pinned { get; init; } = [];

    public Dictionary<Guid, string> Verified { get; init; } = [];

    public HashSet<Guid> Corrupt { get; init; } = [];
}
