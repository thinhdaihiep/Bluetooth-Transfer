using System.Drawing;
using Forms = System.Windows.Forms;

namespace BluetoothTransfer;

internal sealed class TrayIconService : IDisposable
{
    private readonly Forms.NotifyIcon _icon;
    private readonly Forms.ToolStripMenuItem _statusItem;
    private readonly Icon _iconImage;
    private readonly Action _openReceiveFolder;
    private bool _openFolderOnBalloonClick;

    public TrayIconService(Action chooseReceiveFolder, Action openSettings, Action openReceiveFolder, Action exit)
    {
        _openReceiveFolder = openReceiveFolder;
        var menu = new Forms.ContextMenuStrip();
        _statusItem = new Forms.ToolStripMenuItem("Đang khởi động…") { Enabled = false };
        menu.Items.Add(_statusItem);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Chỉ định thư mục nhận…", null, (_, _) => chooseReceiveFolder());
        menu.Items.Add("Đổi máy nhận…", null, (_, _) => openSettings());
        menu.Items.Add("Mở thư mục nhận", null, (_, _) => openReceiveFolder());
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Thoát", null, (_, _) => exit());

        var executableIcon = Environment.ProcessPath is { } executablePath
            ? Icon.ExtractAssociatedIcon(executablePath)
            : null;
        _iconImage = executableIcon is null
            ? (Icon)SystemIcons.Application.Clone()
            : (Icon)executableIcon.Clone();
        executableIcon?.Dispose();

        _icon = new Forms.NotifyIcon
        {
            Icon = _iconImage,
            Text = "Bluetooth Transfer",
            ContextMenuStrip = menu,
            Visible = true
        };
        _icon.DoubleClick += (_, _) => openSettings();
        _icon.BalloonTipClicked += (_, _) =>
        {
            if (!_openFolderOnBalloonClick) return;
            _openFolderOnBalloonClick = false;
            _openReceiveFolder();
        };
    }

    public void SetStatus(string status)
    {
        _statusItem.Text = status.Length > 60 ? status[..60] : status;
        _icon.Text = status.Length > 63 ? status[..63] : status;
    }

    public void Notify(string title, string message) =>
        ShowBalloon(title, message, openFolderOnClick: false);

    public void NotifyReceivedFile(string fileName) =>
        ShowBalloon("Đã nhận tệp", fileName, openFolderOnClick: true);

    private void ShowBalloon(string title, string message, bool openFolderOnClick)
    {
        _openFolderOnBalloonClick = openFolderOnClick;
        _icon.ShowBalloonTip(4000, title, message, Forms.ToolTipIcon.Info);
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
        _iconImage.Dispose();
    }
}
