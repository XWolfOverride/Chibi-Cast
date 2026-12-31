using ChibiCast.Server;

var app = ServerHost.Build(ServerHost.CreateBuilder(args));
app.Run();

/// <summary>Necesario para las pruebas de integración.</summary>
public partial class Program;
