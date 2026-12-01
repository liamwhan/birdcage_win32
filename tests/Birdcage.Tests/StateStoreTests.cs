using System.IO;
using Birdcage.Core;
using Xunit;

namespace Birdcage.Tests;

public sealed class StateStoreTests
{
    [Fact]
    public void PersistenceAndStats_SurviveDiskReload()
    {
        var tmpDir = Path.Combine(Path.GetTempPath(), $"birdcage-state-test-{Guid.NewGuid():N}");
        var stateFile = Path.Combine(tmpDir, "state.json");
        try
        {
            var store = new StateStore(stateFile);
            store.AddGoal("   ");
            Assert.Empty(store.Goals);

            store.AddGoal("Ship Birdcage Win32");
            store.AddGoal("Review PRs");
            Assert.Equal(2, store.Goals.Count);

            var firstId = store.Goals[0].Id;
            store.ToggleGoal(firstId);
            Assert.True(store.Goals[0].Done);
            Assert.Single(store.UnfinishedGoals);

            var t0 = DateTimeOffset.FromUnixTimeSeconds(1_764_500_000);
            store.RecordBlockStarted(t0);
            store.RecordPeekBlocked(3, t0);
            store.RecordUnblockAttemptStarted(t0);
            store.RecordUnblockAttemptAbandoned(t0);
            store.RecordUnblockCompleted(TimeSpan.FromSeconds(900), t0.AddSeconds(600));

            var reloaded = new StateStore(stateFile);
            Assert.Equal(2, reloaded.Goals.Count);
            Assert.True(reloaded.Goals[0].Done);
            Assert.Equal(t0.AddSeconds(1500), reloaded.RelockAt);

            var stats = reloaded.GetStatsForDate(t0);
            Assert.Equal(3, stats.PeeksBlocked);
            Assert.Equal(1, stats.UnblockAttemptsStarted);
            Assert.Equal(1, stats.UnblockAttemptsAbandoned);
            Assert.Equal(1, stats.UnblocksCompleted);
            Assert.Equal(600, (int)stats.TotalBlockedSeconds);
        }
        finally
        {
            if (Directory.Exists(tmpDir))
            {
                Directory.Delete(tmpDir, recursive: true);
            }
        }
    }
}
