namespace ChibiCast.Server;

/// <summary>
/// Servicio de fondo: carga el catálogo guardado, reescanea las bibliotecas al arrancar y cada cierto tiempo, y calcula
/// los SHA-1 pendientes. El resto de peticiones leen siempre la instantánea vigente.
/// </summary>
public sealed class CatalogService(CatalogEngine engine, ServerConfig config, ILogger<CatalogService> log) : BackgroundService
{
    private const int HashBatchSize = 20;

    private readonly TaskCompletionSource initial = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Se completa al terminar la primera pasada (escaneo de arranque y SHA-1 pendientes). Las pruebas la esperan para no competir con ella por los ficheros.</summary>
    public Task InitialPass => initial.Task;

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        engine.Load();
        var interval = config.ScanIntervalMinutes > 0 ? TimeSpan.FromMinutes(config.ScanIntervalMinutes) : (TimeSpan?)null;

        while (!ct.IsCancellationRequested)
        {
            try
            {
                var result = await engine.RescanAsync(config.ToLibraries(), ct);
                foreach (var p in result.Problems) log.LogWarning("{Problem}", p);
                log.LogInformation("Catálogo: {Movies} películas, {Shows} series, {Artists} artistas.",
                    engine.Current.Movies.Count, engine.Current.Shows.Count, engine.Current.Artists.Count);

                // Por lotes: cada uno se guarda al terminar, así un reinicio no tira horas de lectura de disco.
                var total = 0;
                int batch;
                while ((batch = await engine.HashPendingAsync(HashBatchSize, ct)) > 0)
                {
                    total += batch;
                    log.LogInformation("SHA-1: {Total} ficheros calculados.", total);
                }
                if (total > 0) log.LogInformation("SHA-1 calculado para {Count} ficheros.", total);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                initial.TrySetResult();
                return;
            }
            catch (Exception e)
            {
                log.LogError(e, "Error al reescanear las bibliotecas.");
            }
            initial.TrySetResult();

            if (interval is null) return;
            try { await Task.Delay(interval.Value, ct); }
            catch (OperationCanceledException) { return; }
        }
    }
}
