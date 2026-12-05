using ClinicManagement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace ClinicManagement.Infrastructure.AI.Unanswered;

/// <summary>Known patient and user names, normalized for masking and cached between writes.</summary>
public sealed record AiQuestionNameIndex(IReadOnlySet<string> FullNames, IReadOnlySet<string> GivenNames)
{
    private const string CacheKey = "ai-question-masker:names";
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);
    private static readonly SemaphoreSlim LoadGate = new(1, 1);

    public static AiQuestionNameIndex Build(IEnumerable<string> names)
    {
        var keys = names.Select(AiQuestionMasker.NameKey).Where(key => key.Length > 0).ToArray();
        return new AiQuestionNameIndex(
            keys.Where(key => key.Contains(' ')).ToHashSet(StringComparer.Ordinal),
            keys.Select(key => key[(key.LastIndexOf(' ') + 1)..]).ToHashSet(StringComparer.Ordinal));
    }

    public static async Task<AiQuestionNameIndex> GetAsync(AppDbContext db, IMemoryCache cache, CancellationToken ct)
    {
        // Dấu hiệu rẻ để bỏ cache khi có hồ sơ/tài khoản mới, thay vì tải lại toàn bộ tên ở mỗi lần ghi.
        var stamp = await StampAsync(db, ct);
        if (cache.TryGetValue(CacheKey, out Entry? cached) && cached!.Stamp == stamp) return cached.Index;

        await LoadGate.WaitAsync(ct);
        try
        {
            if (cache.TryGetValue(CacheKey, out cached) && cached!.Stamp == stamp) return cached.Index;
            var names = await db.Patients.AsNoTracking().Select(p => p.FullName)
                .Concat(db.Users.AsNoTracking().Where(u => u.FullName != null).Select(u => u.FullName!))
                .ToListAsync(ct);
            var index = Build(names);
            cache.Set(CacheKey, new Entry(stamp, index), Lifetime);
            return index;
        }
        finally
        {
            LoadGate.Release();
        }
    }

    private static async Task<string> StampAsync(AppDbContext db, CancellationToken ct)
    {
        var patients = await db.Patients.AsNoTracking().GroupBy(_ => 1)
            .Select(g => new { Count = g.Count(), MaxId = g.Max(p => p.Id), Length = g.Sum(p => p.FullName.Length) })
            .FirstOrDefaultAsync(ct);
        var users = await db.Users.AsNoTracking().GroupBy(_ => 1)
            .Select(g => new { Count = g.Count(), Length = g.Sum(u => u.FullName == null ? 0 : u.FullName.Length) })
            .FirstOrDefaultAsync(ct);
        return $"{patients?.Count}:{patients?.MaxId}:{patients?.Length}|{users?.Count}:{users?.Length}";
    }

    private sealed record Entry(string Stamp, AiQuestionNameIndex Index);
}
