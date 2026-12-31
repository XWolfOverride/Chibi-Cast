using Id.Client;
using ChibiCast.Hub;
using ChibiCast.Server;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.HttpOverrides;

namespace ChibiCast.Hub;

public static class HubProgram
{
    public static void Main(string[] args)
    {
        if (ServerHost.TryRunCommand(args) is { } exit) { Environment.ExitCode = exit; return; }
        var context = ServerHost.CreateBuilder(args);
        var hub = context.Config.Hub;

        // Sin sección «hub» en config.json se comporta como el servidor normal (clave única).
        if (hub is null)
        {
            ServerHost.Build(context).Run();
            return;
        }

        var builder = context.Builder;
        var identity = builder.AddIdApp(new IdAppDefinition
        {
            ClientId = hub.ClientId,
            Name = "Chibi Cast",
            AppUrl = hub.AppUrl,
            Authority = hub.Authority,
            DataFile = Path.Combine(context.DataDir, "hub.json"),
            Roles = [],                      // solo se distingue «admin»; el hub decide quién entra por grupos
        });
        builder.Services.AddSingleton<IAccess>(new HubAccess(identity));

        // Detrás de nginx en la misma máquina: el contenedor solo se publica en 127.0.0.1 y confía en sus cabeceras.
        builder.Services.Configure<ForwardedHeadersOptions>(o =>
        {
            o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            o.KnownIPNetworks.Clear();
            o.KnownProxies.Clear();
        });

        if (identity.IsEnrolled)
        {
            builder.AddCreepSignIn(identity, new SignInOptions
            {
                Cookie = "chibicast",
                Lifetime = TimeSpan.FromDays(30),
                Lasting = true,
                ApiResponses = true,         // la página decide cuándo ir al hub
            });
            builder.Services.AddAuthorization();
            builder.Services.AddAntiforgery();
        }

        var app = ServerHost.Build(context, app =>
        {
            app.UseForwardedHeaders();
            app.MapIdApp();                  // el hub llama aquí para dar de alta y configurar

            if (!identity.IsEnrolled)
            {
                app.Logger.LogWarning(
                    "Sin alta en el hub ({Authority}): solicitud enviada; un administrador debe aprobarla en «Solicitudes».",
                    hub.Authority);
                return;
            }

            app.UseAuthentication();
            app.UseAuthorization();
            app.MapGet("/login", () => Results.Challenge(
                new AuthenticationProperties { RedirectUri = "/" }, [OpenIdConnectDefaults.AuthenticationScheme]))
                .AllowAnonymous();
            app.MapGet("/denied", () => Results.Text("Sin acceso a Chibi Cast. / No access to Chibi Cast.", "text/plain; charset=utf-8",
                statusCode: StatusCodes.Status403Forbidden)).AllowAnonymous();
            app.MapCreepSignOut(new Uri(hub.AppUrl));
        });
        app.Run();
    }
}
