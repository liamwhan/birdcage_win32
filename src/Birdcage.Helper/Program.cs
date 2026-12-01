using System.Security.Principal;
using System.ServiceProcess;
using Birdcage.Core;

namespace Birdcage.Helper;

internal static class Program
{
    private static int Main(string[] args)
    {
        if (args.Length == 0)
        {
            Console.Error.WriteLine("Usage: Birdcage.Helper [--action block|unblock|status | --run-service <sid> | --install-service <sid> | --uninstall-service]");
            return 2;
        }

        try
        {
            switch (args[0].ToLowerInvariant())
            {
                case "--action":
                    if (args.Length < 2 || !PipeProtocol.TryParseCommand(args[1], out var command))
                    {
                        Console.Error.WriteLine("Invalid action. Expected: block | unblock | status");
                        return 2;
                    }

                    var output = HostsBlocker.ApplyHostsActionLocally(command);
                    Console.WriteLine(output);
                    return 0;

                case "--run-service":
                    if (args.Length < 2 || !TryValidateSid(args[1], out var runSid))
                    {
                        Console.Error.WriteLine("Missing or invalid Windows user SID.");
                        return 2;
                    }

                    ServiceBase.Run(new HostsService(runSid));
                    return 0;

                case "--install-service":
                    if (args.Length < 2 || !TryValidateSid(args[1], out var installSid))
                    {
                        Console.Error.WriteLine("Missing or invalid Windows user SID.");
                        return 2;
                    }

                    ServiceInstaller.InstallAndStart(installSid);
                    return 0;

                case "--uninstall-service":
                    var shouldUnblock = args.Any(a => a.Equals("--unblock", StringComparison.OrdinalIgnoreCase));
                    if (shouldUnblock)
                    {
                        HostsBlocker.ApplyHostsActionLocally(HelperCommand.Unblock);
                    }

                    ServiceInstaller.Uninstall();
                    return 0;

                default:
                    Console.Error.WriteLine($"Unknown option: {args[0]}");
                    return 2;
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }

    private static bool TryValidateSid(string raw, out SecurityIdentifier sid)
    {
        try
        {
            sid = new SecurityIdentifier(raw.Trim());
            return true;
        }
        catch
        {
            sid = null!;
            return false;
        }
    }
}
