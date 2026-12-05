using ClinicManagement.Infrastructure.Common;

namespace ClinicManagement.Api.Controllers;

public sealed class AppointmentLookupAttempts(TimeProvider clock)
{
    private const int FailureLimit = 5;
    // Khóa riêng theo mã chỉ khi nhiều IP cùng dò, để một người không thể khóa lịch của chủ lịch.
    private const int CodeFailureLimit = 20;
    private const int CodeDistinctIpLimit = 3;
    private const int PartitionLimit = 50_000;
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan Lockout = TimeSpan.FromMinutes(15);
    private readonly object _gate = new();
    private readonly Dictionary<string, Partition> _partitions = new();
    private DateTimeOffset _nextCleanup;

    public async Task<List<T>?> RunAsync<T>(string ipAddress, string query, Func<Task<List<T>>> lookup)
    {
        var code = query.Length <= 64 ? DisplayCodeSearch.Canonical(query) : "";
        var ipKey = "ip:" + ipAddress;
        var pairKey = "pair:" + ipAddress + "|" + code;
        var codeKey = "code:" + code;
        Partition ip;
        Partition? pair = null;
        Partition? byCode = null;
        lock (_gate)
        {
            var now = clock.GetUtcNow();
            if (now >= _nextCleanup)
            {
                foreach (var key in _partitions.Where(entry => entry.Value.IsExpired(now)).Select(entry => entry.Key).ToArray())
                    _partitions.Remove(key);
                _nextCleanup = now.AddMinutes(1);
            }

            if (_partitions.Count >= PartitionLimit - 3 ||
                !TryGetPartition(ipKey, now, out ip) ||
                (code.Length > 0 && !TryGetPartition(pairKey, now, out pair)) ||
                (code.Length > 0 && !TryGetCodePartition(codeKey, now, out byCode)))
                return null;

            ip.Pending++;
            if (pair is not null) pair.Pending++;
            if (byCode is not null) byCode.Pending++;
        }

        var failed = false;
        try
        {
            var matches = await lookup();
            failed = matches.Count == 0;
            return matches;
        }
        finally
        {
            lock (_gate)
            {
                var now = clock.GetUtcNow();
                ip.Complete(failed, now);
                pair?.Complete(failed, now);
                if (byCode is not null)
                {
                    byCode.Pending--;
                    if (failed) byCode.RecordCodeFailure(ipAddress, now);
                }
            }
        }
    }

    private bool TryGetPartition(string key, DateTimeOffset now, out Partition partition)
    {
        partition = GetOrCreate(key, now);
        return partition.BlockedUntil <= now && partition.Failures + partition.Pending < FailureLimit;
    }

    private bool TryGetCodePartition(string key, DateTimeOffset now, out Partition partition)
    {
        partition = GetOrCreate(key, now);
        return partition.BlockedUntil <= now;
    }

    private Partition GetOrCreate(string key, DateTimeOffset now)
    {
        if (!_partitions.TryGetValue(key, out var existing) || existing.IsExpired(now))
            _partitions[key] = existing = new Partition(now + Window);
        return existing;
    }

    private sealed class Partition(DateTimeOffset expiresAt)
    {
        private HashSet<string>? _failedIps;

        public int Pending { get; set; }
        public int Failures { get; private set; }
        public DateTimeOffset BlockedUntil { get; private set; }

        public bool IsExpired(DateTimeOffset now) =>
            Pending == 0 && expiresAt <= now && BlockedUntil <= now;

        public void Complete(bool failed, DateTimeOffset now)
        {
            Pending--;
            if (failed && ++Failures == FailureLimit)
                BlockedUntil = now + Lockout;
        }

        public void RecordCodeFailure(string ipAddress, DateTimeOffset now)
        {
            Failures++;
            (_failedIps ??= new HashSet<string>(StringComparer.Ordinal)).Add(ipAddress);
            if (BlockedUntil <= now && Failures >= CodeFailureLimit && _failedIps.Count >= CodeDistinctIpLimit)
                BlockedUntil = now + Lockout;
        }
    }
}
