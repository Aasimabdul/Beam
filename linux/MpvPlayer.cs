using System.Diagnostics;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace Beam.Linux;

internal sealed class MpvPlayer : IPlayer, IDisposable
{
    private readonly string socketPath = Path.Combine(Path.GetTempPath(), "beam-mpv-" + Environment.ProcessId + ".sock");
    private Process? process;
    private int volume = 80;
    private int brightness;
    private bool muted;
    private readonly object gate = new();

    private long positionMs;
    private long durationMs;
    private int requestId;

    /// <summary>Last position read from mpv (0 until <see cref="Refresh"/> has succeeded).</summary>
    public long PositionMs => Interlocked.Read(ref positionMs);
    /// <summary>Last duration read from mpv (0 for pictures, live streams or when nothing is loaded).</summary>
    public long DurationMs => Interlocked.Read(ref durationMs);
    public int Volume => volume;
    public bool Muted => muted;
    public int Brightness => brightness;

    public void Start()
    {
        if (process is { HasExited: false }) return;
        if (!CommandExists("mpv"))
            throw new InvalidOperationException("mpv is required. Install it with your distro package manager (for example: sudo apt install mpv).");
        try { File.Delete(socketPath); } catch { }

        var start = new ProcessStartInfo("mpv")
        {
            UseShellExecute = false,
            CreateNoWindow = true
        };
        // Output is not redirected: an unread pipe would eventually fill up and freeze mpv.
        start.ArgumentList.Add("--really-quiet");
        start.ArgumentList.Add("--title=Beam Cast: ${media-title}");
        start.ArgumentList.Add("--idle=yes");
        start.ArgumentList.Add("--input-terminal=no");
        start.ArgumentList.Add("--no-config");
        start.ArgumentList.Add("--input-ipc-server=" + socketPath);
        process = Process.Start(start) ?? throw new InvalidOperationException("Could not start mpv.");

        // mpv creates its IPC socket asynchronously. Wait briefly so the first cast command
        // is not lost if a sender connects immediately after Beam starts.
        var deadline = DateTime.UtcNow.AddSeconds(3);
        while (!File.Exists(socketPath) && DateTime.UtcNow < deadline &&
               process is { HasExited: false })
            Thread.Sleep(25);

        if (!File.Exists(socketPath))
            throw new InvalidOperationException("mpv started but its control socket did not become ready.");
        SetVolume(volume);
        SetMute(muted);
    }

    private static bool CommandExists(string name)
    {
        var paths = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator);
        return paths.Any(p => File.Exists(Path.Combine(p, name)));
    }

    private void Send(params object[] command)
    {
        lock (gate)
        {
            if (process is not { HasExited: false }) Start();
            var payload = JsonSerializer.Serialize(new { command });
            using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            socket.Connect(new UnixDomainSocketEndPoint(socketPath));
            var bytes = Encoding.UTF8.GetBytes(payload + "\n");
            socket.Send(bytes);
        }
    }

    public void Load(string uri, string meta, string kind, string title) => Send("loadfile", uri, "replace");
    public void Play() => Send("set_property", "pause", false);
    public void Pause() => Send("set_property", "pause", true);
    public void Stop() => Send("stop");
    public void Seek(long ms) => Send("seek", ms / 1000.0, "absolute");
    public void SetVolume(int percent) { volume = Math.Clamp(percent, 0, 100); Send("set_property", "volume", volume); }
    public void SetMute(bool mute) { muted = mute; Send("set_property", "mute", mute); }
    public void SetBrightness(int percent)
    {
        brightness = Math.Clamp(percent, -100, 100);
        Send("set_property", "brightness", brightness);
    }

    public void SetAspectRatio(string ratio)
    {
        var value = ratio switch
        {
            "4:3" => 4.0 / 3.0,
            "16:9" => 16.0 / 9.0,
            "21:9" => 21.0 / 9.0,
            _ => 0.0 // Let mpv use the media's native aspect ratio.
        };
        Send("set_property", "video-aspect-override", value);
    }

    /// <summary>Reads one property from mpv; null when mpv is not running or does not answer in time.</summary>
    private string? Query(string property)
    {
        lock (gate)
        {
            if (process is not { HasExited: false } || !File.Exists(socketPath)) return null;
            try
            {
                int id = ++requestId;
                using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
                socket.ReceiveTimeout = 300;
                socket.Connect(new UnixDomainSocketEndPoint(socketPath));
                socket.Send(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { command = new object[] { "get_property", property }, request_id = id }) + "\n"));
                var buffer = new byte[4096];
                var text = new StringBuilder();
                var deadline = DateTime.UtcNow.AddMilliseconds(400);
                while (DateTime.UtcNow < deadline)
                {
                    int n = socket.Receive(buffer);
                    if (n <= 0) return null;
                    text.Append(Encoding.UTF8.GetString(buffer, 0, n));
                    foreach (var line in text.ToString().Split('\n'))
                    {
                        if (!line.StartsWith('{') || !line.EndsWith('}')) continue;
                        using var doc = JsonDocument.Parse(line);
                        var root = doc.RootElement;
                        if (!root.TryGetProperty("request_id", out var rid) || rid.GetInt32() != id) continue;
                        if (!root.TryGetProperty("error", out var err) || err.GetString() != "success") return null;
                        return root.TryGetProperty("data", out var data) ? data.ToString() : null;
                    }
                }
            }
            catch (Exception ex) when (ex is SocketException or IOException or JsonException or InvalidOperationException or FormatException)
            {
                return null;
            }
            return null;
        }
    }

    private static long Millis(string? seconds) =>
        double.TryParse(seconds, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) && v >= 0
            ? (long)(v * 1000) : 0;

    /// <summary>Polls mpv for the real position and duration. Call off the UI thread.</summary>
    public void Refresh()
    {
        Interlocked.Exchange(ref positionMs, Millis(Query("time-pos")));
        Interlocked.Exchange(ref durationMs, Millis(Query("duration")));
    }

    public void TogglePause() => Send("cycle", "pause");
    public void SetFullscreen(bool on) => Send("set_property", "fullscreen", on);

    /// <summary>Picture mode: "Fit", "Fill" (zoom, trims edges), "Original" (native pixels) or "Stretch" (distorts).</summary>
    public void SetPictureMode(string mode)
    {
        bool fill = mode == "Fill", original = mode == "Original", stretch = mode == "Stretch";
        Send("set_property", "keepaspect", !stretch);
        Send("set_property", "panscan", fill ? 1.0 : 0.0);
        Send("set_property", "video-unscaled", original ? "yes" : "no");
    }

    public void Dispose()
    {
        try { if (process is { HasExited: false }) process.Kill(true); } catch { }
        process?.Dispose();
        try { File.Delete(socketPath); } catch { }
    }
}
