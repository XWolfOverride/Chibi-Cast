using System.Security.Cryptography;
using System.Text;

namespace ChibiCast.Server;

/// <summary>
/// Cuenta técnica para accesos no interactivos (scripts, pruebas, tareas): entra con <c>Authorization: Bearer</c>
/// sin pasar por el inicio de sesión. Se configura en <c>config.json</c> (<c>technicalUser</c>) y <b>su estado se lee
/// del fichero cada vez que se usa</b> (con una comprobación de la fecha del fichero como mucho una vez por segundo):
/// activarla, desactivarla o cambiar la clave no exige reiniciar el servidor.
/// </summary>
public sealed class TechnicalUser(string configPath, TimeProvider? clock = null)
{
    /// <summary>Una clave más corta no se admite nunca, esté o no activada la cuenta.</summary>
    public const int MinimumTokenLength = 24;

    private readonly TimeProvider clock = clock ?? TimeProvider.System;
    private readonly object gate = new();
    private TechnicalUserConfig current = new();
    private DateTime lastWrite = DateTime.MinValue;
    private DateTimeOffset nextCheck = DateTimeOffset.MinValue;

    /// <summary>Configuración vigente (se recarga si el fichero cambió).</summary>
    public TechnicalUserConfig Current
    {
        get
        {
            lock (gate)
            {
                var now = clock.GetUtcNow();
                if (now < nextCheck) return current;
                nextCheck = now.AddSeconds(1);
                try
                {
                    var write = File.Exists(configPath) ? File.GetLastWriteTimeUtc(configPath) : DateTime.MinValue;
                    if (write != lastWrite)
                    {
                        current = File.Exists(configPath) ? ServerConfig.Load(configPath).TechnicalUser : new TechnicalUserConfig();
                        lastWrite = write;
                    }
                }
                catch (Exception e) when (e is IOException or System.Text.Json.JsonException or UnauthorizedAccessException)
                {
                    // Fichero a medio escribir o con un error: se conserva lo último válido y se reintenta en un segundo.
                }
                return current;
            }
        }
    }

    public bool Enabled => Current.Enabled && !string.IsNullOrEmpty(Current.Token) && Current.Token.Length >= MinimumTokenLength;

    public bool IsAdmin => Current.Admin;

    /// <summary>¿Trae la petición la clave de la cuenta técnica, y está activada? Solo vale por cabecera, nunca por cookie.</summary>
    public bool IsValid(HttpRequest request)
    {
        var cfg = Current;
        if (!cfg.Enabled || string.IsNullOrEmpty(cfg.Token) || cfg.Token.Length < MinimumTokenLength) return false;
        var header = request.Headers.Authorization.ToString();
        if (!header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)) return false;
        var a = SHA256.HashData(Encoding.UTF8.GetBytes(cfg.Token));
        var b = SHA256.HashData(Encoding.UTF8.GetBytes(header[7..].Trim()));
        return CryptographicOperations.FixedTimeEquals(a, b);
    }
}

/// <summary>El acceso del servidor: la cuenta técnica (si está activada) o el proveedor de identidad registrado.</summary>
public sealed class AccessGate(IAccess inner, TechnicalUser technical) : IAccess
{
    public IAccess Inner { get; } = inner;

    public string Mode => Inner.Mode;
    public bool Required => Inner.Required;

    public bool IsAuthorized(HttpRequest request) => technical.IsValid(request) || Inner.IsAuthorized(request);

    public bool IsAdmin(HttpRequest request) => technical.IsValid(request) ? technical.IsAdmin : Inner.IsAdmin(request);

    public string? UserName(HttpRequest request) => technical.IsValid(request) ? "técnico" : Inner.UserName(request);

    public string? UserId(HttpRequest request) => technical.IsValid(request) ? "tecnico" : Inner.UserId(request);
}
