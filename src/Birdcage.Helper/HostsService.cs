using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;
using Birdcage.Core;

namespace Birdcage.Helper;

internal sealed class HostsService : ServiceBase
{
    private readonly SecurityIdentifier _allowedUserSid;
    private CancellationTokenSource? _cts;
    private Task? _serverTask;

    public HostsService(SecurityIdentifier allowedUserSid)
    {
        ServiceName = PipeProtocol.ServiceName;
        CanStop = true;
        CanShutdown = true;
        AutoLog = false;
        _allowedUserSid = allowedUserSid;
    }

    protected override void OnStart(string[] args)
    {
        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        _serverTask = Task.Run(() => RunPipeLoopAsync(token), token);
    }

    protected override void OnStop()
    {
        StopLoop();
    }

    protected override void OnShutdown()
    {
        StopLoop();
    }

    private void StopLoop()
    {
        try
        {
            _cts?.Cancel();
            _serverTask?.Wait(TimeSpan.FromSeconds(2));
        }
        catch
        {
        }
        finally
        {
            _cts?.Dispose();
            _cts = null;
        }
    }

    private async Task RunPipeLoopAsync(CancellationToken ct)
    {
        var security = BuildPipeSecurity(_allowedUserSid);

        while (!ct.IsCancellationRequested)
        {
            NamedPipeServerStream? server = null;
            try
            {
                server = NamedPipeServerStreamAcl.Create(
                    PipeProtocol.PipeName,
                    PipeDirection.InOut,
                    maxNumberOfServerInstances: 4,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous,
                    inBufferSize: 1024,
                    outBufferSize: 1024,
                    security);

                await server.WaitForConnectionAsync(ct).ConfigureAwait(false);
                await HandleClientAsync(server, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch
            {
                if (!ct.IsCancellationRequested)
                {
                    await Task.Delay(150, ct).ConfigureAwait(false);
                }
            }
            finally
            {
                if (server is not null)
                {
                    await server.DisposeAsync().ConfigureAwait(false);
                }
            }
        }
    }

    private static async Task HandleClientAsync(NamedPipeServerStream server, CancellationToken ct)
    {
        using var reader = new StreamReader(server, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
        using var writer = new StreamWriter(server, new UTF8Encoding(false), leaveOpen: true)
        {
            AutoFlush = true,
            NewLine = "\n",
        };

        var line = await reader.ReadLineAsync(ct).ConfigureAwait(false);
        string response;
        if (!PipeProtocol.TryParseCommand(line, out var command))
        {
            response = "err:invalid command";
        }
        else
        {
            try
            {
                response = HostsBlocker.ApplyHostsActionLocally(command);
            }
            catch (Exception ex)
            {
                response = "err:" + ex.Message.Replace('\r', ' ').Replace('\n', ' ');
            }
        }

        await writer.WriteLineAsync(response.AsMemory(), ct).ConfigureAwait(false);
        await writer.FlushAsync(ct).ConfigureAwait(false);
        server.WaitForPipeDrain();
    }

    private static PipeSecurity BuildPipeSecurity(SecurityIdentifier allowedUserSid)
    {
        var security = new PipeSecurity();
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
            PipeAccessRights.FullControl,
            AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
            PipeAccessRights.FullControl,
            AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(
            allowedUserSid,
            PipeAccessRights.ReadWrite,
            AccessControlType.Allow));
        return security;
    }
}
