using Birdcage.Core;
using Xunit;

namespace Birdcage.Tests;

public sealed class PipeProtocolTests
{
    [Theory]
    [InlineData("block", HelperCommand.Block)]
    [InlineData("BLOCK", HelperCommand.Block)]
    [InlineData("  unblock\r\n", HelperCommand.Unblock)]
    [InlineData("status", HelperCommand.Status)]
    public void TryParseCommand_AcceptsOnlyHardcodedActions(string wire, HelperCommand expected)
    {
        Assert.True(PipeProtocol.TryParseCommand(wire, out var parsed));
        Assert.Equal(expected, parsed);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("block && calc.exe")]
    [InlineData("rm -rf /")]
    [InlineData("exec powershell")]
    public void TryParseCommand_RejectsArbitraryInput(string wire)
    {
        Assert.False(PipeProtocol.TryParseCommand(wire, out _));
    }
}
