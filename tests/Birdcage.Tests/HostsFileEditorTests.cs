using System.IO;
using Birdcage.Core;
using Xunit;

namespace Birdcage.Tests;

public sealed class HostsFileEditorTests
{
    private const string OriginalHosts =
        "# Copyright (c) Microsoft Corp.\r\n" +
        "#\r\n" +
        "127.0.0.1\tlocalhost\r\n" +
        "::1             localhost";

    [Fact]
    public void ApplyingBlock_BlocksAllDomainsOnePerLine_AndIsIdempotent()
    {
        Assert.False(HostsFileEditor.IsBlocked(OriginalHosts));

        var blockedOnce = HostsFileEditor.ApplyingBlock(OriginalHosts);
        Assert.True(HostsFileEditor.IsBlocked(blockedOnce));
        Assert.Contains("127.0.0.1 x.com", blockedOnce);
        Assert.Contains("::1 x.com", blockedOnce);
        Assert.Contains("127.0.0.1 twitter.com", blockedOnce);
        Assert.Contains("::1 pbs.twimg.com", blockedOnce);
        Assert.Contains("127.0.0.1\tlocalhost", blockedOnce);

        // Windows DNS Client enforces a 9-hostname-per-line limit; verify we emit 1 host per entry line.
        var lines = blockedOnce.Replace("\r\n", "\n").Split('\n');
        var inBlock = false;
        foreach (var line in lines)
        {
            if (line == HostsFileEditor.StartMarker) { inBlock = true; continue; }
            if (line == HostsFileEditor.EndMarker) { inBlock = false; continue; }
            if (inBlock)
            {
                var tokens = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                Assert.Equal(2, tokens.Length);
            }
        }

        var blockedTwice = HostsFileEditor.ApplyingBlock(blockedOnce);
        Assert.Equal(blockedOnce, blockedTwice);

        var restored = HostsFileEditor.RemovingBlock(blockedOnce);
        Assert.False(HostsFileEditor.IsBlocked(restored));
        Assert.Equal(OriginalHosts + "\r\n", restored);
    }

    [Fact]
    public void ApplyHostsActionLocally_WorksOnTempFile()
    {
        var tmpFile = Path.Combine(Path.GetTempPath(), $"birdcage-hosts-test-{Guid.NewGuid():N}");
        try
        {
            File.WriteAllText(tmpFile, OriginalHosts + "\r\n");

            Assert.Equal("unblocked", HostsBlocker.ApplyHostsActionLocally(HelperCommand.Status, tmpFile));
            Assert.Equal("ok", HostsBlocker.ApplyHostsActionLocally(HelperCommand.Block, tmpFile));
            Assert.Equal("blocked", HostsBlocker.ApplyHostsActionLocally(HelperCommand.Status, tmpFile));
            Assert.True(HostsFileEditor.IsBlocked(File.ReadAllText(tmpFile)));

            Assert.Equal("ok", HostsBlocker.ApplyHostsActionLocally(HelperCommand.Unblock, tmpFile));
            Assert.Equal("unblocked", HostsBlocker.ApplyHostsActionLocally(HelperCommand.Status, tmpFile));
            Assert.Equal(OriginalHosts + "\r\n", File.ReadAllText(tmpFile));
        }
        finally
        {
            if (File.Exists(tmpFile))
            {
                File.Delete(tmpFile);
            }
        }
    }
}
