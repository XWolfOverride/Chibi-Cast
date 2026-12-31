using System.Security.Cryptography;
using System.Text;

namespace ChibiCast.Server;

/// <summary>
/// Control de acceso a la API. Es intercambiable: <see cref="TokenAccess"/> (clave única) viene de serie y el host que
/// integre un proveedor de identidad registra el suyo después.
/// </summary>
public interface IAccess
{
    /// <summary>"none", "token", "hub"... Lo ve el cliente para saber cómo iniciar sesión.</summary>
    string Mode { get; }

    bool Required { get; }
    bool IsAuthorized(HttpRequest request);

    /// <summary>Puede lanzar tareas de mantenimiento (reescanear).</summary>
    bool IsAdmin(HttpRequest request);

    string? UserName(HttpRequest request);

    /// <summary>
    /// Identificador estable del usuario (no cambia aunque cambie su nombre): con él se guardan sus valoraciones y
    /// playlists. Con clave única todos son el mismo usuario.
    /// </summary>
    string? UserId(HttpRequest request);
}

/// <summary>
/// Clave única compartida (<c>AccessToken</c>). Se acepta como cookie (la fija <c>POST /api/login</c>, y es lo que usan
/// las etiquetas de vídeo y audio) o como <c>Authorization: Bearer</c>. Quien entra con la clave es administrador.
/// </summary>
public sealed class TokenAccess(ServerConfig config) : IAccess
{
    public const string CookieName = "chibicast";

    public string Mode => Required ? "token" : "none";
    public bool Required => !string.IsNullOrEmpty(config.AccessToken);

    public bool IsValid(string? candidate)
    {
        if (!Required) return true;
        if (string.IsNullOrEmpty(candidate)) return false;
        // Se comparan los resúmenes para no filtrar la longitud ni el contenido por el tiempo de respuesta.
        var a = SHA256.HashData(Encoding.UTF8.GetBytes(config.AccessToken!));
        var b = SHA256.HashData(Encoding.UTF8.GetBytes(candidate));
        return CryptographicOperations.FixedTimeEquals(a, b);
    }

    public bool IsAuthorized(HttpRequest request)
    {
        if (!Required) return true;
        if (request.Cookies.TryGetValue(CookieName, out var cookie) && IsValid(cookie)) return true;

        var header = request.Headers.Authorization.ToString();
        return header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) && IsValid(header[7..].Trim());
    }

    public bool IsAdmin(HttpRequest request) => IsAuthorized(request);
    public string? UserName(HttpRequest request) => null;
    public string? UserId(HttpRequest request) => IsAuthorized(request) ? "local" : null;
}

/// <summary>Exige acceso en toda la API, salvo el estado y el inicio de sesión.</summary>
public sealed class AccessMiddleware(RequestDelegate next, AccessGate access, UserStore users)
{
    public Task InvokeAsync(HttpContext ctx)
    {
        var path = ctx.Request.Path;
        var isApi = path.StartsWithSegments("/api");
        var open = path.StartsWithSegments("/api/status") || path.StartsWithSegments("/api/login");
        if (isApi && !open && !access.IsAuthorized(ctx.Request))
        {
            ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        }
        // Quien entra queda registrado como usuario conocido (para poder compartir con él).
        if (isApi && !open && access.UserId(ctx.Request) is { } id && id != "tecnico") users.Touch(id, access.UserName(ctx.Request));
        return next(ctx);
    }
}
