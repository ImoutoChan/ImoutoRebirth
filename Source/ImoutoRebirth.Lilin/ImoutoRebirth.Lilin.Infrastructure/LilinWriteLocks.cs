using ImoutoRebirth.Lilin.DataAccess;
using Microsoft.EntityFrameworkCore;

namespace ImoutoRebirth.Lilin.Infrastructure;

internal static class LilinWriteLocks
{
    public static Task LockFile(this LilinDbContext db, Guid fileId, CancellationToken ct)
        => db.Database.ExecuteSqlAsync(
            $"""
             LOCK TABLE "FileTags" IN ROW EXCLUSIVE MODE;
             SELECT pg_advisory_xact_lock(hashtextextended({fileId}::text, 0))
             """,
            ct);

    public static Task LockForMerge(this LilinDbContext db, CancellationToken ct)
        => db.Database.ExecuteSqlRawAsync(
            """LOCK TABLE "FileTags" IN SHARE ROW EXCLUSIVE MODE""",
            ct);

    public static Task LockNames(this LilinDbContext db, string[] names, CancellationToken ct)
        => db.Database.ExecuteSqlAsync(
            $"""
             SELECT pg_advisory_xact_lock(key)
             FROM (SELECT DISTINCT hashtextextended(name, 1) AS key FROM unnest({names}) AS names(name)) AS keys
             ORDER BY key
             """,
            ct);
}
