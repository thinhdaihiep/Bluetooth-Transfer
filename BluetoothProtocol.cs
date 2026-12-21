using System.Text;
using System.IO;
using System.Linq;
using System;
using System.Threading;
using System.Threading.Tasks;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Rfcomm;
using Windows.Networking.Sockets;
using Windows.Storage.Streams;

namespace BluetoothTransfer;

internal static class BluetoothProtocol
{
    private static readonly Guid ServiceUuid = new("d9b0d87a-7ea7-48d5-a51f-6c432ab45bd8");
    private const uint ProtocolMagic = 0x31544642; // BFT1, little-endian
    private const ushort ProtocolVersion = 1;
    private const int ChunkSize = 64 * 1024;

    public static async Task SendFilesAsync(
        string deviceId,
        IReadOnlyList<string> filePaths,
        IProgress<TransferProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (filePaths.Count == 0)
        {
            throw new InvalidOperationException("No files were selected.");
        }

        var files = filePaths.Select(path => new FileInfo(path)).ToArray();
        var missing = files.FirstOrDefault(file => !file.Exists);
        if (missing is not null)
        {
            throw new FileNotFoundException("A selected file no longer exists.", missing.FullName);
        }

        var failures = new List<string>();
        var sentCount = 0;
        for (var index = 0; index < files.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                await SendOneFileAsync(deviceId, files[index], index + 1, files.Length, progress, cancellationToken);
                sentCount++;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                failures.Add($"{files[index].Name}: {ex.Message}");
            }
        }

        if (failures.Count > 0)
        {
            throw new IOException($"Sent {sentCount} of {files.Length} file(s). Failed: {string.Join(" | ", failures)}");
        }
    }

    private static async Task SendOneFileAsync(
        string deviceId,
        FileInfo file,
        int fileIndex,
        int fileCount,
        IProgress<TransferProgress>? progress,
        CancellationToken cancellationToken)
    {
        BluetoothDevice? device = null;
        RfcommDeviceService? service = null;
        using var socket = new StreamSocket();
        try
        {
            device = await BluetoothDevice.FromIdAsync(deviceId)
                ?? throw new IOException("The selected Bluetooth computer is not available.");

            var services = await device.GetRfcommServicesForIdAsync(
                RfcommServiceId.FromUuid(ServiceUuid),
                BluetoothCacheMode.Uncached);
            if (services.Error != BluetoothError.Success || services.Services.Count == 0)
            {
                throw new IOException("Bluetooth Transfer is not running or ready to receive on the selected computer.");
            }

            service = services.Services[0];
            await socket.ConnectAsync(
                service.ConnectionHostName,
                service.ConnectionServiceName,
                SocketProtectionLevel.BluetoothEncryptionAllowNullAuthentication);

            using var writer = new DataWriter(socket.OutputStream) { ByteOrder = ByteOrder.LittleEndian };
            using var reader = new DataReader(socket.InputStream) { ByteOrder = ByteOrder.LittleEndian };
            writer.WriteUInt32(ProtocolMagic);
            writer.WriteUInt16(ProtocolVersion);
            writer.WriteUInt32(1);
            await writer.StoreAsync();

            var nameBytes = Encoding.UTF8.GetBytes(file.Name);
            if (nameBytes.Length > ushort.MaxValue)
            {
                throw new IOException($"The file name is too long: {file.Name}");
            }

            writer.WriteUInt16((ushort)nameBytes.Length);
            writer.WriteBytes(nameBytes);
            writer.WriteUInt64((ulong)file.Length);
            await writer.StoreAsync();
            await ReadReplyAsync(reader);

            var buffer = new byte[ChunkSize];
            progress?.Report(new TransferProgress(file.Name, fileIndex, fileCount, 0, file.Length));
            await using (var input = file.OpenRead())
            {
                long sent = 0;
                while (sent < file.Length)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var count = (int)Math.Min(buffer.Length, file.Length - sent);
                    var read = await input.ReadAsync(buffer.AsMemory(0, count), cancellationToken);
                    if (read == 0)
                    {
                        throw new EndOfStreamException($"Could not read the entire file: {file.Name}");
                    }

                    writer.WriteBytes(buffer.AsSpan(0, read).ToArray());
                    await writer.StoreAsync();
                    sent += read;
                    progress?.Report(new TransferProgress(file.Name, fileIndex, fileCount, sent, file.Length));
                }
            }

            await ReadReplyAsync(reader);
        }
        finally
        {
            service?.Dispose();
            device?.Dispose();
        }
    }

    internal static Guid GetServiceUuid() => ServiceUuid;
    internal static uint GetMagic() => ProtocolMagic;
    internal static ushort GetVersion() => ProtocolVersion;
    internal static int GetChunkSize() => ChunkSize;

    internal static async Task LoadExactlyAsync(DataReader reader, uint count)
    {
        var loaded = await reader.LoadAsync(count);
        if (loaded != count)
        {
            throw new EndOfStreamException("The Bluetooth connection ended before the file transfer completed.");
        }
    }

    private static async Task<ushort> ReadUInt16Async(DataReader reader)
    {
        await LoadExactlyAsync(reader, sizeof(ushort));
        return reader.ReadUInt16();
    }

    private static async Task ReadReplyAsync(DataReader reader)
    {
        await LoadExactlyAsync(reader, 1);
        if (reader.ReadByte() != 0)
        {
            return;
        }

        var messageLength = await ReadUInt16Async(reader);
        await LoadExactlyAsync(reader, messageLength);
        var messageBytes = new byte[messageLength];
        reader.ReadBytes(messageBytes);
        throw new IOException(Encoding.UTF8.GetString(messageBytes));
    }
}

internal sealed record TransferProgress(string FileName, int FileIndex, int FileCount, long BytesSent, long FileSize);
