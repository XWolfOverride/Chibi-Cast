using ChibiCast.Server;

if (ServerHost.TryRunCommand(args) is { } exit) return exit;

var app = ServerHost.Build(ServerHost.CreateBuilder(args));
app.Run();
return 0;

/// <summary>Necesario para las pruebas de integración.</summary>
public partial class Program;
