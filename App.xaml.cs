using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace BluetoothTransfer;

public partial class App : System.Windows.Application
{
    public string[] StartupArguments { get; private set; } = [];

    private AppSettings _settings = new();
    private BluetoothReceiveService? _receiveService;
    private TrayIconService? _tray;
    private MainWindow? _mainWindow;
    private Mutex? _receiverMutex;
    private bool _sendOnlyProcess;
    private string? _receiverError;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        StartupArguments = e.Args;

        try
        {
            ShellIntegration.EnsureShortcuts();
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(
                $"Không thể thiết lập shortcut Startup và SendTo.\n\n{ex.Message}",
                "Bluetooth Transfer",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }

        _settings = SettingsStore.Load();
        var files = e.Args
            .Where(argument => !string.IsNullOrWhiteSpace(argument))
            .Select(argument => argument.Trim('"'))
            .Where(File.Exists)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (files.Length > 0)
        {
            _sendOnlyProcess = true;
            ShowMainWindow(files, closeToTray: false);
            _mainWindow!.Closed += (_, _) => Shutdown();
            return;
        }

        _receiverMutex = new Mutex(initiallyOwned: true, name: @"Local\BluetoothTransferReceiver", out var isFirstReceiver);
        if (!isFirstReceiver)
        {
            _receiverMutex.Dispose();
            _receiverMutex = null;
            Shutdown();
            return;
        }

        await StartReceiverAsync();
        _tray = new TrayIconService(OpenReceiverSettings, OpenReceiverSettings, OpenReceiveFolder, ExitApplication);
        if (_receiveService is not null)
        {
            _tray.SetStatus($"Ready to receive files in {_settings.ReceiveFolder}");
        }
        if (_receiveService is null)
        {
            _tray.SetStatus($"Receiver unavailable: {_receiverError ?? "unknown error"}");
            _tray.Notify("Không khởi động được nhận tệp", _receiverError ?? "Hãy kiểm tra Bluetooth và thư mục nhận.");
        }
    }

    private async Task StartReceiverAsync()
    {
        _receiveService = new BluetoothReceiveService(_settings.ReceiveFolder);
        _receiveService.StatusChanged += status => Dispatcher.BeginInvoke(() => _tray?.SetStatus(status));
        _receiveService.FileReceived += path => Dispatcher.BeginInvoke(() =>
            _tray?.NotifyReceivedFile(Path.GetFileName(path)));

        try
        {
            await _receiveService.StartAsync();
            _receiverError = null;
        }
        catch (Exception ex)
        {
            _receiveService.Dispose();
            _receiveService = null;
            _receiverError = ex.Message;
            _ = Dispatcher.BeginInvoke(() => _tray?.SetStatus($"Receiver unavailable: {ex.Message}"));
        }
    }

    private void OpenReceiverSettings() => ShowMainWindow([], closeToTray: true);

    private void ShowMainWindow(IReadOnlyList<string> pendingFiles, bool closeToTray)
    {
        if (_mainWindow is not null)
        {
            _mainWindow.Show();
            _mainWindow.WindowState = WindowState.Normal;
            _mainWindow.Activate();
            return;
        }

        _mainWindow = new MainWindow(_settings, pendingFiles, closeToTray, SaveAndSendAsync);
        _mainWindow.Closed += (_, _) => _mainWindow = null;
        _mainWindow.Show();
    }

    private async Task SaveAndSendAsync(
        PairedBluetoothDevice? device,
        IReadOnlyList<string> files,
        string receiveFolder,
        IProgress<TransferProgress>? progress)
    {
        if (string.IsNullOrWhiteSpace(receiveFolder))
        {
            throw new InvalidOperationException("Choose a folder for received files.");
        }
        var normalizedFolder = Path.GetFullPath(receiveFolder.Trim());
        var folderChanged = !string.Equals(
            Path.GetFullPath(_settings.ReceiveFolder),
            normalizedFolder,
            StringComparison.OrdinalIgnoreCase);
        _settings.ReceiveFolder = normalizedFolder;
        if (device is not null)
        {
            _settings.ReceiverDeviceId = device.Id;
            _settings.ReceiverName = device.Name;
        }
        SettingsStore.Save(_settings);

        if ((folderChanged || _receiveService is null) && !_sendOnlyProcess)
        {
            _receiveService?.Dispose();
            _receiveService = null;
            await StartReceiverAsync();
            if (_receiveService is null)
            {
                throw new IOException("The receiver could not start with the selected folder. Choose a writable folder and try again.");
            }
        }

        if (files.Count == 0)
        {
            _tray?.SetStatus(device is null
                ? $"Receive folder: {_settings.ReceiveFolder}"
                : $"Default receiver: {device.Name}");
            return;
        }

        if (device is null)
        {
            throw new InvalidOperationException("Choose a Bluetooth receiver before sending files.");
        }

        try
        {
            await BluetoothProtocol.SendFilesAsync(device.Id, files, progress);
            _tray?.Notify("Gửi tệp xong", $"Đã gửi {files.Count} tệp đến {device.Name}.");
        }
        catch (Exception ex)
        {
            _tray?.Notify("Gửi tệp thất bại", ex.Message);
            throw;
        }
    }

    private void OpenReceiveFolder()
    {
        try
        {
            if (!Directory.Exists(_settings.ReceiveFolder))
            {
                _tray?.Notify(
                    "Chưa có thư mục nhận",
                    "Chọn ‘Chỉ định thư mục nhận…’ trong menu system tray để chọn thư mục.");
                return;
            }
            Process.Start(new ProcessStartInfo("explorer.exe", _settings.ReceiveFolder) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            _tray?.Notify("Không mở được thư mục", ex.Message);
        }
    }

    private void ExitApplication()
    {
        _receiveService?.Dispose();
        _receiverMutex?.Dispose();
        _tray?.Dispose();
        Shutdown();
    }
}
