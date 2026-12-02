using System.Net.Sockets;

namespace Beam.Linux;

internal sealed class LinuxReceiver : IDisposable
{
    private readonly MpvPlayer player;
    private MiniHttp? http;
    private SsdpServer? ssdp;
    public UpnpDevice? Device { get; private set; }
    public int Port { get; private set; }
    public SsdpServer? Ssdp => ssdp;
    public bool IsRunning { get; private set; }
    public string Name { get; private set; } = "Beam Cast (" + Environment.MachineName + ")";
    public string Uuid { get; } = Guid.NewGuid().ToString();

    public LinuxReceiver(MpvPlayer player) => this.player = player;

    public void Start()
    {
        if (IsRunning) return;
        player.Start();
        Device = new UpnpDevice(Uuid, Name, player);
        http = new MiniHttp(Device);
        try { Port = http.Start(49152); }
        catch (SocketException) { Port = http.Start(0); }
        ssdp = new SsdpServer(Uuid, Port);
        try { ssdp.Start(); }
        catch
        {
            http.Stop();
            Device.Shutdown();
            throw;
        }
        IsRunning = true;
    }

    public void Rename(string name)
    {
        var clean = name.Trim();
        if (clean.Length == 0) throw new ArgumentException("Device name cannot be empty.", nameof(name));
        Name = clean;
        Device?.SetName(clean);
    }

    public void Stop()
    {
        IsRunning = false;
        try { ssdp?.Shutdown(); } catch { }
        try { http?.Stop(); } catch { }
        try { Device?.Shutdown(); } catch { }
        ssdp = null; http = null; Device = null;
        player.Stop();
    }

    public void Dispose() { Stop(); player.Dispose(); }
}
