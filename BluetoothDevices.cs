using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;
using System.Linq;
using System;
using System.Threading.Tasks;

namespace BluetoothTransfer;

internal sealed record PairedBluetoothDevice(string Id, string Name);

internal static class BluetoothDevices
{
    public static async Task<IReadOnlyList<PairedBluetoothDevice>> GetPairedAsync()
    {
        var selector = BluetoothDevice.GetDeviceSelectorFromPairingState(true);
        var devices = await DeviceInformation.FindAllAsync(selector);

        return devices
            .Where(device => !string.IsNullOrWhiteSpace(device.Id) && !string.IsNullOrWhiteSpace(device.Name))
            .Select(device => new PairedBluetoothDevice(device.Id, device.Name))
            .OrderBy(device => device.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();
    }
}
