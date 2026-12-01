using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.ServiceProcess;
using Birdcage.Core;

namespace Birdcage.Helper;

internal static class ServiceInstaller
{
    private static readonly string InstallRoot =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Birdcage", "Helper");

    public static void InstallAndStart(SecurityIdentifier allowedUserSid)
    {
        StopAndDeleteIfExists();

        Directory.CreateDirectory(InstallRoot);
        CopyHelperFilesToProgramFiles();

        var installedExe = Path.Combine(InstallRoot, "Birdcage.Helper.exe");
        var commandLine = $"\"{installedExe}\" --run-service {allowedUserSid.Value}";

        var scm = OpenSCManager(null, null, ScManagerAllAccess);
        if (scm == IntPtr.Zero)
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Failed to open Service Control Manager.");
        }

        try
        {
            var svc = CreateService(
                scm,
                PipeProtocol.ServiceName,
                PipeProtocol.ServiceDisplayName,
                ServiceAllAccess,
                ServiceWin32OwnProcess,
                ServiceAutoStart,
                ServiceErrorNormal,
                commandLine,
                null,
                IntPtr.Zero,
                null,
                null,
                null);

            if (svc == IntPtr.Zero)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Failed to create BirdcageHosts Windows service.");
            }

            try
            {
                var desc = new ServiceDescriptionStruct
                {
                    lpDescription = Marshal.StringToHGlobalUni(PipeProtocol.ServiceDescription),
                };
                try
                {
                    _ = ChangeServiceConfig2(svc, ServiceConfigDescription, ref desc);
                }
                finally
                {
                    Marshal.FreeHGlobal(desc.lpDescription);
                }

                if (!StartService(svc, 0, null))
                {
                    var err = Marshal.GetLastWin32Error();
                    if (err != ErrorServiceAlreadyRunning)
                    {
                        throw new Win32Exception(err, "Failed to start BirdcageHosts Windows service.");
                    }
                }
            }
            finally
            {
                CloseServiceHandle(svc);
            }
        }
        finally
        {
            CloseServiceHandle(scm);
        }

        using var controller = new ServiceController(PipeProtocol.ServiceName);
        controller.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(10));
    }

    public static void Uninstall()
    {
        StopAndDeleteIfExists();

        try
        {
            if (Directory.Exists(InstallRoot))
            {
                Directory.Delete(InstallRoot, recursive: true);
            }

            var parent = Path.GetDirectoryName(InstallRoot);
            if (!string.IsNullOrEmpty(parent)
                && Directory.Exists(parent)
                && !Directory.EnumerateFileSystemEntries(parent).Any())
            {
                Directory.Delete(parent, recursive: false);
            }
        }
        catch
        {
            // Best-effort cleanup of Program Files helper folder.
        }
    }

    private static void CopyHelperFilesToProgramFiles()
    {
        var sourceDir = AppContext.BaseDirectory;
        var filesToCopy = new[]
        {
            "Birdcage.Helper.exe",
            "Birdcage.Helper.dll",
            "Birdcage.Helper.deps.json",
            "Birdcage.Helper.runtimeconfig.json",
            "Birdcage.Core.dll",
            "System.ServiceProcess.ServiceController.dll",
        };

        foreach (var name in filesToCopy)
        {
            var src = Path.Combine(sourceDir, name);
            if (!File.Exists(src))
            {
                continue;
            }

            var dst = Path.Combine(InstallRoot, name);
            if (string.Equals(Path.GetFullPath(src), Path.GetFullPath(dst), StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            File.Copy(src, dst, overwrite: true);
        }

        // Preserve Windows-specific RID assemblies (e.g. runtimes\win\lib\net10.0\System.ServiceProcess.ServiceController.dll)
        var runtimesSrc = Path.Combine(sourceDir, "runtimes", "win");
        if (Directory.Exists(runtimesSrc))
        {
            foreach (var srcFile in Directory.EnumerateFiles(runtimesSrc, "*", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(sourceDir, srcFile);
                var dstFile = Path.Combine(InstallRoot, rel);
                var dstDir = Path.GetDirectoryName(dstFile);
                if (!string.IsNullOrEmpty(dstDir))
                {
                    Directory.CreateDirectory(dstDir);
                }

                if (!string.Equals(Path.GetFullPath(srcFile), Path.GetFullPath(dstFile), StringComparison.OrdinalIgnoreCase))
                {
                    File.Copy(srcFile, dstFile, overwrite: true);
                }
            }
        }
    }

    private static void StopAndDeleteIfExists()
    {
        try
        {
            using var existing = new ServiceController(PipeProtocol.ServiceName);
            if (existing.Status is not (ServiceControllerStatus.Stopped or ServiceControllerStatus.StopPending))
            {
                existing.Stop();
            }

            existing.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(8));
        }
        catch
        {
            // Service may not exist yet.
        }

        var scm = OpenSCManager(null, null, ScManagerAllAccess);
        if (scm == IntPtr.Zero)
        {
            return;
        }

        try
        {
            var svc = OpenService(scm, PipeProtocol.ServiceName, ServiceAllAccess);
            if (svc != IntPtr.Zero)
            {
                try
                {
                    DeleteService(svc);
                }
                finally
                {
                    CloseServiceHandle(svc);
                }

                Thread.Sleep(400);
            }
        }
        finally
        {
            CloseServiceHandle(scm);
        }
    }

    private const uint ScManagerAllAccess = 0xF003F;
    private const uint ServiceAllAccess = 0xF01FF;
    private const uint ServiceWin32OwnProcess = 0x00000010;
    private const uint ServiceAutoStart = 0x00000002;
    private const uint ServiceErrorNormal = 0x00000001;
    private const uint ServiceConfigDescription = 1;
    private const int ErrorServiceAlreadyRunning = 1056;

    [StructLayout(LayoutKind.Sequential)]
    private struct ServiceDescriptionStruct
    {
        public IntPtr lpDescription;
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr OpenSCManager(string? machineName, string? databaseName, uint dwAccess);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateService(
        IntPtr hSCManager,
        string lpServiceName,
        string lpDisplayName,
        uint dwDesiredAccess,
        uint dwServiceType,
        uint dwStartType,
        uint dwErrorControl,
        string lpBinaryPathName,
        string? lpLoadOrderGroup,
        IntPtr lpdwTagId,
        string? lpDependencies,
        string? lpServiceStartName,
        string? lpPassword);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr OpenService(IntPtr hSCManager, string lpServiceName, uint dwDesiredAccess);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool StartService(IntPtr hService, int dwNumServiceArgs, string[]? lpServiceArgVectors);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool DeleteService(IntPtr hService);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool CloseServiceHandle(IntPtr hSCObject);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool ChangeServiceConfig2(IntPtr hService, uint dwInfoLevel, ref ServiceDescriptionStruct lpInfo);
}
