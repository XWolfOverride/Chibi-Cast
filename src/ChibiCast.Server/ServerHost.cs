using ChibiCast;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.FileProviders;

namespace ChibiCast.Server;

/// <summary>Lo que un host necesita saber del servidor mientras lo monta.</summary>
public sealed record ServerContext(WebApplicationBuilder Builder, ServerConfig Config, string DataDir);

/// <summary>
/// Montaje del servidor, compartido por <c>ChibiCast.Server</c> y por los hosts que añaden un proveedor de identidad:
/// estos registran su <see cref="IAccess"/> sobre el de serie y pueden enganchar su middleware (autenticación) justo
/// antes del control de acceso.
/// </summary>
public static class ServerHost
{
    public static ServerContext CreateBuilder(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);

        // Única variable de entorno propia: dónde está la carpeta de datos (config.json, catálogo). En Docker: /data.
        var dataDir = Path.GetFullPath(
            builder.Configuration["Chibicast:DataDir"] ?? Environment.GetEnvironmentVariable("CHIBICAST_DATA") ?? "data");
        Directory.CreateDirectory(dataDir);

        var config = ServerConfig.Load(Path.Combine(dataDir, "config.json"));
        builder.Services.AddSingleton(config);
        builder.Services.AddSingleton(new CatalogEngine(Path.Combine(dataDir, "catalogo.json")));
        builder.Services.AddHostedService<CatalogService>();
        var metadata = new MetadataStore(Path.Combine(dataDir, "metadatos.json"));
        metadata.Load();
        builder.Services.AddSingleton(metadata);
        builder.Services.AddSingleton<MetaView>();
        builder.Services.AddSingleton(new ImageCache(Path.Combine(dataDir, "cache", "img")));
        builder.Services.AddSingleton(new ManualImages(Path.Combine(dataDir, "manual")));
        var userStore = new UserStore(Path.Combine(dataDir, "usuarios.json"));
        userStore.Load();
        builder.Services.AddSingleton(userStore);
        builder.Services.AddSingleton(new WebAssets(Path.Combine(AppContext.BaseDirectory, "web")));
        var libraryAccess = new LibraryAccess(Path.Combine(dataDir, "bibliotecas.json"));
        libraryAccess.Load();
        builder.Services.AddSingleton(libraryAccess);
        builder.Services.AddSingleton(sp => new PlexImportService(() => new HttpClient { Timeout = TimeSpan.FromSeconds(90) },
            sp.GetRequiredService<ILogger<PlexImportService>>(), sp.GetService<IMetadataProvider>()));
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddScoped<UserCatalog>();
        builder.Services.AddSingleton(new CoverCache(Path.Combine(dataDir, "cache", "cover")));
        builder.Services.AddSingleton<MetadataTrigger>();
        if (!string.IsNullOrWhiteSpace(config.Metadata.TmdbKey))
        {
            var provider = new TmdbProvider(new HttpClient { Timeout = TimeSpan.FromSeconds(30) },
                config.Metadata.TmdbKey, config.Metadata.Language);
            builder.Services.AddSingleton<IMetadataProvider>(provider);
            builder.Services.AddSingleton(new MetadataFetcher(provider, metadata));
            builder.Services.AddHostedService<MetadataService>();
        }
        builder.Services.AddSingleton<IAccess, TokenAccess>();
        builder.Services.AddSingleton(new TechnicalUser(Path.Combine(dataDir, "config.json")));
        builder.Services.AddSingleton<AccessGate>();
        builder.Services.AddSingleton<IHlsEncoder>(sp => new FfmpegEncoder(config.FfmpegPath, sp.GetService<ILogger<FfmpegEncoder>>()));
        builder.Services.AddSingleton(sp => new HlsManager(sp.GetRequiredService<IHlsEncoder>(),
            Path.Combine(dataDir, "cache", "hls"), max: config.MaxTranscodes));
        builder.Services.ConfigureHttpJsonOptions(o =>
            o.SerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter()));
        // Claves de las cookies de sesión y de antifalsificación: en disco, para que un reinicio no cierre las sesiones.
        builder.Services.AddDataProtection()
            .SetApplicationName("ChibiCast")
            .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(dataDir, "keys")));
        return new ServerContext(builder, config, dataDir);
    }

    /// <param name="beforeAccess">Se ejecuta justo antes del control de acceso (por ejemplo, la autenticación).</param>
    public static WebApplication Build(ServerContext context, Action<WebApplication>? beforeAccess = null)
    {
        var app = context.Builder.Build();

        if (string.IsNullOrEmpty(context.Config.AccessToken) && app.Services.GetRequiredService<AccessGate>().Inner is TokenAccess)
            app.Logger.LogWarning("Sin AccessToken en config.json: la API es accesible sin clave. Úsalo solo en una red de confianza.");
        if (!app.Services.GetRequiredService<HlsManager>().Available)
            app.Logger.LogWarning("ffmpeg no disponible ({Path}): sin transcodificación HLS; solo reproducción directa.",
                context.Config.FfmpegPath);

        beforeAccess?.Invoke(app);
        app.UseMiddleware<AccessMiddleware>();

        var webDir = Path.Combine(AppContext.BaseDirectory, "web");
        if (Directory.Exists(webDir))
        {
            var files = new PhysicalFileProvider(webDir);
            app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = files });
            // Siempre se revalidan (ETag): una aplicación nueva llega en cuanto se recarga, sin esperar a que caduque nada.
            app.UseStaticFiles(new StaticFileOptions
            {
                FileProvider = files,
                OnPrepareResponse = c => c.Context.Response.Headers.CacheControl = "no-cache",
            });
        }

        app.MapApi();
        return app;
    }
}
