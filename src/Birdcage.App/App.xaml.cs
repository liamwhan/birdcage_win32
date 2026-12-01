using System.Drawing;
using System.Windows;
using Birdcage.App.Views;
using Birdcage.Core;
using Forms = System.Windows.Forms;

namespace Birdcage.App;

public partial class App : System.Windows.Application
{
    private const string SingleInstanceMutexName = @"Local\BirdcageWin32_SingleInstance_Mutex";
    private const string ShowPopoverEventName = @"Local\BirdcageWin32_ShowPopover_Event";

    private Mutex? _singleInstanceMutex;
    private EventWaitHandle? _showPopoverEvent;
    private CancellationTokenSource? _signalListenerCts;

    private AppController? _controller;
    private Forms.NotifyIcon? _notifyIcon;
    private Icon? _currentTrayIcon;
    private TrayPopoverWindow? _popoverWindow;
    private UnblockGauntletWindow? _gauntletWindow;
    private Forms.ToolStripMenuItem? _quitMenuItem;
    private Forms.ToolStripMenuItem? _startupMenuItem;
    private DateTime _lastPopoverClosedUtc = DateTime.MinValue;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstanceMutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out var createdNew);
        if (!createdNew)
        {
            // Signal the running instance to show its tray popover, then exit cleanly.
            try
            {
                using var evt = EventWaitHandle.OpenExisting(ShowPopoverEventName);
                evt.Set();
            }
            catch
            {
            }

            Shutdown();
            return;
        }

        _showPopoverEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowPopoverEventName);
        StartSecondInstanceListener();

        _controller = new AppController(Dispatcher);
        _controller.StatusAppearanceChanged += UpdateTrayAppearance;
        _controller.OpenGauntletRequested += OpenGauntletWindow;

        InitializeTrayIcon();
        UpdateTrayAppearance();

        // Show popover briefly on fresh launch so the user immediately knows Birdcage is live.
        Dispatcher.BeginInvoke(ShowPopover);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            _signalListenerCts?.Cancel();
            _showPopoverEvent?.Set();
            _showPopoverEvent?.Dispose();
        }
        catch
        {
        }

        if (_notifyIcon is not null)
        {
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
            _notifyIcon = null;
        }

        _currentTrayIcon?.Dispose();
        _currentTrayIcon = null;

        _controller?.Dispose();
        _controller = null;

        try
        {
            _singleInstanceMutex?.ReleaseMutex();
            _singleInstanceMutex?.Dispose();
        }
        catch
        {
        }

        base.OnExit(e);
    }

    private void StartSecondInstanceListener()
    {
        _signalListenerCts = new CancellationTokenSource();
        var ct = _signalListenerCts.Token;
        Task.Run(() =>
        {
            while (!ct.IsCancellationRequested && _showPopoverEvent is not null)
            {
                _showPopoverEvent.WaitOne();
                if (ct.IsCancellationRequested)
                {
                    break;
                }

                Dispatcher.BeginInvoke(ShowPopover);
            }
        }, ct);
    }

    private void InitializeTrayIcon()
    {
        var menu = new Forms.ContextMenuStrip();

        var openItem = new Forms.ToolStripMenuItem("Open Birdcage");
        openItem.Click += (_, _) => Dispatcher.BeginInvoke(ShowPopover);
        menu.Items.Add(openItem);

        var focusPageItem = new Forms.ToolStripMenuItem("Open Focus Page");
        focusPageItem.Click += (_, _) => Dispatcher.BeginInvoke(() => _controller?.OpenBlockedPreview());
        menu.Items.Add(focusPageItem);

        menu.Items.Add(new Forms.ToolStripSeparator());

        _startupMenuItem = new Forms.ToolStripMenuItem("Launch at Windows Startup")
        {
            CheckOnClick = true,
            Checked = _controller?.LaunchAtStartup ?? false,
        };
        _startupMenuItem.Click += (_, _) =>
        {
            if (_controller is not null && _startupMenuItem is not null)
            {
                _controller.LaunchAtStartup = _startupMenuItem.Checked;
            }
        };
        menu.Items.Add(_startupMenuItem);

        menu.Items.Add(new Forms.ToolStripSeparator());

        _quitMenuItem = new Forms.ToolStripMenuItem("Quit Birdcage");
        _quitMenuItem.Click += (_, _) => Dispatcher.BeginInvoke(TryQuitApplication);
        menu.Items.Add(_quitMenuItem);

        menu.Opening += (_, _) =>
        {
            if (_controller is null)
            {
                return;
            }

            if (_startupMenuItem is not null)
            {
                _startupMenuItem.Checked = _controller.LaunchAtStartup;
            }

            if (_quitMenuItem is not null)
            {
                _quitMenuItem.Text = _controller.IsBlocked
                    ? "Quit locked while caged"
                    : "Quit Birdcage";
            }
        };

        _notifyIcon = new Forms.NotifyIcon
        {
            Visible = true,
            ContextMenuStrip = menu,
        };
        _notifyIcon.MouseUp += (_, args) =>
        {
            if (args.Button == Forms.MouseButtons.Left)
            {
                Dispatcher.BeginInvoke(TogglePopover);
            }
        };
    }

    private void UpdateTrayAppearance()
    {
        if (_notifyIcon is null || _controller is null)
        {
            return;
        }

        var isBlocked = _controller.IsBlocked;
        var remaining = _controller.RelockRemainingSeconds;
        var isPassActive = !isBlocked && remaining is > 0;

        var nextIcon = TrayIconRenderer.CreateIcon(isBlocked, isPassActive);
        _notifyIcon.Icon = nextIcon;
        _currentTrayIcon?.Dispose();
        _currentTrayIcon = nextIcon;

        string tooltip;
        if (isPassActive && remaining is { } rem)
        {
            tooltip = $"Birdcage — pass ({DurationFormatter.Countdown(rem)} left)";
        }
        else if (isBlocked)
        {
            tooltip = "Birdcage — X / Twitter is CAGED";
        }
        else
        {
            tooltip = "Birdcage — X / Twitter is unblocked";
        }

        // NotifyIcon.Text max length is 63 characters on older Win32 structs.
        _notifyIcon.Text = tooltip.Length > 63 ? tooltip[..63] : tooltip;
    }

    private void TogglePopover()
    {
        if (_popoverWindow is { IsVisible: true })
        {
            _popoverWindow.Hide();
            return;
        }

        // Clicking the tray icon while the popover was open triggers Deactivated right before MouseUp;
        // suppress immediate reopen within 220ms so left-click acts as a clean toggle.
        if ((DateTime.UtcNow - _lastPopoverClosedUtc).TotalMilliseconds < 220)
        {
            return;
        }

        ShowPopover();
    }

    private void ShowPopover()
    {
        if (_controller is null)
        {
            return;
        }

        _controller.RefreshStatusFromDisk();
        UpdateTrayAppearance();

        if (_popoverWindow is null)
        {
            _popoverWindow = new TrayPopoverWindow(_controller, TryQuitApplication);
            _popoverWindow.PopoverHidden += () => _lastPopoverClosedUtc = DateTime.UtcNow;
        }

        _popoverWindow.ShowNearTray();
    }

    private void OpenGauntletWindow()
    {
        if (_controller is null)
        {
            return;
        }

        _popoverWindow?.Hide();

        if (_gauntletWindow is { IsVisible: true })
        {
            _gauntletWindow.Activate();
            return;
        }

        _controller.RecordGauntletStarted();

        var window = new UnblockGauntletWindow(_controller);
        window.Closed += (_, _) => _gauntletWindow = null;
        _gauntletWindow = window;
        window.Show();
        window.Activate();
    }

    public void TryQuitApplication()
    {
        if (_controller is { IsBlocked: true })
        {
            NativeMethods.BeepWarning();
            _controller.StatusBanner = new StatusBanner(
                StatusBannerKind.Warning,
                "Quit? Nice try, coward. Unblock properly through the Walk of Shame.");
            ShowPopover();
            return;
        }

        _gauntletWindow?.Close();
        _popoverWindow?.AllowCloseAndClose();
        Shutdown();
    }
}
