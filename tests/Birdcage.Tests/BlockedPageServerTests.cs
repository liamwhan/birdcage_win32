using System.Net;
using System.Net.Http;
using Birdcage.Core;
using Xunit;

namespace Birdcage.Tests;

public sealed class BlockedPageServerTests
{
    [Fact]
    public async Task ServesHtmlEscapedBlockedPage_AndHandlesToggleGoalPost()
    {
        var goalId = Guid.NewGuid();
        Guid? toggledId = null;

        using var server = new BlockedPageServer(
            snapshotProvider: () => new StateSnapshot(
                Goals: [new DailyGoal("Fix <script>alert(1)</script> & ship", done: false, id: goalId)],
                Stats: new DailyStats { PeeksBlocked = 7, UnblockAttemptsAbandoned = 2 },
                BlockedSince: DateTimeOffset.UtcNow.AddSeconds(-125),
                IsBlocked: true),
            onToggleGoal: id => toggledId = id);

        server.Start(preferredPort: 0);
        Assert.True(server.Port > 0);

        using var http = new HttpClient();
        var getResp = await http.GetAsync(server.BlockedUri);
        Assert.Equal(HttpStatusCode.OK, getResp.StatusCode);

        var body = await getResp.Content.ReadAsStringAsync();
        Assert.Contains("Fix &lt;script&gt;alert(1)&lt;/script&gt; &amp; ship", body);
        Assert.DoesNotContain("<script>alert(1)</script>", body);
        Assert.Contains("Peeks caught", body);
        Assert.Contains("Ctrl+W", body);

        var postResp = await http.PostAsync($"http://127.0.0.1:{server.Port}/toggle-goal?id={goalId:D}", null);
        Assert.Equal(HttpStatusCode.OK, postResp.StatusCode);
        Assert.Equal(goalId, toggledId);
    }
}
