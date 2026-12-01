using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Windows.Threading;
using Birdcage.Core;
using Microsoft.Win32;

namespace Birdcage.App;

public enum StatusBannerKind
{
    Info,
    Success,
    Warning,
    Error,
}

public sealed record StatusBanner(StatusBannerKind Kind, string Text);

public sealed class AppController : INotifyPropertyChanged, IDisposable
{
    private const string StartupRegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string StartupValueName = "Birdcage";

    private readonly Dispatcher _dispatcher;
    private readonly BrowserWatchdog _watchdog;
    private readonly DispatcherTimer _tickTimer;
    private BlockedPageServer? _pageServer;

    private bool _isBlocked;
    private bool _isHelperInstalled;
    private bool _isBusy;
    private StatusBanner? _statusBanner;
    private DateTimeOffset _now = DateTimeOffset.UtcNow;

    public StateStore Store { get; }
    public HostsBlocker HostsBlocker { get; }

    public event PropertyChangedEventHandler? PropertyChanged;
    public event Action? StatusAppearanceChanged;
    public event Action? OpenGauntletRequested;

    public bool IsBlocked
    {
        get => _isBlocked;
        private set
        {
            if (SetField(ref _isBlocked, value))
            {
                OnPropertyChanged(nameof(RelockRemainingSeconds));
                StatusAppearanceChanged?.Invoke();
            }
        }
    }

    public bool IsHelperInstalled
    {
        get => _isHelperInstalled;
        private set => SetField(ref _isHelperInstalled, value);
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set => SetField(ref _isBusy, value);
    }

    public StatusBanner? StatusBanner
    {
        get => _statusBanner;
        set => SetField(ref _statusBanner, value);
    }

    public DateTimeOffset Now
    {
        get => _now;
        private set
        {
            if (SetField(ref _now, value))
            {
                OnPropertyChanged(nameof(RelockRemainingSeconds));
            }
        }
    }

    public double? RelockRemainingSeconds
    {
        get
        {
            if (IsBlocked || Store.RelockAt is not { } relockAt)
            {
                return null;
            }

            var remaining = (relockAt - Now).TotalSeconds;
            return remaining > 0 ? remaining : 0;
        }
    }

    public Uri BlockedPageUri => _pageServer?.BlockedUri ?? new Uri("http://127.0.0.1:48912/blocked");

    public bool LaunchAtStartup
    {
        get
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(StartupRegistryPath, writable: false);
                var val = key?.GetValue(StartupValueName) as string;
                return !string.IsNullOrWhiteSpace(val);
            }
            catch
            {
                return false;
            }
        }
        set
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(StartupRegistryPath, writable: true);
                if (key is null)
                {
                    return;
                }

                if (value)
                {
                    var exePath = Environment.ProcessPath;
                    if (!string.IsNullOrWhiteSpace(exePath))
                    {
                        key.SetValue(StartupValueName, $"\"{exePath}\"");
                    }
                }
                else
                {
                    key.DeleteValue(StartupValueName, throwOnMissingValue: false);
                }

                OnPropertyChanged();
            }
            catch
            {
            }
        }
    }

    public AppController(Dispatcher dispatcher, StateStore? store = null, HostsBlocker? hostsBlocker = null)
    {
        _dispatcher = dispatcher;
        Store = store ?? new StateStore();
        HostsBlocker = hostsBlocker ?? new HostsBlocker();
        _watchdog = new BrowserWatchdog();

        _isBlocked = HostsBlocker.IsCurrentlyBlocked();
        _isHelperInstalled = HostsBlocker.IsHelperInstalled();

        Store.StateChanged += () => _dispatcher.BeginInvoke(() => OnPropertyChanged(nameof(Store)));

        StartLocalServer();

        if (_isBlocked)
        {
            Store.RecordBlockStarted();
            StartWatchdog();
        }

        _tickTimer = new DispatcherTimer(DispatcherPriority.Normal, _dispatcher)
        {
            Interval = TimeSpan.FromSeconds(1),
        };
        _tickTimer.Tick += OnTick;
        _tickTimer.Start();
    }

    public void RequestOpenGauntlet() => OpenGauntletRequested?.Invoke();

    public void RefreshStatusFromDisk()
    {
        var blocked = HostsBlocker.IsCurrentlyBlocked();
        var helper = HostsBlocker.IsHelperInstalled();
        IsHelperInstalled = helper;

        if (blocked != IsBlocked)
        {
            IsBlocked = blocked;
            if (blocked)
            {
                Store.RecordBlockStarted();
                StartWatchdog();
            }
            else
            {
                _watchdog.Stop();
            }
        }
    }

    public async Task BlockNowAsync()
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        StatusBanner = null;

        try
        {
            await Task.Run(() => HostsBlocker.SetBlocked(true));
            IsBlocked = true;
            IsHelperInstalled = HostsBlocker.IsHelperInstalled();
            Store.RecordBlockStarted();
            StartWatchdog();
            StatusBanner = new StatusBanner(
                StatusBannerKind.Success,
                "X is in the cage. Go crush your goals.");
        }
        catch (Exception ex)
        {
            StatusBanner = new StatusBanner(StatusBannerKind.Error, ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task<(bool Success, string? ErrorMessage)> CompleteUnblockAsync(TimeSpan? relockAfter)
    {
        if (IsBusy)
        {
            return (false, "Busy updating hosts file...");
        }

        IsBusy = true;

        try
        {
            await Task.Run(() => HostsBlocker.SetBlocked(false));
            IsBlocked = false;
            _watchdog.Stop();
            Store.RecordUnblockCompleted(relockAfter);

            if (relockAfter is { } span)
            {
                var minutes = Math.Max(1, (int)Math.Round(span.TotalMinutes));
                StatusBanner = new StatusBanner(
                    StatusBannerKind.Warning,
                    $"Unblocked for {minutes} minutes. Cage slams shut automatically.");
            }
            else
            {
                StatusBanner = new StatusBanner(
                    StatusBannerKind.Warning,
                    Roasts.RandomFrom(Roasts.PartingShots));
            }

            StatusAppearanceChanged?.Invoke();
            return (true, null);
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task InstallHelperAsync()
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        StatusBanner = null;

        try
        {
            var installed = await Task.Run(() =>
            {
                HostsBlocker.InstallPrivilegedHelper();
                return HostsBlocker.IsHelperInstalled();
            });

            IsHelperInstalled = installed;
            StatusBanner = new StatusBanner(
                installed ? StatusBannerKind.Success : StatusBannerKind.Warning,
                installed
                    ? "1-click helper installed. Blocking is now instant."
                    : "Helper installed, but service pipe check failed.");
        }
        catch (Exception ex)
        {
            StatusBanner = new StatusBanner(StatusBannerKind.Error, ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task UninstallHelperAsync()
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        StatusBanner = null;

        try
        {
            await Task.Run(() => HostsBlocker.UninstallPrivilegedHelper());
            IsHelperInstalled = HostsBlocker.IsHelperInstalled();
            StatusBanner = new StatusBanner(
                StatusBannerKind.Info,
                "1-click helper service removed. Blocking will use UAC prompts.");
        }
        catch (Exception ex)
        {
            StatusBanner = new StatusBanner(StatusBannerKind.Error, ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    public void RecordGauntletStarted() => Store.RecordUnblockAttemptStarted();

    public void RecordGauntletAbandoned()
    {
        Store.RecordUnblockAttemptAbandoned();
        StatusBanner = new StatusBanner(
            StatusBannerKind.Success,
            Roasts.RandomFrom(Roasts.BailoutPraise));
    }

    public void OpenBlockedPreview()
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = BlockedPageUri.AbsoluteUri,
                UseShellExecute = true,
            });
        }
        catch
        {
        }
    }

    private void StartLocalServer()
    {
        var server = new BlockedPageServer(
            snapshotProvider: () => Store.Snapshot(IsBlocked),
            onToggleGoal: id => _dispatcher.BeginInvoke(() => Store.ToggleGoal(id)));

        try
        {
            server.Start();
            _pageServer = server;
        }
        catch
        {
            StatusBanner = new StatusBanner(
                StatusBannerKind.Warning,
                "Local focus page server failed to start.");
        }
    }

    private void StartWatchdog()
    {
        var url = BlockedPageUri;
        _watchdog.Start(
            redirectUrlProvider: () => url,
            onResult: result =>
            {
                if (result.RedirectedCount > 0)
                {
                    _dispatcher.BeginInvoke(() => Store.RecordPeekBlocked(result.RedirectedCount));
                }
            });
    }

    private void OnTick(object? sender, EventArgs e)
    {
        Now = DateTimeOffset.UtcNow;

        if (!IsBlocked && Store.RelockAt is { } relockAt)
        {
            if (Now >= relockAt)
            {
                Store.ClearRelockTimer();
                _ = BlockNowAsync();
            }
            else
            {
                StatusAppearanceChanged?.Invoke();
            }
        }
    }

    public void Dispose()
    {
        _tickTimer.Stop();
        _watchdog.Dispose();
        _pageServer?.Dispose();
    }

    private bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
