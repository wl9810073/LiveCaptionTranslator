using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Automation;

namespace LiveCaptionTranslator.Core;

public enum CaptionReadStatus
{
    /// <summary>The caption text element was read. Text may be empty when no one is speaking.</summary>
    Text,

    /// <summary>No Live Captions window could be found. It is probably turned off.</summary>
    NoWindow,

    /// <summary>A Live Captions window exists, but its caption text element was not found.</summary>
    ElementUnavailable,

    /// <summary>UI Automation or window enumeration failed unexpectedly.</summary>
    Error,
}

public sealed record CaptionReadResult(
    CaptionReadStatus Status,
    string Text,
    int ProcessId,
    string? Detail);

/// <summary>
/// Reads the text that the Windows 11 Live Captions window is currently displaying.
///
/// Live Captions has no documented public text API. Its accessibility tree does expose
/// a Text element with AutomationId "CaptionsTextBlock"; this reader uses that UI
/// Automation element. Windows are found by their class name instead of their localized
/// title or process list, and the element is found by AutomationId.
/// </summary>
public sealed class LiveCaptionsReader
{
    public const string CaptionTextAutomationId = "CaptionsTextBlock";
    private const string WindowClassPrefix = "LiveCaptions";
    private const int RediscoveryDelayMilliseconds = 400;

    private AutomationElement? _captionElement;
    private int _processId;
    private long _nextDiscoveryTick;
    private string? _lastProblem;
    private bool _windowPresent;

    /// <summary>
    /// Read the latest caption text. Discovery is retried every 400ms while no text
    /// element is cached. When Live Captions is on but silent, the window exists even
    /// though CaptionsTextBlock does not; that state is reported as ElementUnavailable
    /// so callers can keep their overlay visible without resetting the caption session.
    /// </summary>
    public CaptionReadResult Poll()
    {
        if (_captionElement is not null)
        {
            try
            {
                var text = _captionElement.Current.Name ?? string.Empty;
                _windowPresent = true;
                return new CaptionReadResult(CaptionReadStatus.Text, text, _processId, null);
            }
            catch (Exception ex) when (IsRecoverable(ex))
            {
                _captionElement = null;
                _processId = 0;
                _lastProblem = ex.Message;
                _nextDiscoveryTick = 0;
            }
        }

        if (Environment.TickCount64 < _nextDiscoveryTick)
        {
            return new CaptionReadResult(
                _windowPresent ? CaptionReadStatus.ElementUnavailable : CaptionReadStatus.NoWindow,
                string.Empty,
                0,
                _lastProblem ?? (_windowPresent
                    ? "实时字幕窗口开着，正在等待字幕。"
                    : "没有找到实时字幕窗口。请先按 Win+Ctrl+L 开启实时字幕。"));
        }

        return Discover();
    }

    private CaptionReadResult Discover()
    {
        _nextDiscoveryTick = Environment.TickCount64 + RediscoveryDelayMilliseconds;

        try
        {
            var windows = FindCaptionWindows();
            _windowPresent = windows.Count > 0;
            if (windows.Count == 0)
            {
                _lastProblem = "没有找到实时字幕窗口。请先按 Win+Ctrl+L 开启实时字幕。";
                return new CaptionReadResult(
                    CaptionReadStatus.NoWindow,
                    string.Empty,
                    0,
                    _lastProblem);
            }

            var foundWindowWithoutText = false;
            foreach (var window in windows)
            {
                try
                {
                    var windowElement = AutomationElement.FromHandle(window.Handle);
                    var condition = new PropertyCondition(
                        AutomationElement.AutomationIdProperty,
                        CaptionTextAutomationId);
                    var candidates = windowElement.FindAll(TreeScope.Descendants, condition);
                    if (candidates.Count == 0)
                    {
                        foundWindowWithoutText = true;
                        continue;
                    }

                    AutomationElement? chosen = null;
                    foreach (AutomationElement candidate in candidates)
                    {
                        try
                        {
                            if (!string.IsNullOrEmpty(candidate.Current.Name))
                            {
                                chosen = candidate;
                                break;
                            }

                            chosen ??= candidate;
                        }
                        catch (Exception ex) when (IsRecoverable(ex))
                        {
                            // A candidate may disappear while the window is animating. Try the next one.
                        }
                    }

                    if (chosen is null)
                    {
                        foundWindowWithoutText = true;
                        continue;
                    }

                    var text = chosen.Current.Name ?? string.Empty;
                    _captionElement = chosen;
                    _processId = window.ProcessId;
                    _lastProblem = null;
                    _windowPresent = true;

                    return new CaptionReadResult(CaptionReadStatus.Text, text, _processId, null);
                }
                catch (Exception ex) when (IsRecoverable(ex))
                {
                    _lastProblem = "读取实时字幕失败：" + ex.Message;
                }
            }

            if (foundWindowWithoutText)
            {
                _lastProblem = "实时字幕窗口开着，但没有 CaptionsTextBlock 文字节点（可能当前没有字幕，或系统界面已更新）。";
                return new CaptionReadResult(
                    CaptionReadStatus.ElementUnavailable,
                    string.Empty,
                    0,
                    _lastProblem);
            }

            _lastProblem ??= "找到了实时字幕窗口，但暂时无法读取它。";
            return new CaptionReadResult(
                CaptionReadStatus.Error,
                string.Empty,
                0,
                _lastProblem);
        }
        catch (Exception ex) when (IsRecoverable(ex))
        {
            _lastProblem = "枚举实时字幕窗口失败：" + ex.Message;
            return new CaptionReadResult(CaptionReadStatus.Error, string.Empty, 0, _lastProblem);
        }
    }

    private static List<CaptionWindow> FindCaptionWindows()
    {
        var windows = new List<CaptionWindow>();

        EnumWindows(
            (handle, _) =>
            {
                var className = new StringBuilder(128);
                var length = GetClassName(handle, className, className.Capacity);
                if (length > 0
                    && className.ToString().StartsWith(WindowClassPrefix, StringComparison.OrdinalIgnoreCase)
                    && IsWindowVisible(handle))
                {
                    GetWindowThreadProcessId(handle, out var processId);
                    windows.Add(new CaptionWindow(handle, unchecked((int)processId)));
                }

                return true;
            },
            IntPtr.Zero);

        return windows;
    }

    private static bool IsRecoverable(Exception ex)
    {
        return ex is ElementNotAvailableException
            or InvalidOperationException
            or COMException
            or UnauthorizedAccessException
            or TimeoutException;
    }

    private readonly record struct CaptionWindow(IntPtr Handle, int ProcessId);

    private delegate bool EnumWindowsCallback(IntPtr handle, IntPtr lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumWindows(EnumWindowsCallback callback, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr handle, StringBuilder className, int maxCount);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr handle, out uint processId);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr handle);
}
