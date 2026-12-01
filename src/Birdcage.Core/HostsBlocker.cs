using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;

namespace Birdcage.Core;

public sealed class HostsBlockerException : Exception
{
    public bool IsCancelled { get; }

    public HostsBlockerException(string message, bool isCancelled = false, Exception? inner = null)
        : base(message, inner)
    {
        IsCancelled = isCancelled;
    }
}

public sealed class HostsBlocker
{
    private const int ErrorCancelled = 1223;
    private readonly string _helperExecutablePath;

    public static string HostsPath =>
        Path.Combine(Environment.SystemDirectory, "drivers", "etc", "hosts");

    public HostsBlocker(string? helperExecutablePath = null)
    {
        _helperExecutablePath = helperExecutablePath
            ?? Path.Combine(AppContext.BaseDirectory, "Birdcage.Helper.exe");
    }

    public bool IsCurrentlyBlocked()
    {
        try
        {
            if (!File.Exists(HostsPath))
            {
                return false;
            }

            var content = File.ReadAllText(HostsPath, Encoding.UTF8);
            return HostsFileEditor.IsBlocked(content);
        }
        catch
        {
            return false;
        }
    }

    public bool IsHelperInstalled()
    {
        try
        {
            var response = SendPipeCommand(HelperCommand.Status, timeoutMs: 300);
            return response is "blocked" or "unblocked";
        }
        catch
        {
            return false;
        }
    }

    public void SetBlocked(bool blocked)
    {
        var cmd = blocked ? HelperCommand.Block : HelperCommand.Unblock;
        if (IsHelperInstalled())
        {
            var response = SendPipeCommand(cmd, timeoutMs: 4000);
            if (response != "ok")
            {
                throw new HostsBlockerException(
                    response.StartsWith("err:", StringComparison.Ordinal)
                        ? response[4..].Trim()
                        : $"Helper returned unexpected response: {response}");
            }

            return;
        }

        RunElevatedHelper($"--action {PipeProtocol.CommandToWire(cmd)}");
    }

    public void InstallPrivilegedHelper()
    {
        var sid = GetCurrentUserSid();
        RunElevatedHelper($"--install-service {sid}");
    }

    public void UninstallPrivilegedHelper()
    {
        RunElevatedHelper("--uninstall-service");
    }

    public static string GetCurrentUserSid()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return identity.User?.Value
            ?? throw new HostsBlockerException("Unable to determine current Windows user SID.");
    }

    private static string SendPipeCommand(HelperCommand command, int timeoutMs)
    {
        using var client = new NamedPipeClientStream(
            ".",
            PipeProtocol.PipeName,
            PipeDirection.InOut,
            PipeOptions.None);

        client.Connect(timeoutMs);

        using var writer = new StreamWriter(client, new UTF8Encoding(false), leaveOpen: true)
        {
            AutoFlush = true,
            NewLine = "\n",
        };
        using var reader = new StreamReader(client, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, leaveOpen: true);

        writer.WriteLine(PipeProtocol.CommandToWire(command));
        var line = reader.ReadLine();
        return (line ?? string.Empty).Trim();
    }

    private void RunElevatedHelper(string arguments)
    {
        if (!File.Exists(_helperExecutablePath))
        {
            throw new HostsBlockerException($"Helper executable not found at {_helperExecutablePath}");
        }

        var psi = new ProcessStartInfo
        {
            FileName = _helperExecutablePath,
            Arguments = arguments,
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden,
        };

        try
        {
            using var process = Process.Start(psi)
                ?? throw new HostsBlockerException("Failed to launch elevated helper process.");
            process.WaitForExit();
            if (process.ExitCode != 0)
            {
                throw new HostsBlockerException($"Elevated hosts update failed (exit code {process.ExitCode}).");
            }
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == ErrorCancelled)
        {
            throw new HostsBlockerException("Admin authorization was cancelled.", isCancelled: true, inner: ex);
        }
        catch (HostsBlockerException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new HostsBlockerException($"Failed to update Windows hosts file: {ex.Message}", inner: ex);
        }
    }

    /// <summary>
    /// Executes block/unblock/status directly on the local machine (must be called with Administrator/SYSTEM rights).
    /// </summary>
    public static string ApplyHostsActionLocally(HelperCommand command, string? hostsFilePath = null)
    {
        var path = hostsFilePath ?? HostsPath;

        if (command == HelperCommand.Status)
        {
            if (!File.Exists(path))
            {
                return "unblocked";
            }

            var existing = ReadFileWithRetry(path);
            return HostsFileEditor.IsBlocked(existing) ? "blocked" : "unblocked";
        }

        var current = File.Exists(path) ? ReadFileWithRetry(path) : string.Empty;
        var updated = command == HelperCommand.Block
            ? HostsFileEditor.ApplyingBlock(current)
            : HostsFileEditor.RemovingBlock(current);

        // Write in-place with retries so Windows hosts file NTFS ACLs are preserved
        // and transient Windows Defender scans do not fail the update.
        WriteFileWithRetry(path, updated);
        FlushDnsCache();
        return "ok";
    }

    private static string ReadFileWithRetry(string path)
    {
        Exception? last = null;
        for (var attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                return File.ReadAllText(path, Encoding.UTF8);
            }
            catch (IOException ex)
            {
                last = ex;
                Thread.Sleep(60 * (attempt + 1));
            }
        }

        throw last ?? new IOException($"Unable to read {path}");
    }

    private static void WriteFileWithRetry(string path, string content)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        Exception? last = null;
        for (var attempt = 0; attempt < 6; attempt++)
        {
            try
            {
                if (File.Exists(path))
                {
                    var attrs = File.GetAttributes(path);
                    if ((attrs & FileAttributes.ReadOnly) != 0)
                    {
                        File.SetAttributes(path, attrs & ~FileAttributes.ReadOnly);
                    }
                }

                File.WriteAllText(path, content, utf8NoBom);
                return;
            }
            catch (IOException ex)
            {
                last = ex;
                Thread.Sleep(80 * (attempt + 1));
            }
        }

        throw last ?? new IOException($"Unable to write {path}");
    }

    private static void FlushDnsCache()
    {
        try
        {
            DnsFlushResolverCache();
        }
        catch
        {
            // Fallback to ipconfig /flushdns below.
        }

        try
        {
            using var proc = Process.Start(new ProcessStartInfo
            {
                FileName = Path.Combine(Environment.SystemDirectory, "ipconfig.exe"),
                Arguments = "/flushdns",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            });
            proc?.WaitForExit(3000);
        }
        catch
        {
            // Best-effort DNS cache flush.
        }
    }

    [DllImport("dnsapi.dll", EntryPoint = "DnsFlushResolverCache")]
    private static extern uint DnsFlushResolverCache();
}
