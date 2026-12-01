using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Automation;

namespace Birdcage.Core;

public sealed record WatchdogSweepResult(int RedirectedCount);

/// <summary>
/// Watches running Windows browsers (Chrome, Edge, Brave, Arc, Vivaldi, Opera, Firefox, Zen)
/// via Win32 SetWinEventHook (instant Alt-Tab / tab-switch detection) plus a 900ms fallback sweep,
/// redirecting any active X/Twitter tab to the local Birdcage focus page.
/// </summary>
public sealed class BrowserWatchdog : IDisposable
{
    private static readonly HashSet<string> SupportedBrowserProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "chrome",
        "msedge",
        "brave",
        "arc",
        "vivaldi",
        "opera",
        "chromium",
        "thorium",
        "firefox",
        "zen",
        "floorp",
        "waterfox",
    };

    private static readonly HashSet<string> KnownAddressBarAutomationIds = new(StringComparer.OrdinalIgnoreCase)
    {
        "view_1022",      // Chromium OmniboxViewViews
        "addressEditBox", // Edge / legacy
        "urlbar-input",   // Firefox / Zen
    };

    private readonly object _lifecycleGate = new();
    private readonly ConcurrentDictionary<IntPtr, DateTimeOffset> _recentRedirects = new();
    private readonly ConcurrentDictionary<int, string?> _processNameCache = new();
    private readonly BlockingCollection<IntPtr> _inspectQueue = new(boundedCapacity: 64);

    private Func<Uri>? _redirectUrlProvider;
    private Action<WatchdogSweepResult>? _onResult;
    private CancellationTokenSource? _cts;
    private Thread? _hookThread;
    private Thread? _workerThread;
    private System.Threading.Timer? _sweepTimer;
    private uint _hookThreadId;
    private WinEventDelegate? _winEventDelegate;
    private int _isSweeping;

    public void Start(Func<Uri> redirectUrlProvider, Action<WatchdogSweepResult> onResult)
    {
        Stop();

        lock (_lifecycleGate)
        {
            _redirectUrlProvider = redirectUrlProvider;
            _onResult = onResult;
            _cts = new CancellationTokenSource();
            var ct = _cts.Token;

            _workerThread = new Thread(() => WorkerLoop(ct))
            {
                Name = "Birdcage.BrowserWatchdog.Worker",
                IsBackground = true,
            };
            _workerThread.SetApartmentState(ApartmentState.STA);
            _workerThread.Start();

            _hookThread = new Thread(() => HookMessageLoop(ct))
            {
                Name = "Birdcage.BrowserWatchdog.Hook",
                IsBackground = true,
            };
            _hookThread.SetApartmentState(ApartmentState.STA);
            _hookThread.Start();

            _sweepTimer = new System.Threading.Timer(_ => TriggerFullSweep(), null, TimeSpan.FromMilliseconds(250), TimeSpan.FromMilliseconds(900));
        }
    }

    public void Stop()
    {
        lock (_lifecycleGate)
        {
            _sweepTimer?.Dispose();
            _sweepTimer = null;

            try
            {
                _cts?.Cancel();
            }
            catch
            {
            }

            if (_hookThreadId != 0)
            {
                PostThreadMessage(_hookThreadId, WmQuit, IntPtr.Zero, IntPtr.Zero);
                _hookThreadId = 0;
            }

            _hookThread = null;
            _workerThread = null;
            _winEventDelegate = null;
            _cts?.Dispose();
            _cts = null;

            while (_inspectQueue.TryTake(out _))
            {
            }
        }
    }

    public void Dispose()
    {
        Stop();
        _inspectQueue.Dispose();
    }

    private void HookMessageLoop(CancellationToken ct)
    {
        _hookThreadId = GetCurrentThreadId();
        _winEventDelegate = OnWinEvent;

        var fgHook = SetWinEventHook(
            EventSystemForeground,
            EventSystemForeground,
            IntPtr.Zero,
            _winEventDelegate,
            0,
            0,
            WinEventOutOfContext | WinEventSkipOwnProcess);

        var nameHook = SetWinEventHook(
            EventObjectNameChange,
            EventObjectNameChange,
            IntPtr.Zero,
            _winEventDelegate,
            0,
            0,
            WinEventOutOfContext | WinEventSkipOwnProcess);

        try
        {
            while (!ct.IsCancellationRequested && GetMessage(out var msg, IntPtr.Zero, 0, 0) > 0)
            {
                TranslateMessage(ref msg);
                DispatchMessage(ref msg);
            }
        }
        finally
        {
            if (fgHook != IntPtr.Zero)
            {
                UnhookWinEvent(fgHook);
            }

            if (nameHook != IntPtr.Zero)
            {
                UnhookWinEvent(nameHook);
            }
        }
    }

    private void OnWinEvent(
        IntPtr hWinEventHook,
        uint eventType,
        IntPtr hwnd,
        int idObject,
        int idChild,
        uint dwEventThread,
        uint dwmsEventTime)
    {
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        // For name changes, only care about top-level window title changes (OBJID_WINDOW == 0).
        if (eventType == EventObjectNameChange && idObject != 0)
        {
            return;
        }

        if (!IsVisibleBrowserWindow(hwnd, out _))
        {
            return;
        }

        _inspectQueue.TryAdd(hwnd);
    }

    private void TriggerFullSweep()
    {
        if (Interlocked.Exchange(ref _isSweeping, 1) == 1)
        {
            return;
        }

        try
        {
            var windows = new List<IntPtr>();
            EnumWindows((hwnd, lParam) =>
            {
                if (IsVisibleBrowserWindow(hwnd, out _))
                {
                    windows.Add(hwnd);
                }

                return true;
            }, IntPtr.Zero);

            foreach (var hwnd in windows)
            {
                _inspectQueue.TryAdd(hwnd);
            }
        }
        catch
        {
            // Keep sweeping even if a window disappears mid-enumeration.
        }
        finally
        {
            Interlocked.Exchange(ref _isSweeping, 0);
        }
    }

    private void WorkerLoop(CancellationToken ct)
    {
        try
        {
            foreach (var hwnd in _inspectQueue.GetConsumingEnumerable(ct))
            {
                try
                {
                    InspectAndRedirectWindow(hwnd);
                }
                catch
                {
                    // Ignore transient UIA / closed-window exceptions.
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (ObjectDisposedException)
        {
        }
    }

    private void InspectAndRedirectWindow(IntPtr hwnd)
    {
        var provider = _redirectUrlProvider;
        if (provider is null || !IsVisibleBrowserWindow(hwnd, out var processName))
        {
            return;
        }

        var now = DateTimeOffset.UtcNow;
        if (_recentRedirects.TryGetValue(hwnd, out var lastTime) && (now - lastTime).TotalMilliseconds < 1500)
        {
            return;
        }

        var redirectUrl = provider().AbsoluteUri;
        AutomationElement? root;
        try
        {
            root = AutomationElement.FromHandle(hwnd);
        }
        catch
        {
            return;
        }

        if (root is null)
        {
            return;
        }

        var addressBar = FindAddressBar(root);
        if (addressBar is not null)
        {
            if (addressBar.TryGetCurrentPattern(ValuePattern.Pattern, out var patternObj)
                && patternObj is ValuePattern valuePattern)
            {
                var currentValue = valuePattern.Current.Value;
                if (!URLMatcher.IsBlockedOmniboxText(currentValue))
                {
                    return;
                }

                _recentRedirects[hwnd] = now;
                if (RedirectAddressBar(hwnd, addressBar, valuePattern, redirectUrl))
                {
                    _onResult?.Invoke(new WatchdogSweepResult(1));
                }
            }

            return;
        }

        // Fallback for chromeless PWA / --app X windows (no address bar, title ends with " / X").
        var title = GetWindowTitle(hwnd);
        if (IsLikelyXPwaTitle(title) && IsChromiumProcess(processName))
        {
            _recentRedirects[hwnd] = now;
            ShowWindow(hwnd, SwMinimize);
            OpenFocusPage(redirectUrl);
            _onResult?.Invoke(new WatchdogSweepResult(1));
        }
    }

    private static AutomationElement? FindAddressBar(AutomationElement root)
    {
        // Walk browser chrome only; skip ControlType.Document subtrees so we never inspect
        // web page inputs and stay super fast.
        var walker = TreeWalker.ControlViewWalker;
        var queue = new Queue<(AutomationElement Element, int Depth)>();
        queue.Enqueue((root, 0));

        AutomationElement? fallbackCandidate = null;
        var visited = 0;

        while (queue.Count > 0 && visited < 220)
        {
            var (current, depth) = queue.Dequeue();
            visited++;

            ControlType? controlType;
            try
            {
                controlType = current.Current.ControlType;
            }
            catch
            {
                continue;
            }

            if (controlType == ControlType.Document)
            {
                continue;
            }

            if (controlType == ControlType.Edit)
            {
                try
                {
                    var automationId = current.Current.AutomationId ?? string.Empty;
                    var name = current.Current.Name ?? string.Empty;

                    if (KnownAddressBarAutomationIds.Contains(automationId)
                        || name.Contains("Address and search bar", StringComparison.OrdinalIgnoreCase)
                        || name.Contains("Address bar", StringComparison.OrdinalIgnoreCase)
                        || name.Contains("Search with", StringComparison.OrdinalIgnoreCase)
                        || name.Contains("enter address", StringComparison.OrdinalIgnoreCase))
                    {
                        return current;
                    }

                    if (fallbackCandidate is null
                        && current.TryGetCurrentPattern(ValuePattern.Pattern, out var pat)
                        && pat is ValuePattern vp
                        && URLMatcher.IsBlockedOmniboxText(vp.Current.Value))
                    {
                        fallbackCandidate = current;
                    }
                }
                catch
                {
                }

                continue;
            }

            if (depth >= 8)
            {
                continue;
            }

            try
            {
                var child = walker.GetFirstChild(current);
                while (child is not null)
                {
                    queue.Enqueue((child, depth + 1));
                    child = walker.GetNextSibling(child);
                }
            }
            catch
            {
            }
        }

        return fallbackCandidate;
    }

    private static bool RedirectAddressBar(
        IntPtr browserHwnd,
        AutomationElement addressBar,
        ValuePattern valuePattern,
        string redirectUrl)
    {
        var previousForeground = GetForegroundWindow();
        var wasForeground = previousForeground == browserHwnd;

        try
        {
            if (!wasForeground)
            {
                SetForegroundWindow(browserHwnd);
                Thread.Sleep(35);
            }

            try
            {
                addressBar.SetFocus();
            }
            catch
            {
                SendCtrlL();
                Thread.Sleep(25);
            }

            valuePattern.SetValue(redirectUrl);
            Thread.Sleep(25);
            SendEnterKey();

            if (!wasForeground && previousForeground != IntPtr.Zero && IsWindow(previousForeground))
            {
                Thread.Sleep(45);
                SetForegroundWindow(previousForeground);
            }

            return true;
        }
        catch
        {
            return false;
        }
    }

    private static void OpenFocusPage(string redirectUrl)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = redirectUrl,
                UseShellExecute = true,
            });
        }
        catch
        {
        }
    }

    private bool IsVisibleBrowserWindow(IntPtr hwnd, out string processName)
    {
        processName = string.Empty;
        if (!IsWindowVisible(hwnd) || IsIconic(hwnd))
        {
            return false;
        }

        GetWindowThreadProcessId(hwnd, out var pid);
        if (pid == 0)
        {
            return false;
        }

        var name = _processNameCache.GetOrAdd((int)pid, static id =>
        {
            try
            {
                using var proc = Process.GetProcessById(id);
                return proc.ProcessName;
            }
            catch
            {
                return null;
            }
        });

        if (string.IsNullOrEmpty(name) || !SupportedBrowserProcesses.Contains(name))
        {
            return false;
        }

        processName = name;
        return true;
    }

    private static bool IsChromiumProcess(string processName) =>
        processName.Equals("chrome", StringComparison.OrdinalIgnoreCase)
        || processName.Equals("msedge", StringComparison.OrdinalIgnoreCase)
        || processName.Equals("brave", StringComparison.OrdinalIgnoreCase)
        || processName.Equals("arc", StringComparison.OrdinalIgnoreCase)
        || processName.Equals("vivaldi", StringComparison.OrdinalIgnoreCase)
        || processName.Equals("opera", StringComparison.OrdinalIgnoreCase);

    private static bool IsLikelyXPwaTitle(string title)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return false;
        }

        var t = title.Trim();
        return t.EndsWith(" / X", StringComparison.Ordinal)
            || t.EndsWith(" / Twitter", StringComparison.Ordinal)
            || t.Equals("X", StringComparison.Ordinal);
    }

    private static string GetWindowTitle(IntPtr hwnd)
    {
        var len = GetWindowTextLength(hwnd);
        if (len <= 0)
        {
            return string.Empty;
        }

        var sb = new StringBuilder(len + 1);
        _ = GetWindowText(hwnd, sb, sb.Capacity);
        return sb.ToString();
    }

    private static void SendEnterKey()
    {
        var inputs = new INPUT[]
        {
            new()
            {
                type = InputKeyboard,
                U = new InputUnion { ki = new KEYBDINPUT { wVk = VkReturn } },
            },
            new()
            {
                type = InputKeyboard,
                U = new InputUnion { ki = new KEYBDINPUT { wVk = VkReturn, dwFlags = KeyEventfKeyUp } },
            },
        };
        _ = SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
    }

    private static void SendCtrlL()
    {
        var inputs = new INPUT[]
        {
            new() { type = InputKeyboard, U = new InputUnion { ki = new KEYBDINPUT { wVk = VkControl } } },
            new() { type = InputKeyboard, U = new InputUnion { ki = new KEYBDINPUT { wVk = VkL } } },
            new() { type = InputKeyboard, U = new InputUnion { ki = new KEYBDINPUT { wVk = VkL, dwFlags = KeyEventfKeyUp } } },
            new() { type = InputKeyboard, U = new InputUnion { ki = new KEYBDINPUT { wVk = VkControl, dwFlags = KeyEventfKeyUp } } },
        };
        _ = SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
    }

    private const uint EventSystemForeground = 0x0003;
    private const uint EventObjectNameChange = 0x800C;
    private const uint WinEventOutOfContext = 0x0000;
    private const uint WinEventSkipOwnProcess = 0x0002;
    private const uint WmQuit = 0x0012;
    private const int SwMinimize = 6;
    private const uint InputKeyboard = 1;
    private const uint KeyEventfKeyUp = 0x0002;
    private const ushort VkReturn = 0x0D;
    private const ushort VkControl = 0x11;
    private const ushort VkL = 0x4C;

    private delegate void WinEventDelegate(
        IntPtr hWinEventHook,
        uint eventType,
        IntPtr hwnd,
        int idObject,
        int idChild,
        uint dwEventThread,
        uint dwmsEventTime);

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct MSG
    {
        public IntPtr hwnd;
        public uint message;
        public IntPtr wParam;
        public IntPtr lParam;
        public uint time;
        public int ptX;
        public int ptY;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT
    {
        public uint type;
        public InputUnion U;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)]
        public MOUSEINPUT mi;
        [FieldOffset(0)]
        public KEYBDINPUT ki;
        [FieldOffset(0)]
        public HARDWAREINPUT hi;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT
    {
        public int dx;
        public int dy;
        public uint mouseData;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT
    {
        public ushort wVk;
        public ushort wScan;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HARDWAREINPUT
    {
        public uint uMsg;
        public ushort wParamL;
        public ushort wParamH;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(
        uint eventMin,
        uint eventMax,
        IntPtr hmodWinEventProc,
        WinEventDelegate lpfnWinEventProc,
        uint idProcess,
        uint idThread,
        uint dwFlags);

    [DllImport("user32.dll")]
    private static extern bool UnhookWinEvent(IntPtr hWinEventHook);

    [DllImport("user32.dll")]
    private static extern sbyte GetMessage(out MSG lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax);

    [DllImport("user32.dll")]
    private static extern bool TranslateMessage(ref MSG lpMsg);

    [DllImport("user32.dll")]
    private static extern IntPtr DispatchMessage(ref MSG lpMsg);

    [DllImport("user32.dll")]
    private static extern bool PostThreadMessage(uint idThread, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextLength(IntPtr hWnd);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);
}
