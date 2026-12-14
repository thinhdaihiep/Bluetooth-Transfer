using System.IO;
using System.Text;
using Windows.Devices.Bluetooth.Rfcomm;
using Windows.Networking.Sockets;
using Windows.Storage.Streams;

namespace BluetoothTransfer;

internal sealed class BluetoothReceiveService : IDisposable
{
    private readonly string _receiveFolder;
    private readonly object _reservationLock = new();
    private readonly HashSet<string> _reservedPaths = new(StringComparer.OrdinalIgnoreCase);
    private RfcommServiceProvider? _provider;
    private StreamSocketListener? _listener;
    private bool _disposed;

    public event Action<string>? StatusChanged;
    public event Action<string>? FileReceived;

    public BluetoothReceiveService(string receiveFolder) => _receiveFolder = receiveFolder;

    public async Task StartAsync()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_listener is not null)
        {
            return;
        }

        if (!Directory.Exists(_receiveFolder))
        {
            throw new DirectoryNotFoundException(
                $"The receive folder does not exist: {_receiveFolder}. Choose a folder from the system tray menu.");
        }
        foreach (var staleFile in Directory.EnumerateFiles(_receiveFolder, ".bttransfer-*.partial"))
        {
            TryDelete(staleFile);
        }
        var serviceId = RfcommServiceId.FromUuid(BluetoothProtocol.GetServiceUuid());
        var provider = await RfcommServiceProvider.CreateAsync(serviceId);
        StreamSocketListener? listener = null;

        try
        {
            listener = new StreamSocketListener();
            listener.ConnectionReceived += OnConnectionReceived;
            await listener.BindServiceNameAsync(
                provider.ServiceId.AsString(),
                SocketProtectionLevel.BluetoothEncryptionAllowNullAuthentication);
            provider.StartAdvertising(listener);
        }
        catch
        {
            ReleaseResources(provider, listener);
            throw;
        }

        _provider = provider;
        _listener = listener;
        StatusChanged?.Invoke($"Ready to receive files in {_receiveFolder}");
    }

    private void OnConnectionReceived(StreamSocketListener sender, StreamSocketListenerConnectionReceivedEventArgs args)
    {
        _ = HandleConnectionAsync(args.Socket);
    }

    private async Task HandleConnectionAsync(StreamSocket socket)
    {
        using (socket)
        using (var reader = new DataReader(socket.InputStream) { ByteOrder = ByteOrder.LittleEndian })
        using (var writer = new DataWriter(socket.OutputStream) { ByteOrder = ByteOrder.LittleEndian })
        {
            try
            {
                await BluetoothProtocol.LoadExactlyAsync(reader, sizeof(uint) + sizeof(ushort) + sizeof(uint));
                var magic = reader.ReadUInt32();
                var version = reader.ReadUInt16();
                var fileCount = reader.ReadUInt32();
                if (magic != BluetoothProtocol.GetMagic() || version != BluetoothProtocol.GetVersion())
                {
                    throw new IOException("The sending app uses an unsupported Bluetooth Transfer protocol version.");
                }
                if (fileCount == 0 || fileCount > 1000)
                {
                    throw new IOException("The transfer contains an invalid number of files.");
                }

                for (var index = 0u; index < fileCount; index++)
                {
                    var nameLength = await ReadUInt16Async(reader);
                    if (nameLength == 0)
                    {
                        throw new IOException("The sender provided an empty file name.");
                    }
                    await BluetoothProtocol.LoadExactlyAsync(reader, nameLength);
                    var nameBytes = new byte[nameLength];
                    reader.ReadBytes(nameBytes);
                    var fileName = Path.GetFileName(Encoding.UTF8.GetString(nameBytes));
                    if (string.IsNullOrWhiteSpace(fileName) || fileName is "." or "..")
                    {
                        throw new IOException("The sender provided an invalid file name.");
                    }

                    await BluetoothProtocol.LoadExactlyAsync(reader, sizeof(ulong));
                    var size = reader.ReadUInt64();
                    string destinationPath;
                    string temporaryPath;
                    try
                    {
                        (destinationPath, temporaryPath) = CreateTemporaryFile(fileName);
                    }
                    catch (Exception ex)
                    {
                        await WriteReplyAsync(writer, accepted: false, ex.Message);
                        throw;
                    }
                    try
                    {
                        await WriteReplyAsync(writer, accepted: true, message: null);
                        await using (var output = new FileStream(
                            temporaryPath,
                            FileMode.Truncate,
                            FileAccess.Write,
                            FileShare.None,
                            BluetoothProtocol.GetChunkSize(),
                            FileOptions.Asynchronous | FileOptions.SequentialScan))
                        {
                            var remaining = size;
                            while (remaining > 0)
                            {
                                var chunkSize = (uint)Math.Min((ulong)BluetoothProtocol.GetChunkSize(), remaining);
                                await BluetoothProtocol.LoadExactlyAsync(reader, chunkSize);
                                var chunk = new byte[chunkSize];
                                reader.ReadBytes(chunk);
                                await output.WriteAsync(chunk);
                                remaining -= chunkSize;
                            }
                            await output.FlushAsync();
                        }

                        File.Move(temporaryPath, destinationPath, overwrite: false);
                        await WriteReplyAsync(writer, accepted: true, message: null);
                        FileReceived?.Invoke(destinationPath);
                        StatusChanged?.Invoke($"Received {fileName}");
                    }
                    catch
                    {
                        TryDelete(temporaryPath);
                        try
                        {
                            await WriteReplyAsync(writer, accepted: false, "The receiver could not finish saving this file.");
                        }
                        catch
                        {
                            // The connection may already be gone; cleanup still runs below.
                        }
                        throw;
                    }
                    finally
                    {
                        ReleaseReservation(destinationPath);
                    }
                }
            }
            catch (Exception ex)
            {
                StatusChanged?.Invoke($"Receive failed: {ex.Message}");
            }
        }
    }

    private (string Destination, string Temporary) CreateTemporaryFile(string fileName)
    {
        var baseName = Path.GetFileNameWithoutExtension(fileName);
        var extension = Path.GetExtension(fileName);

        lock (_reservationLock)
        {
            for (var suffix = 0; suffix < int.MaxValue; suffix++)
            {
                var candidateName = suffix == 0 ? fileName : $"{baseName} ({suffix}){extension}";
                var candidate = Path.Combine(_receiveFolder, candidateName);
                if (File.Exists(candidate) || !_reservedPaths.Add(candidate))
                {
                    continue;
                }

                var temporary = Path.Combine(_receiveFolder, $".bttransfer-{Guid.NewGuid():N}.partial");
                try
                {
                    using (new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { }
                    return (candidate, temporary);
                }
                catch
                {
                    _reservedPaths.Remove(candidate);
                    throw;
                }
            }
        }

        throw new IOException("Could not create a unique destination file name.");
    }

    private void ReleaseReservation(string path)
    {
        lock (_reservationLock)
        {
            _reservedPaths.Remove(path);
        }
    }

    private static async Task WriteReplyAsync(DataWriter writer, bool accepted, string? message)
    {
        writer.WriteByte(accepted ? (byte)1 : (byte)0);
        if (!accepted)
        {
            var messageBytes = Encoding.UTF8.GetBytes(message ?? "The receiver could not save the file.");
            var length = (ushort)Math.Min(messageBytes.Length, ushort.MaxValue);
            writer.WriteUInt16(length);
            writer.WriteBytes(messageBytes.AsSpan(0, length).ToArray());
        }
        await writer.StoreAsync();
    }

    private static async Task<ushort> ReadUInt16Async(DataReader reader)
    {
        await BluetoothProtocol.LoadExactlyAsync(reader, sizeof(ushort));
        return reader.ReadUInt16();
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch
        {
            // Preserve the original transfer error if cleanup is blocked by Windows.
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        var provider = _provider;
        var listener = _listener;
        _provider = null;
        _listener = null;
        ReleaseResources(provider, listener);
    }

    private void ReleaseResources(RfcommServiceProvider? provider, StreamSocketListener? listener)
    {
        if (provider is not null)
        {
            try
            {
                provider.StopAdvertising();
            }
            catch
            {
                // The provider may not have started advertising.
            }
        }

        if (listener is not null)
        {
            try
            {
                listener.ConnectionReceived -= OnConnectionReceived;
            }
            catch
            {
                // Continue cleanup if event unsubscription fails.
            }

            try
            {
                listener.Dispose();
            }
            catch
            {
                // Continue cleanup even if listener disposal fails.
            }
        }
    }
}
