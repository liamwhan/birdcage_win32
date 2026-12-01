using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Birdcage.Core;

public sealed record DailyGoal
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Text { get; init; } = string.Empty;
    public bool Done { get; init; }
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;

    public DailyGoal()
    {
    }

    public DailyGoal(string text, bool done = false, Guid? id = null, DateTimeOffset? createdAt = null)
    {
        Id = id ?? Guid.NewGuid();
        Text = text;
        Done = done;
        CreatedAt = createdAt ?? DateTimeOffset.UtcNow;
    }
}

public sealed record DailyStats
{
    public int PeeksBlocked { get; init; }
    public int UnblockAttemptsStarted { get; init; }
    public int UnblockAttemptsAbandoned { get; init; }
    public int UnblocksCompleted { get; init; }
    public double TotalBlockedSeconds { get; init; }
}

public sealed class PersistedState
{
    public List<DailyGoal> Goals { get; set; } = [];
    public DateTimeOffset? BlockedSince { get; set; }
    public DateTimeOffset? RelockAt { get; set; }
    public Dictionary<string, DailyStats> DailyStats { get; set; } = new(StringComparer.Ordinal);
}

public sealed record StateSnapshot(
    IReadOnlyList<DailyGoal> Goals,
    DailyStats Stats,
    DateTimeOffset? BlockedSince,
    bool IsBlocked)
{
    public double CurrentFocusSeconds(DateTimeOffset? now = null)
    {
        var current = now ?? DateTimeOffset.UtcNow;
        var total = Stats.TotalBlockedSeconds;
        if (IsBlocked && BlockedSince is { } since)
        {
            total += Math.Max(0, (current - since).TotalSeconds);
        }

        return total;
    }
}

public sealed class StateStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    private readonly object _gate = new();
    private readonly string _filePath;
    private PersistedState _state;

    public event Action? StateChanged;

    public static string DefaultFilePath =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Birdcage",
            "state.json");

    public StateStore(string? filePath = null)
    {
        _filePath = string.IsNullOrWhiteSpace(filePath) ? DefaultFilePath : filePath;
        _state = Load(_filePath) ?? new PersistedState();
    }

    public static string TodayKey(DateTimeOffset? date = null)
    {
        var local = (date ?? DateTimeOffset.Now).ToLocalTime();
        return $"{local.Year:D4}-{local.Month:D2}-{local.Day:D2}";
    }

    public IReadOnlyList<DailyGoal> Goals
    {
        get
        {
            lock (_gate)
            {
                return _state.Goals.ToList();
            }
        }
    }

    public IReadOnlyList<DailyGoal> UnfinishedGoals
    {
        get
        {
            lock (_gate)
            {
                return _state.Goals.Where(g => !g.Done).ToList();
            }
        }
    }

    public DateTimeOffset? BlockedSince
    {
        get
        {
            lock (_gate)
            {
                return _state.BlockedSince;
            }
        }
    }

    public DateTimeOffset? RelockAt
    {
        get
        {
            lock (_gate)
            {
                return _state.RelockAt;
            }
        }
    }

    public DailyStats TodayStats => GetStatsForDate(DateTimeOffset.Now);

    public DailyStats GetStatsForDate(DateTimeOffset date)
    {
        lock (_gate)
        {
            var key = TodayKey(date);
            return _state.DailyStats.TryGetValue(key, out var stats) ? stats : new DailyStats();
        }
    }

    public StateSnapshot Snapshot(bool isBlocked, DateTimeOffset? now = null)
    {
        lock (_gate)
        {
            var key = TodayKey(now);
            var stats = _state.DailyStats.TryGetValue(key, out var found) ? found : new DailyStats();
            return new StateSnapshot(
                _state.Goals.ToList(),
                stats,
                _state.BlockedSince,
                isBlocked);
        }
    }

    public void AddGoal(string rawText)
    {
        var trimmed = (rawText ?? string.Empty).Trim();
        if (trimmed.Length == 0)
        {
            return;
        }

        Mutate(s => s.Goals.Add(new DailyGoal(trimmed)));
    }

    public void ToggleGoal(Guid id)
    {
        Mutate(s =>
        {
            var idx = s.Goals.FindIndex(g => g.Id == id);
            if (idx >= 0)
            {
                var existing = s.Goals[idx];
                s.Goals[idx] = existing with { Done = !existing.Done };
            }
        });
    }

    public void DeleteGoal(Guid id)
    {
        Mutate(s => s.Goals.RemoveAll(g => g.Id == id));
    }

    public void ClearCompletedGoals()
    {
        Mutate(s => s.Goals.RemoveAll(g => g.Done));
    }

    public void RecordBlockStarted(DateTimeOffset? at = null)
    {
        var now = at ?? DateTimeOffset.UtcNow;
        Mutate(s =>
        {
            s.BlockedSince ??= now;
            s.RelockAt = null;
        });
    }

    public void RecordUnblockCompleted(TimeSpan? relockAfter, DateTimeOffset? at = null)
    {
        var now = at ?? DateTimeOffset.UtcNow;
        Mutate(s =>
        {
            var key = TodayKey(now);
            var stats = s.DailyStats.TryGetValue(key, out var existing) ? existing : new DailyStats();
            var addedSeconds = s.BlockedSince is { } since
                ? Math.Max(0, (now - since).TotalSeconds)
                : 0;

            s.DailyStats[key] = stats with
            {
                TotalBlockedSeconds = stats.TotalBlockedSeconds + addedSeconds,
                UnblocksCompleted = stats.UnblocksCompleted + 1,
            };
            s.BlockedSince = null;
            s.RelockAt = relockAfter is { } span ? now + span : null;
        });
    }

    public void ClearRelockTimer()
    {
        Mutate(s =>
        {
            if (s.RelockAt is not null)
            {
                s.RelockAt = null;
            }
        });
    }

    public void RecordPeekBlocked(int count = 1, DateTimeOffset? at = null)
    {
        if (count <= 0)
        {
            return;
        }

        var now = at ?? DateTimeOffset.UtcNow;
        Mutate(s =>
        {
            var key = TodayKey(now);
            var stats = s.DailyStats.TryGetValue(key, out var existing) ? existing : new DailyStats();
            s.DailyStats[key] = stats with { PeeksBlocked = stats.PeeksBlocked + count };
        });
    }

    public void RecordUnblockAttemptStarted(DateTimeOffset? at = null)
    {
        var now = at ?? DateTimeOffset.UtcNow;
        Mutate(s =>
        {
            var key = TodayKey(now);
            var stats = s.DailyStats.TryGetValue(key, out var existing) ? existing : new DailyStats();
            s.DailyStats[key] = stats with { UnblockAttemptsStarted = stats.UnblockAttemptsStarted + 1 };
        });
    }

    public void RecordUnblockAttemptAbandoned(DateTimeOffset? at = null)
    {
        var now = at ?? DateTimeOffset.UtcNow;
        Mutate(s =>
        {
            var key = TodayKey(now);
            var stats = s.DailyStats.TryGetValue(key, out var existing) ? existing : new DailyStats();
            s.DailyStats[key] = stats with { UnblockAttemptsAbandoned = stats.UnblockAttemptsAbandoned + 1 };
        });
    }

    public double CurrentSessionDurationSeconds(DateTimeOffset? now = null)
    {
        lock (_gate)
        {
            if (_state.BlockedSince is not { } since)
            {
                return 0;
            }

            return Math.Max(0, ((now ?? DateTimeOffset.UtcNow) - since).TotalSeconds);
        }
    }

    private void Mutate(Action<PersistedState> action)
    {
        lock (_gate)
        {
            action(_state);
            SaveLocked();
        }

        StateChanged?.Invoke();
    }

    private void SaveLocked()
    {
        try
        {
            var dir = Path.GetDirectoryName(_filePath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var json = JsonSerializer.Serialize(_state, JsonOptions);
            var tmpPath = _filePath + ".tmp";
            File.WriteAllText(tmpPath, json);
            File.Move(tmpPath, _filePath, overwrite: true);
        }
        catch
        {
            // Keep running even if disk write fails.
        }
    }

    private static PersistedState? Load(string filePath)
    {
        try
        {
            if (!File.Exists(filePath))
            {
                return null;
            }

            var json = File.ReadAllText(filePath);
            return JsonSerializer.Deserialize<PersistedState>(json, JsonOptions);
        }
        catch
        {
            return null;
        }
    }
}
