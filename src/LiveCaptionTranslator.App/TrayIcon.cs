using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace LiveCaptionTranslator.App;

/// <summary>
/// Minimal tray presence so the app can still be exited while the overlay is hidden
/// because Windows Live Captions is off. All settings live behind the overlay's gear.
/// </summary>
internal sealed class TrayIcon : IDisposable
{
    private readonly Forms.NotifyIcon _notifyIcon;
    private readonly Forms.ContextMenuStrip _menu;

    public TrayIcon()
    {
        _menu = new Forms.ContextMenuStrip();
        var exitItem = new Forms.ToolStripMenuItem("退出翻译器");
        exitItem.Click += (_, _) => ExitRequested?.Invoke();
        _menu.Items.Add(exitItem);

        _notifyIcon = new Forms.NotifyIcon
        {
            Icon = Drawing.SystemIcons.Application,
            Text = "实时字幕翻译器",
            ContextMenuStrip = _menu,
            Visible = true,
        };
    }

    public event Action? ExitRequested;

    public void Update(string tooltip)
    {
        _notifyIcon.Text = tooltip.Length > 60 ? tooltip[..60] : tooltip;
    }

    public void ShowBalloon(string title, string message, bool warning)
    {
        _notifyIcon.BalloonTipTitle = title;
        _notifyIcon.BalloonTipText = message.Length > 300 ? message[..300] : message;
        _notifyIcon.BalloonTipIcon = warning ? Forms.ToolTipIcon.Warning : Forms.ToolTipIcon.Info;
        _notifyIcon.ShowBalloonTip(5000);
    }

    public void Dispose()
    {
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _menu.Dispose();
    }
}
