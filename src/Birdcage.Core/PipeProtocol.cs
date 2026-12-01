namespace Birdcage.Core;

public enum HelperCommand
{
    Block,
    Unblock,
    Status,
}

public static class PipeProtocol
{
    public const string PipeName = "BirdcageHostsHelper";
    public const string ServiceName = "BirdcageHosts";
    public const string ServiceDisplayName = "Birdcage Hosts Blocker";
    public const string ServiceDescription = "Allows Birdcage to block and unblock X/Twitter in the Windows hosts file without repeated UAC prompts.";

    public static bool TryParseCommand(string? raw, out HelperCommand command)
    {
        var trimmed = (raw ?? string.Empty).Trim().ToLowerInvariant();
        switch (trimmed)
        {
            case "block":
                command = HelperCommand.Block;
                return true;
            case "unblock":
                command = HelperCommand.Unblock;
                return true;
            case "status":
                command = HelperCommand.Status;
                return true;
            default:
                command = default;
                return false;
        }
    }

    public static string CommandToWire(HelperCommand command) => command switch
    {
        HelperCommand.Block => "block",
        HelperCommand.Unblock => "unblock",
        HelperCommand.Status => "status",
        _ => throw new ArgumentOutOfRangeException(nameof(command)),
    };
}
