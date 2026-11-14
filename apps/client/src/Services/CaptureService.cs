using System.Text.Json;
using System.Threading.Channels;
using AlbionPortaler.Client.Models;
using AlbionPortaler.Client.Services.Albion;
using PacketDotNet;
using SharpPcap;

namespace AlbionPortaler.Client.Services;

// Passive capture of Albion's Photon traffic (UDP 5055/5056). Nothing is sent to
// the game and only map-change packets are kept.
public sealed class CaptureService : IDisposable
{
    private const string CaptureFilter = "udp and (port 5055 or port 5056 or port 5057 or port 4535 or port 4536)";
    private static readonly HashSet<int> PhotonPorts = new() { 5055, 5056, 5057, 4535, 4536 };

    private readonly SettingsService _settingsService;
    private readonly MapTracker _mapTracker;
    private readonly LogService _logService;
    private readonly DebugPacketWriter _debugPacketWriter;
    private readonly object _syncRoot = new();
    private readonly List<OpenDevice> _openDevices = new();
    private readonly Dictionary<int, AlbionMapPacketParser> _parsers = new();
    private readonly Dictionary<int, PortalBurstCounter> _burstCounters = new();
    private PortalBurst? _lastBurst;

    private Channel<RawPacketEnvelope>? _packetChannel;
    private CancellationTokenSource? _cancellationTokenSource;
    private Task? _workerTask;
    private long _packetsCaptured;
    private long _albionPackets;
    private long _parseErrors;
    private bool? _isNpcapInstalled;
    private string? _lastError;
    private string? _adapterLabel;
    private bool _isCapturing;

    public CaptureService(
        SettingsService settingsService,
        MapTracker mapTracker,
        LogService logService)
    {
        _settingsService = settingsService;
        _mapTracker = mapTracker;
        _logService = logService;
        _debugPacketWriter = new DebugPacketWriter(logService);
    }

    public event EventHandler<CaptureStatusSnapshot>? StatusChanged;

    // The encrypted portal objects sent when the player joins a map (see PortalBurstCounter).
    public event EventHandler<PortalBurst>? PortalBurstSeen;

    public bool IsNpcapInstalled()
    {
        return _isNpcapInstalled ??= DetectNpcap();
    }

    // After the Npcap setup ran (NpcapInstaller).
    public bool RecheckNpcap()
    {
        _isNpcapInstalled = DetectNpcap();
        return _isNpcapInstalled.Value;
    }

    public Task StartAsync(CancellationToken cancellationToken = default)
    {
        lock (_syncRoot)
        {
            if (_isCapturing)
            {
                return Task.CompletedTask;
            }
        }

        _isNpcapInstalled = DetectNpcap();
        if (_isNpcapInstalled == false)
        {
            throw new InvalidOperationException(
                "Npcap is not installed. Click Install Npcap in Settings, or install it from https://npcap.com with \"WinPcap API-compatible mode\" checked.");
        }

        var devices = CaptureDeviceList.Instance.Select((device, index) => (device, index)).ToList();

        _cancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _packetChannel = Channel.CreateBounded<RawPacketEnvelope>(
            new BoundedChannelOptions(5000)
            {
                SingleReader = true,
                SingleWriter = false,
                FullMode = BoundedChannelFullMode.DropOldest
            });
        _parsers.Clear();
        _burstCounters.Clear();
        _workerTask = Task.Run(
            () => ProcessPacketsAsync(_packetChannel.Reader, _cancellationTokenSource.Token),
            CancellationToken.None);

        foreach (var (device, index) in devices)
        {
            PacketArrivalEventHandler handler = (_, capture) => OnPacketArrival(index, capture);
            try
            {
                device.OnPacketArrival += handler;
                device.Open(DeviceModes.None, 1000);
                TryApplyFilter(device);
                device.StartCapture();
                _openDevices.Add(new OpenDevice(device, handler));
            }
            catch (Exception exception)
            {
                device.OnPacketArrival -= handler;
                _logService.Warning($"Skipped adapter {device.Description ?? device.Name}: {exception.Message}");
            }
        }

        if (_openDevices.Count == 0)
        {
            StopAsync().GetAwaiter().GetResult();
            throw new InvalidOperationException("Could not open any network adapter. Reinstall Npcap and try again.");
        }

        lock (_syncRoot)
        {
            _packetsCaptured = 0;
            _albionPackets = 0;
            _parseErrors = 0;
            _lastError = null;
            _adapterLabel = $"All adapters ({_openDevices.Count})";
            _isCapturing = true;
        }

        _logService.Information($"Started Map Scanner on {_adapterLabel}.");
        NotifyStatusChanged();
        return Task.CompletedTask;
    }

    public async Task StopAsync()
    {
        List<OpenDevice> devices;
        Channel<RawPacketEnvelope>? packetChannel;
        CancellationTokenSource? cancellationTokenSource;
        Task? workerTask;
        bool wasCapturing;

        lock (_syncRoot)
        {
            devices = _openDevices.ToList();
            _openDevices.Clear();
            packetChannel = _packetChannel;
            cancellationTokenSource = _cancellationTokenSource;
            workerTask = _workerTask;
            _packetChannel = null;
            _cancellationTokenSource = null;
            _workerTask = null;
            wasCapturing = _isCapturing;
            _isCapturing = false;
        }

        foreach (var openDevice in devices)
        {
            try
            {
                openDevice.Device.OnPacketArrival -= openDevice.Handler;
                openDevice.Device.StopCapture();
                openDevice.Device.Close();
            }
            catch (Exception exception)
            {
                _logService.Warning($"Could not close adapter cleanly: {exception.Message}");
            }
        }

        packetChannel?.Writer.TryComplete();
        cancellationTokenSource?.Cancel();

        if (workerTask is not null)
        {
            try
            {
                await workerTask.WaitAsync(TimeSpan.FromSeconds(2));
            }
            catch (TimeoutException)
            {
                _logService.Warning("Map Scanner worker did not stop before timeout.");
            }
            catch (OperationCanceledException)
            {
                // Expected during shutdown.
            }
        }

        cancellationTokenSource?.Dispose();
        if (wasCapturing)
        {
            _logService.Information("Stopped Map Scanner.");
        }

        NotifyStatusChanged();
    }

    // Feeds a debug capture (raw-packets.jsonl) through the scanner, to test without the game.
    public Task ReplayAsync(string path, CancellationToken cancellationToken = default)
    {
        return Task.Run(async () =>
        {
            try
            {
                _logService.Information($"Replaying capture {path}.");
                var parser = new AlbionMapPacketParser();
                var burstCounter = new PortalBurstCounter();
                foreach (var line in File.ReadLines(path).Where(line => !string.IsNullOrWhiteSpace(line)))
                {
                    using var document = JsonDocument.Parse(line);
                    var root = document.RootElement;
                    var payload = Convert.FromHexString(root.GetProperty("payloadHex").GetString() ?? "");
                    var capturedAt = root.TryGetProperty("capturedAt", out var value) ? value.GetDateTime() : DateTime.UtcNow;

                    var result = parser.Parse(payload, capturedAt);
                    Dispatch(result);
                    DispatchBurst(burstCounter.Observe(payload, capturedAt, result.Signals));
                    if (result.Signals.Count > 0)
                    {
                        await Task.Delay(400, cancellationToken);
                    }
                }

                _logService.Information("Replay finished.");
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                _logService.Error($"Could not replay {path}", exception);
            }
        }, cancellationToken);
    }

    public CaptureStatusSnapshot GetStatus()
    {
        lock (_syncRoot)
        {
            return new CaptureStatusSnapshot
            {
                IsNpcapInstalled = IsNpcapInstalled(),
                IsCapturing = _isCapturing,
                AdapterLabel = _adapterLabel,
                PacketsCaptured = Interlocked.Read(ref _packetsCaptured),
                AlbionPackets = Interlocked.Read(ref _albionPackets),
                ParseErrors = Interlocked.Read(ref _parseErrors),
                LastError = _lastError
            };
        }
    }

    private void OnPacketArrival(int deviceIndex, PacketCapture capture)
    {
        try
        {
            var rawCapture = capture.GetPacket();
            Interlocked.Increment(ref _packetsCaptured);
            _packetChannel?.Writer.TryWrite(new RawPacketEnvelope(
                deviceIndex,
                rawCapture.LinkLayerType,
                rawCapture.Data.ToArray(),
                DateTime.UtcNow));
        }
        catch (Exception exception)
        {
            _lastError = exception.Message;
            _logService.Error("Failed to receive captured packet", exception);
        }
    }

    private async Task ProcessPacketsAsync(
        ChannelReader<RawPacketEnvelope> reader,
        CancellationToken cancellationToken)
    {
        await foreach (var envelope in reader.ReadAllAsync(cancellationToken))
        {
            try
            {
                var packet = ExtractPhotonPayload(envelope);
                if (packet is null)
                {
                    continue;
                }

                Interlocked.Increment(ref _albionPackets);
                if (!_parsers.TryGetValue(envelope.DeviceIndex, out var parser))
                {
                    parser = new AlbionMapPacketParser();
                    _parsers[envelope.DeviceIndex] = parser;
                }

                var debugEnabled = _settingsService.Current.DebugPacketCaptureEnabled;
                var result = parser.Parse(packet.Payload, packet.CapturedAt, debugEnabled);
                if (result.Error is not null)
                {
                    Interlocked.Increment(ref _parseErrors);
                }

                Dispatch(result);

                if (!_burstCounters.TryGetValue(envelope.DeviceIndex, out var burstCounter))
                {
                    burstCounter = new PortalBurstCounter();
                    _burstCounters[envelope.DeviceIndex] = burstCounter;
                }

                DispatchBurst(burstCounter.Observe(packet.Payload, packet.CapturedAt, result.Signals));

                if (debugEnabled)
                {
                    await _debugPacketWriter.WriteAsync(packet, result.DecodedPackets, cancellationToken);
                }
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception exception)
            {
                _lastError = exception.Message;
                _logService.Error("Failed to process captured packet", exception);
                NotifyStatusChanged();
            }
        }
    }

    private void Dispatch(MapParseResult result)
    {
        foreach (var signal in result.Signals)
        {
            _mapTracker.Apply(signal);
        }
    }

    private void DispatchBurst(PortalBurst? burst)
    {
        // The same join seen on two adapters is counted once.
        if (burst is null || (_lastBurst is { } last && last.ZoneId == burst.ZoneId &&
            (burst.JoinedAt - last.JoinedAt).Duration() < TimeSpan.FromSeconds(5)))
        {
            return;
        }

        _lastBurst = burst;
        PortalBurstSeen?.Invoke(this, burst);
    }

    private static CapturedPacketPayload? ExtractPhotonPayload(RawPacketEnvelope envelope)
    {
        var udpPacket = Packet.ParsePacket(envelope.LinkLayerType, envelope.Data).Extract<UdpPacket>();
        if (udpPacket?.PayloadData is not { Length: > 0 } payload ||
            !(PhotonPorts.Contains(udpPacket.SourcePort) || PhotonPorts.Contains(udpPacket.DestinationPort)))
        {
            return null;
        }

        return new CapturedPacketPayload
        {
            SourcePort = udpPacket.SourcePort,
            DestinationPort = udpPacket.DestinationPort,
            Payload = payload.ToArray(),
            CapturedAt = envelope.CapturedAt
        };
    }

    private void TryApplyFilter(ICaptureDevice device)
    {
        try
        {
            device.Filter = CaptureFilter;
        }
        catch (Exception exception)
        {
            _logService.Warning($"Could not apply capture filter on {device.Description ?? device.Name}; filtering in the app instead: {exception.Message}");
        }
    }

    private static bool DetectNpcap()
    {
        if (!OperatingSystem.IsWindows())
        {
            return true;
        }

        var npcapDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32", "Npcap");
        if (Directory.Exists(npcapDirectory) ||
            File.Exists(Path.Combine(npcapDirectory, "Packet.dll")) ||
            File.Exists(Path.Combine(npcapDirectory, "wpcap.dll")))
        {
            return true;
        }

        try
        {
            _ = CaptureDeviceList.Instance;
            return true;
        }
        catch
        {
            return false;
        }
    }

    private void NotifyStatusChanged()
    {
        StatusChanged?.Invoke(this, GetStatus());
    }

    public void Dispose()
    {
        StopAsync().GetAwaiter().GetResult();
    }

    private sealed record OpenDevice(ICaptureDevice Device, PacketArrivalEventHandler Handler);

    private sealed record RawPacketEnvelope(
        int DeviceIndex,
        LinkLayers LinkLayerType,
        byte[] Data,
        DateTime CapturedAt);
}
