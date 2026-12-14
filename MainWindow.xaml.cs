using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Forms = System.Windows.Forms;

namespace BluetoothTransfer;

public partial class MainWindow : Window
{
    private readonly AppSettings _settings;
    private readonly bool _closeToTray;
    private readonly Func<PairedBluetoothDevice?, IReadOnlyList<string>, string, IProgress<TransferProgress>?, Task> _saveAndSend;
    private readonly List<PairedBluetoothDevice> _devices = [];
    private IReadOnlyList<string> _pendingFiles;
    private bool _isBusy;
    private bool _autoSendStarted;

    internal MainWindow(
        AppSettings settings,
        IReadOnlyList<string> pendingFiles,
        bool closeToTray,
        Func<PairedBluetoothDevice?, IReadOnlyList<string>, string, IProgress<TransferProgress>?, Task> saveAndSend)
    {
        InitializeComponent();
        _settings = settings;
        _pendingFiles = pendingFiles;
        _closeToTray = closeToTray;
        _saveAndSend = saveAndSend;
        ReceiveFolderBox.Text = settings.ReceiveFolder;
        Closing += (_, e) =>
        {
            if (_closeToTray)
            {
                e.Cancel = true;
                Hide();
            }
        };
        SetFileListStatus();
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        await RefreshDevicesAsync();
        if (_pendingFiles.Count > 0 && !string.IsNullOrWhiteSpace(_settings.ReceiverDeviceId) && !_autoSendStarted)
        {
            _autoSendStarted = true;
            var device = _devices.FirstOrDefault(item => item.Id == _settings.ReceiverDeviceId)
                ?? new PairedBluetoothDevice(_settings.ReceiverDeviceId, _settings.ReceiverName ?? "Saved Bluetooth receiver");
            DeviceComboBox.SelectedItem = _devices.FirstOrDefault(item => item.Id == device.Id);
            await SaveAndSendAsync(device);
        }
    }

    private async void RefreshDevices_Click(object sender, RoutedEventArgs e) => await RefreshDevicesAsync();

    private async Task RefreshDevicesAsync()
    {
        DeviceHintText.Text = "Đang tìm các thiết bị đã ghép đôi…";
        try
        {
            var selectedId = (DeviceComboBox.SelectedItem as PairedBluetoothDevice)?.Id ?? _settings.ReceiverDeviceId;
            var paired = await BluetoothDevices.GetPairedAsync();
            _devices.Clear();
            _devices.AddRange(paired);
            DeviceComboBox.ItemsSource = null;
            DeviceComboBox.ItemsSource = _devices;
            DeviceComboBox.SelectedItem = _devices.FirstOrDefault(device => device.Id == selectedId);
            DeviceHintText.Text = _devices.Count == 0
                ? "Chưa có thiết bị đã ghép đôi. Hãy ghép đôi hai máy trong Settings > Bluetooth & devices của Windows."
                : $"Tìm thấy {_devices.Count} thiết bị đã ghép đôi. Máy nhận cần bật Bluetooth Transfer và đang chạy.";
        }
        catch (Exception ex)
        {
            DeviceHintText.Text = $"Không thể đọc danh sách Bluetooth: {ex.Message}";
        }
    }

    private async void SaveReceiver_Click(object sender, RoutedEventArgs e)
    {
        if (DeviceComboBox.SelectedItem is not PairedBluetoothDevice device)
        {
            if (_pendingFiles.Count > 0)
            {
                DeviceHintText.Text = "Hãy chọn máy nhận trước khi gửi tệp.";
                return;
            }
        }
        await SaveAndSendAsync(device: DeviceComboBox.SelectedItem as PairedBluetoothDevice);
    }

    private async Task SaveAndSendAsync(PairedBluetoothDevice? device)
    {
        if (_isBusy) return;
        _isBusy = true;
        SaveReceiverButton.IsEnabled = false;
        ChooseFilesButton.IsEnabled = false;
        var progress = new Progress<TransferProgress>(UpdateProgress);
        try
        {
            await _saveAndSend(device, _pendingFiles, ReceiveFolderBox.Text, _pendingFiles.Count > 0 ? progress : null);
            if (_pendingFiles.Count == 0)
            {
                StatusText.Text = device is null
                    ? $"Đã lưu thư mục nhận: {ReceiveFolderBox.Text}"
                    : $"Máy nhận mặc định đã lưu: {device.Name}";
                DeviceHintText.Text = device is null
                    ? "Thiết đặt đã lưu."
                    : "Lần gửi tiếp theo từ SendTo sẽ dùng máy nhận này.";
            }
            else
            {
                StatusText.Text = $"Đã gửi xong {_pendingFiles.Count} tệp đến {device?.Name ?? "máy nhận"}.";
                TransferProgressBar.Value = 100;
                ProgressText.Text = string.Join(Environment.NewLine, _pendingFiles.Select(Path.GetFileName));
            }

            if (_closeToTray) Hide();
            else if (_pendingFiles.Count > 0)
            {
                await Task.Delay(1800);
                Close();
            }
        }
        catch (Exception ex)
        {
            if (_pendingFiles.Count == 0)
            {
                StatusText.Text = $"Không lưu được thiết đặt: {ex.Message}";
                DeviceHintText.Text = "Kiểm tra Bluetooth và thư mục nhận rồi thử lại.";
            }
            else
            {
                StatusText.Text = $"Không gửi được: {ex.Message}";
                DeviceHintText.Text = "Tệp gốc vẫn còn trên máy gửi. Tệp gửi thành công vẫn được giữ ở máy nhận.";
            }
        }
        finally
        {
            _isBusy = false;
            SaveReceiverButton.IsEnabled = true;
            ChooseFilesButton.IsEnabled = true;
            SaveReceiverButton.Content = _pendingFiles.Count > 0 ? "Lưu máy nhận và gửi" : "Lưu thiết đặt";
        }
    }

    private void UpdateProgress(TransferProgress progress)
    {
        var filePercent = progress.FileSize == 0 ? 100 : (double)progress.BytesSent / progress.FileSize * 100;
        TransferProgressBar.Value = ((progress.FileIndex - 1) * 100d + filePercent) / progress.FileCount;
        StatusText.Text = $"Đang gửi {progress.FileName} ({progress.FileIndex}/{progress.FileCount})";
        ProgressText.Text = $"{FormatBytes(progress.BytesSent)} / {FormatBytes(progress.FileSize)}";
    }

    private async void ChooseFiles_Click(object sender, RoutedEventArgs e)
    {
        using var dialog = new Forms.OpenFileDialog
        {
            Multiselect = true,
            Title = "Chọn tệp cần gửi"
        };
        if (dialog.ShowDialog() != Forms.DialogResult.OK) return;

        _pendingFiles = dialog.FileNames;
        SetFileListStatus();
        SaveReceiverButton.Content = "Lưu máy nhận và gửi";

        var selected = DeviceComboBox.SelectedItem as PairedBluetoothDevice;
        if (selected is not null)
        {
            await SaveAndSendAsync(selected);
        }
        else if (!string.IsNullOrWhiteSpace(_settings.ReceiverDeviceId))
        {
            var saved = _devices.FirstOrDefault(item => item.Id == _settings.ReceiverDeviceId);
            if (saved is not null) await SaveAndSendAsync(saved);
        }
    }

    private void SetFileListStatus()
    {
        if (_pendingFiles.Count == 0)
        {
            ProgressText.Text = "Chưa có tệp đang chờ gửi.";
            return;
        }

        StatusText.Text = $"Sẵn sàng gửi {_pendingFiles.Count} tệp.";
        ProgressText.Text = string.Join(Environment.NewLine, _pendingFiles.Select(Path.GetFileName));
        SaveReceiverButton.Content = "Lưu máy nhận và gửi";
    }

    private void ChooseReceiveFolder_Click(object sender, RoutedEventArgs e)
    {
        using var dialog = new Forms.FolderBrowserDialog
        {
            Description = "Chọn thư mục nhận tệp",
            UseDescriptionForTitle = true,
            ShowNewFolderButton = true,
            InitialDirectory = Directory.Exists(ReceiveFolderBox.Text)
                ? ReceiveFolderBox.Text
                : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
        };
        if (dialog.ShowDialog() == Forms.DialogResult.OK)
        {
            ReceiveFolderBox.Text = dialog.SelectedPath;
        }
    }

    private void OpenReceiveFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (!Directory.Exists(_settings.ReceiveFolder))
            {
                StatusText.Text = "Thư mục nhận chưa tồn tại. Hãy chọn thư mục nhận rồi lưu thiết đặt.";
                return;
            }
            Process.Start(new ProcessStartInfo("explorer.exe", _settings.ReceiveFolder) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Không mở được thư mục nhận: {ex.Message}";
        }
    }

    private static string FormatBytes(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB"];
        double value = bytes;
        var unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }
        return $"{value:0.##} {units[unit]}";
    }
}
