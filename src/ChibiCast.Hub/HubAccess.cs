using Id.Client;
using ChibiCast.Server;

namespace ChibiCast.Hub;

/// <summary>
/// Acceso por el hub: entra quien el hub deje (los grupos asignados a la aplicación); es administrador quien llegue con
/// el grupo <c>admin</c>. Mientras la aplicación no esté dada de alta nadie entra y el cliente lo muestra.
/// </summary>
public sealed class HubAccess(IdApp app) : IAccess
{
    public string Mode => app.IsEnrolled ? "hub" : "hub-pending";
    public bool Required => true;

    public bool IsAuthorized(HttpRequest request) =>
        app.IsEnrolled && request.HttpContext.User.Identity?.IsAuthenticated == true;

    public bool IsAdmin(HttpRequest request) => IsAuthorized(request) && request.HttpContext.User.IsInRole("admin");

    public string? UserName(HttpRequest request) =>
        IsAuthorized(request) ? request.HttpContext.User.FindFirst("name")?.Value : null;

    /// <summary>El «sujeto» que da el hub, que no cambia; si no llegara, el nombre (mejor eso que mezclar usuarios).</summary>
    public string? UserId(HttpRequest request)
    {
        if (!IsAuthorized(request)) return null;
        var user = request.HttpContext.User;
        var id = user.FindFirst("sub")?.Value ?? user.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
            ?? user.FindFirst("name")?.Value;
        return string.IsNullOrWhiteSpace(id) ? null : "hub:" + id;
    }
}
