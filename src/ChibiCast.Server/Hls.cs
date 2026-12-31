using System.Diagnostics;
using System.Security.Cryptography;

namespace ChibiCast.Server;

/// <summary>Un ffmpeg en marcha que escribe una lista HLS y sus segmentos.</summary>
public interface IHlsJob : IDisposable
{
    bool HasExited { get; }
    void Stop();
}

/// <summary>Lanza la transcodificación a HLS. Se abstrae para poder probar sin ffmpeg.</summary>
public interface IHlsEncoder
{
    bool Available { get; }

    /// <summary>Empieza a escribir <c>index.m3u8</c> y <c>seg*.ts</c> en <paramref name="outDir"/>.</summary>
    IHlsJob Start(string input, string outDir, int? maxHeight);
}

/// <summary>Transcodificación real con ffmpeg: H.264 + AAC estéreo, segmentos MPEG-TS de 6 s.</summary>
public sealed class FfmpegEncoder(string ffmpegPath, ILogger<FfmpegEncoder>? log = null) : IHlsEncoder
{
    private readonly Lazy<bool> available = new(() => Probe(ffmpegPath));

    public bool Available => available.Value;

    private static bool Probe(string path)
    {
        try
        {
            var psi = new ProcessStartInfo(path) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
            psi.ArgumentList.Add("-version");
            using var p = Process.Start(psi);
            if (p is null) return false;
            p.StandardOutput.ReadToEnd();
            return p.WaitForExit(5000) && p.ExitCode == 0;
        }
        catch (Exception) { return false; }
    }

    /// <summary>Argumentos de ffmpeg; cada valor va como argumento propio (nunca por un intérprete de órdenes).</summary>
    internal static List<string> Arguments(string input, string outDir, int? maxHeight)
    {
        var a = new List<string> { "-nostdin", "-hide_banner", "-loglevel", "error", "-y", "-i", input,
            "-map", "0:v:0", "-map", "0:a:0?", "-sn", "-dn" };
        if (maxHeight is { } h) { a.Add("-vf"); a.Add($"scale=-2:'min(ih,{h})'"); }
        a.AddRange(["-c:v", "libx264", "-preset", "veryfast", "-crf", "23", "-pix_fmt", "yuv420p",
            "-c:a", "aac", "-b:a", "160k", "-ac", "2",
            "-f", "hls", "-hls_time", "6", "-hls_playlist_type", "event",
            "-hls_segment_filename", Path.Combine(outDir, "seg%05d.ts"), Path.Combine(outDir, "index.m3u8")]);
        return a;
    }

    public IHlsJob Start(string input, string outDir, int? maxHeight)
    {
        var psi = new ProcessStartInfo(ffmpegPath) { RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        foreach (var arg in Arguments(input, outDir, maxHeight)) psi.ArgumentList.Add(arg);
        var p = Process.Start(psi) ?? throw new InvalidOperationException("No se pudo lanzar ffmpeg.");
        p.ErrorDataReceived += (_, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) log?.LogWarning("ffmpeg: {Line}", e.Data); };
        p.BeginErrorReadLine();
        return new Job(p);
    }

    private sealed class Job(Process p) : IHlsJob
    {
        public bool HasExited => p.HasExited;
        public void Stop() { try { if (!p.HasExited) p.Kill(entireProcessTree: true); } catch (InvalidOperationException) { } }
        public void Dispose() { Stop(); p.Dispose(); }
    }
}

/// <summary>
/// Sesiones de transcodificación a HLS. Una sesión por (fichero, altura); el cliente solo conoce un identificador
/// aleatorio, nunca una ruta. Las sesiones sin actividad se paran y su carpeta se borra; hay un máximo simultáneo.
/// </summary>
public sealed class HlsManager : IDisposable
{
    private sealed class Session(string token, string dir, IHlsJob job, DateTime now)
    {
        public string Token { get; } = token;
        public string Dir { get; } = dir;
        public IHlsJob Job { get; } = job;
        public DateTime LastAccess { get; set; } = now;
    }

    private readonly IHlsEncoder encoder;
    private readonly string cacheDir;
    private readonly TimeSpan idle;
    private readonly int max;
    private readonly TimeSpan readyTimeout;
    private readonly object gate = new();
    private readonly Dictionary<string, Session> byToken = [];
    private readonly Dictionary<(string, int), string> byKey = [];
    private readonly Timer sweeper;

    public HlsManager(IHlsEncoder encoder, string cacheDir, TimeSpan? idle = null, int max = 2, TimeSpan? readyTimeout = null)
    {
        this.encoder = encoder;
        this.cacheDir = cacheDir;
        this.idle = idle ?? TimeSpan.FromMinutes(5);
        this.max = Math.Max(1, max);
        this.readyTimeout = readyTimeout ?? TimeSpan.FromSeconds(40);
        try { if (Directory.Exists(cacheDir)) Directory.Delete(cacheDir, recursive: true); }   // restos de una ejecución anterior
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        Directory.CreateDirectory(cacheDir);
        sweeper = new Timer(_ => Sweep(), null, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1));
    }

    public bool Available => encoder.Available;

    /// <summary>Alturas permitidas; 0 = la del original.</summary>
    public static int NormalizeHeight(int? height) => height is null or <= 0 ? 0 : Math.Clamp(height.Value, 144, 2160);

    /// <summary>Inicia (o reutiliza) una sesión y espera a que haya algo que reproducir. Devuelve su identificador o null.</summary>
    public async Task<string?> StartAsync(string fileId, string inputPath, int? height, CancellationToken ct)
    {
        var h = NormalizeHeight(height);
        Session session;
        lock (gate)
        {
            Session? old = null;
            if (byKey.TryGetValue((fileId, h), out var existing)) byToken.TryGetValue(existing, out old);
            if (old is not null && !old.Job.HasExited)
            {
                old.LastAccess = DateTime.UtcNow;
                session = old;
            }
            else
            {
                if (old is not null) Remove(old);
                while (byToken.Count >= max) Remove(byToken.Values.OrderBy(x => x.LastAccess).First());
                var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(8)).ToLowerInvariant();
                var dir = Path.Combine(cacheDir, token);
                Directory.CreateDirectory(dir);
                session = new Session(token, dir, encoder.Start(inputPath, dir, h == 0 ? null : h), DateTime.UtcNow);
                byToken[token] = session;
                byKey[(fileId, h)] = token;
            }
        }

        var deadline = DateTime.UtcNow + readyTimeout;
        while (DateTime.UtcNow < deadline)
        {
            if (Ready(session.Dir)) return session.Token;
            if (session.Job.HasExited && !Ready(session.Dir)) break;
            await Task.Delay(100, ct);
        }
        lock (gate) Remove(session);
        return null;
    }

    private static bool Ready(string dir)
    {
        var list = Path.Combine(dir, "index.m3u8");
        try { return File.Exists(list) && File.ReadAllText(list).Contains("#EXTINF", StringComparison.Ordinal); }
        catch (IOException) { return false; }
    }

    /// <summary>Ruta de un fichero de la sesión (lista o segmento), o null si no existe. El nombre se valida estrictamente.</summary>
    public string? Resolve(string token, string file)
    {
        if (!IsSafeName(file)) return null;
        lock (gate)
        {
            if (!byToken.TryGetValue(token, out var s)) return null;
            s.LastAccess = DateTime.UtcNow;
            var path = Path.Combine(s.Dir, file);
            return File.Exists(path) ? path : null;
        }
    }

    internal static bool IsSafeName(string file) =>
        file.Length is > 0 and <= 40 &&
        file.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_') &&
        !file.Contains("..") &&
        (file.EndsWith(".m3u8", StringComparison.Ordinal) || file.EndsWith(".ts", StringComparison.Ordinal));

    /// <summary>Para las sesiones sin actividad. Público para poder probarlo.</summary>
    public void Sweep(DateTime? nowUtc = null)
    {
        var now = nowUtc ?? DateTime.UtcNow;
        lock (gate)
            foreach (var s in byToken.Values.Where(x => now - x.LastAccess > idle || x.Job.HasExited && now - x.LastAccess > TimeSpan.FromMinutes(1)).ToList())
                Remove(s);
    }

    public int ActiveSessions { get { lock (gate) return byToken.Count; } }

    private void Remove(Session s)
    {
        byToken.Remove(s.Token);
        foreach (var k in byKey.Where(kv => kv.Value == s.Token).Select(kv => kv.Key).ToList()) byKey.Remove(k);
        s.Job.Dispose();
        try { Directory.Delete(s.Dir, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    public void Dispose()
    {
        sweeper.Dispose();
        lock (gate) foreach (var s in byToken.Values.ToList()) Remove(s);
    }
}
