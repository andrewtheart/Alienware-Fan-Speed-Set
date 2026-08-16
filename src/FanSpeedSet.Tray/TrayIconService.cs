namespace FanSpeedSet.Tray;

public sealed class TrayIconService : IDisposable
{
    private readonly System.Drawing.Icon _icon;
    private readonly ContextMenuStrip _menu;
    private readonly NotifyIcon _notifyIcon;

    public TrayIconService(string iconPath, Action showWindow, Action exitApplication)
    {
        _icon = new System.Drawing.Icon(iconPath);
        _menu = new ContextMenuStrip();

        var showItem = new ToolStripMenuItem("Show Fan Speed Set");
        showItem.Click += (_, _) => showWindow();
        _menu.Items.Add(showItem);
        _menu.Items.Add(new ToolStripSeparator());

        var exitItem = new ToolStripMenuItem("Exit");
        exitItem.Click += (_, _) => exitApplication();
        _menu.Items.Add(exitItem);

        _notifyIcon = new NotifyIcon
        {
            ContextMenuStrip = _menu,
            Icon = _icon,
            Text = "Alienware Fan Speed Set",
            Visible = true
        };
        _notifyIcon.DoubleClick += (_, _) => showWindow();
    }

    public void Dispose()
    {
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _menu.Dispose();
        _icon.Dispose();
    }
}