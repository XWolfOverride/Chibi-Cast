using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace ChibiCast.Server;

public sealed record Account(string Id, string Name, string Hash, bool Admin, DateTime CreatedUtc);
public sealed record AccountDto(string Id, string Name, bool Admin, DateTime Created);
public sealed record NewAccountBody(string? Name, string? Password, bool Admin = false);
public sealed record EditAccountBody(string? Password, bool? Admin);
public sealed record PasswordBody(string? Current, string? Password);

/// <summary>
/// Cuentas locales (usuario y contraseña) para quien no tiene un hub de identidad. Van en <c>cuentas.json</c> de la carpeta
/// de datos, con la contraseña solo como resumen (PBKDF2-SHA256 con sal propia: nunca en claro). Se gestionan desde la
/// interfaz (administradores) o con la línea de comandos (<c>user add|passwd|remove|list</c>).
/// </summary>
public sealed class LocalAccounts(string? path = null, int iterations = 310_000)
{
    public const int MinPassword = 8, MaxPassword = 200;

    private static readonly Regex NameRule = new(@"^[\p{L}\p{N}._@ -]{1,32}$", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    private sealed class Data { public List<Account> Accounts { get; set; } = []; }

    private readonly object gate = new();
    private Data data = new();
    // Para tardar lo mismo si el usuario no existe y no delatar qué nombres hay.
    private readonly string dummy = Hash("sin usuario", 1000);

    public void Load()
    {
        if (path is null || !File.Exists(path)) return;
        lock (gate) data = JsonSerializer.Deserialize<Data>(File.ReadAllText(path), Json) ?? new Data();
    }

    public IReadOnlyList<Account> All() { lock (gate) return data.Accounts.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList(); }
    public bool Any() { lock (gate) return data.Accounts.Count > 0; }
    public Account? Find(string id) { lock (gate) return data.Accounts.FirstOrDefault(a => a.Id == id); }
    public Account? FindByName(string? name)
    {
        var n = name?.Trim();
        if (string.IsNullOrEmpty(n)) return null;
        lock (gate) return data.Accounts.FirstOrDefault(a => a.Name.Equals(n, StringComparison.CurrentCultureIgnoreCase));
    }

    /// <summary>Marca de la contraseña actual: si cambia, las sesiones abiertas dejan de valer.</summary>
    public static string Stamp(Account a) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(a.Hash)))[..16];

    /// <summary>La cuenta si el usuario y la contraseña son correctos; si no, <c>null</c> (con el mismo coste de tiempo).</summary>
    public Account? Verify(string? name, string? password)
    {
        var account = FindByName(name);
        var pwd = password ?? "";
        var ok = pwd.Length <= MaxPassword && Check(pwd, account?.Hash ?? dummy);
        return ok ? account : null;
    }

    /// <summary>Códigos de error: <c>name</c>, <c>password</c>, <c>exists</c>, <c>lastAdmin</c>, <c>notFound</c>.</summary>
    public (Account? Account, string? Error) Create(string? name, string? password, bool admin)
    {
        var n = name?.Trim() ?? "";
        if (!NameRule.IsMatch(n)) return (null, "name");
        if (!ValidPassword(password)) return (null, "password");
        lock (gate)
        {
            if (data.Accounts.Any(a => a.Name.Equals(n, StringComparison.CurrentCultureIgnoreCase))) return (null, "exists");
            var account = new Account(Guid.NewGuid().ToString("N")[..12], n, HashPassword(password!), admin, DateTime.UtcNow);
            data.Accounts.Add(account);
            SaveLocked();
            return (account, null);
        }
    }

    public string? SetPassword(string id, string? password)
    {
        if (!ValidPassword(password)) return "password";
        lock (gate)
        {
            var i = data.Accounts.FindIndex(a => a.Id == id);
            if (i < 0) return "notFound";
            data.Accounts[i] = data.Accounts[i] with { Hash = HashPassword(password!) };
            SaveLocked();
            return null;
        }
    }

    public string? SetAdmin(string id, bool admin)
    {
        lock (gate)
        {
            var i = data.Accounts.FindIndex(a => a.Id == id);
            if (i < 0) return "notFound";
            if (!admin && data.Accounts[i].Admin && data.Accounts.Count(a => a.Admin) == 1) return "lastAdmin";
            data.Accounts[i] = data.Accounts[i] with { Admin = admin };
            SaveLocked();
            return null;
        }
    }

    public string? Remove(string id)
    {
        lock (gate)
        {
            var account = data.Accounts.FirstOrDefault(a => a.Id == id);
            if (account is null) return "notFound";
            if (account.Admin && data.Accounts.Count(a => a.Admin) == 1) return "lastAdmin";
            data.Accounts.Remove(account);
            SaveLocked();
            return null;
        }
    }

    private static bool ValidPassword(string? p) => p is not null && p.Length >= MinPassword && p.Length <= MaxPassword;

    private string HashPassword(string password) => Hash(password, iterations);

    private static string Hash(string password, int iterations)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, 32);
        return $"pbkdf2-sha256${iterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}";
    }

    private static bool Check(string password, string stored)
    {
        var p = stored.Split('$');
        // El tope de iteraciones evita que un fichero estropeado (o manipulado) deje al servidor calculando sin fin.
        if (p.Length != 4 || p[0] != "pbkdf2-sha256" || !int.TryParse(p[1], out var it) || it < 1 || it > 5_000_000) return false;
        try
        {
            var expected = Convert.FromBase64String(p[3]);
            var actual = Rfc2898DeriveBytes.Pbkdf2(password, Convert.FromBase64String(p[2]), it, HashAlgorithmName.SHA256, expected.Length);
            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        catch (FormatException) { return false; }
    }

    private void SaveLocked()
    {
        if (path is null) return;
        var full = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        var tmp = full + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(data, Json));
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(tmp, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        File.Move(tmp, full, overwrite: true);
    }
}

/// <summary>
/// Límite de intentos fallidos: 5 seguidos con el mismo nombre en 10 minutos bloquean ese nombre 5 minutos; y si en total
/// fallan demasiados (60 en 10 minutos), se frena todo el inicio de sesión un minuto. No se mira la dirección del cliente:
/// detrás de un proxy es la del proxy y bloquearía a todos.
/// </summary>
public sealed class LoginThrottle(TimeProvider? clock = null)
{
    private const int PerName = 5, Total = 60;
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(10), Lock = TimeSpan.FromMinutes(5), Brake = TimeSpan.FromMinutes(1);

    private readonly TimeProvider clock = clock ?? TimeProvider.System;
    private readonly object gate = new();
    private readonly Dictionary<string, (int Count, DateTimeOffset First, DateTimeOffset LockedUntil)> names = [];
    private readonly Queue<DateTimeOffset> all = new();
    private DateTimeOffset brakeUntil;

    private static string Key(string? name) => (name ?? "").Trim().ToLowerInvariant();

    /// <summary>¿Hay que esperar antes de dejar probar a este nombre? (y cuánto).</summary>
    public bool Blocked(string? name, out TimeSpan wait)
    {
        lock (gate)
        {
            var now = clock.GetUtcNow();
            var until = brakeUntil;
            if (names.TryGetValue(Key(name), out var e) && e.LockedUntil > until) until = e.LockedUntil;
            wait = until > now ? until - now : TimeSpan.Zero;
            return wait > TimeSpan.Zero;
        }
    }

    public void Failed(string? name)
    {
        lock (gate)
        {
            var now = clock.GetUtcNow();
            while (all.Count > 0 && now - all.Peek() > Window) all.Dequeue();
            all.Enqueue(now);
            if (all.Count >= Total) { brakeUntil = now + Brake; all.Clear(); }
            if (names.Count > 1000) foreach (var k in names.Where(x => now - x.Value.First > Window && x.Value.LockedUntil < now).Select(x => x.Key).ToList()) names.Remove(k);
            var key = Key(name);
            names.TryGetValue(key, out var e);
            if (e.Count == 0 || now - e.First > Window) e = (0, now, default);
            e.Count++;
            if (e.Count >= PerName) { e.LockedUntil = now + Lock; e.Count = 0; e.First = now; }
            names[key] = e;
        }
    }

    public void Succeeded(string? name) { lock (gate) names.Remove(Key(name)); }
}

/// <summary>
/// Acceso por cuentas locales: la sesión es una cookie cifrada (con las claves de <c>keys/</c>, así que sobrevive a los
/// reinicios) que lleva el identificador de la cuenta y la marca de su contraseña. Cada petición mira que la cuenta siga
/// existiendo y que su contraseña no haya cambiado.
/// </summary>
public sealed class LocalAccess(LocalAccounts accounts) : IAccess
{
    public const string Scheme = "chibicast-local";

    public string Mode => "local";
    public bool Required => true;

    private Account? Current(HttpRequest request)
    {
        var user = request.HttpContext.User;
        if (user.Identity is not { IsAuthenticated: true, AuthenticationType: Scheme }) return null;
        return user.FindFirstValue(ClaimTypes.NameIdentifier) is { } id ? accounts.Find(id) : null;
    }

    public bool IsAuthorized(HttpRequest request) => Current(request) is not null;
    public bool IsAdmin(HttpRequest request) => Current(request)?.Admin == true;
    public string? UserName(HttpRequest request) => Current(request)?.Name;
    public string? UserId(HttpRequest request) => Current(request) is { } a ? "local:" + a.Id : null;

    public static ClaimsPrincipal Principal(Account a) => new(new ClaimsIdentity(
        [new Claim(ClaimTypes.NameIdentifier, a.Id), new Claim(ClaimTypes.Name, a.Name), new Claim("stamp", LocalAccounts.Stamp(a))], Scheme));

    public static Task SignInAsync(HttpContext ctx, Account a) => ctx.SignInAsync(Scheme, Principal(a),
        new AuthenticationProperties { IsPersistent = true, ExpiresUtc = DateTimeOffset.UtcNow.AddDays(30) });

    public static void Configure(CookieAuthenticationOptions o)
    {
        o.Cookie.Name = "chibicast.session";
        o.Cookie.HttpOnly = true;
        o.Cookie.SameSite = SameSiteMode.Strict;
        o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        o.ExpireTimeSpan = TimeSpan.FromDays(30);
        o.SlidingExpiration = true;
        o.Events.OnRedirectToLogin = c => { c.Response.StatusCode = StatusCodes.Status401Unauthorized; return Task.CompletedTask; };
        o.Events.OnRedirectToAccessDenied = c => { c.Response.StatusCode = StatusCodes.Status403Forbidden; return Task.CompletedTask; };
        o.Events.OnValidatePrincipal = async c =>
        {
            var accounts = c.HttpContext.RequestServices.GetRequiredService<LocalAccounts>();
            var account = c.Principal?.FindFirstValue(ClaimTypes.NameIdentifier) is { } id ? accounts.Find(id) : null;
            if (account is null || LocalAccounts.Stamp(account) != c.Principal?.FindFirstValue("stamp"))
            {
                c.RejectPrincipal();
                await c.HttpContext.SignOutAsync(Scheme);
            }
        };
    }
}

/// <summary>Cuentas locales: inicio y cierre de sesión, gestión (administradores) y cambio de la propia contraseña.</summary>
public static class AccountApi
{
    private static IResult Error(string code) => code switch
    {
        "exists" or "lastAdmin" => Results.Conflict(new { error = code }),
        "notFound" => Results.NotFound(new { error = code }),
        _ => Results.BadRequest(new { error = code }),
    };

    /// <summary>Solo un administrador real de la cuenta local (no la cuenta técnica).</summary>
    private static bool LocalAdmin(AccessGate access, HttpContext ctx) => access.Inner is LocalAccess la && la.IsAdmin(ctx.Request);

    public static void MapAccounts(this RouteGroupBuilder api)
    {
        api.MapPost("/logout", async (AccessGate access, HttpContext ctx) =>
        {
            if (access.Inner is not LocalAccess) return Results.NotFound();
            await ctx.SignOutAsync(LocalAccess.Scheme);
            return Results.NoContent();
        });

        api.MapGet("/accounts", (AccessGate access, LocalAccounts accounts, HttpContext ctx) =>
        {
            if (access.Inner is not LocalAccess) return Results.NotFound();
            if (!LocalAdmin(access, ctx)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            return Results.Ok(accounts.All().Select(a => new AccountDto(a.Id, a.Name, a.Admin, a.CreatedUtc)));
        });

        api.MapPost("/accounts", (NewAccountBody body, AccessGate access, LocalAccounts accounts, HttpContext ctx) =>
        {
            if (access.Inner is not LocalAccess) return Results.NotFound();
            if (!LocalAdmin(access, ctx)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            var (account, error) = accounts.Create(body.Name, body.Password, body.Admin);
            return account is null ? Error(error!) : Results.Created($"/api/accounts/{account.Id}", new AccountDto(account.Id, account.Name, account.Admin, account.CreatedUtc));
        });

        api.MapPut("/accounts/{id}", (string id, EditAccountBody body, AccessGate access, LocalAccounts accounts, HttpContext ctx) =>
        {
            if (access.Inner is not LocalAccess) return Results.NotFound();
            if (!LocalAdmin(access, ctx)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            if (body.Password is not null && accounts.SetPassword(id, body.Password) is { } e1) return Error(e1);
            if (body.Admin is { } admin && accounts.SetAdmin(id, admin) is { } e2) return Error(e2);
            return Results.NoContent();
        });

        api.MapDelete("/accounts/{id}", (string id, AccessGate access, LocalAccounts accounts, HttpContext ctx) =>
        {
            if (access.Inner is not LocalAccess la) return Results.NotFound();
            if (!LocalAdmin(access, ctx)) return Results.StatusCode(StatusCodes.Status403Forbidden);
            if (la.UserId(ctx.Request) == "local:" + id) return Error("self");        // no se borra la cuenta con la que se está dentro
            return accounts.Remove(id) is { } e ? Error(e) : Results.NoContent();
        });

        // Cada usuario cambia la suya, con la contraseña actual; sigue dentro (las demás sesiones de esa cuenta se cierran).
        api.MapPost("/account/password", async (PasswordBody body, AccessGate access, LocalAccounts accounts, LoginThrottle throttle, HttpContext ctx) =>
        {
            if (access.Inner is not LocalAccess la) return Results.NotFound();
            if (la.UserId(ctx.Request) is not { } uid) return Results.Unauthorized();
            var account = accounts.Find(uid["local:".Length..]);
            if (account is null) return Results.Unauthorized();
            if (throttle.Blocked(account.Name, out var wait)) return Results.StatusCode(StatusCodes.Status429TooManyRequests);
            if (accounts.Verify(account.Name, body.Current) is null) { throttle.Failed(account.Name); return Error("current"); }
            if (accounts.SetPassword(account.Id, body.Password) is { } e) return Error(e);
            await LocalAccess.SignInAsync(ctx, accounts.Find(account.Id)!);
            return Results.NoContent();
        });
    }

    /// <summary>
    /// Instrucciones de línea de comandos (<c>user list|add|passwd|remove</c>): sirven para crear la primera cuenta, antes de poder
    /// entrar. Devuelve el código de salida, o <c>null</c> si los argumentos no son una instrucción y hay que arrancar el servidor.
    /// </summary>
    public static int? RunCommand(string[] args, string dataDir, TextWriter? output = null, Func<string, string?>? readPassword = null)
    {
        if (args.Length == 0 || args[0] != "user") return null;
        var o = output ?? Console.Out;
        var accounts = new LocalAccounts(Path.Combine(dataDir, "cuentas.json"));
        accounts.Load();
        var sub = args.Length > 1 ? args[1] : "";
        var name = args.Length > 2 && !args[2].StartsWith("--", StringComparison.Ordinal) ? args[2] : null;
        string? Ask(string prompt) => (readPassword ?? ReadPassword)(prompt);

        switch (sub)
        {
            case "list":
                foreach (var a in accounts.All()) o.WriteLine($"{a.Name}{(a.Admin ? "  (administrador)" : "")}");
                return 0;
            case "add" when name is not null:
            {
                var (account, error) = accounts.Create(name, Ask("Contraseña: "), args.Contains("--admin"));
                o.WriteLine(account is null ? $"No se pudo crear la cuenta ({error}). El nombre admite letras, números y . _ @ - (hasta 32); la contraseña, de {LocalAccounts.MinPassword} a {LocalAccounts.MaxPassword} caracteres."
                    : $"Cuenta «{account.Name}» creada{(account.Admin ? " (administrador)" : "")}.");
                return account is null ? 1 : 0;
            }
            case "passwd" when name is not null:
            {
                var account = accounts.FindByName(name);
                var error = account is null ? "notFound" : accounts.SetPassword(account.Id, Ask("Nueva contraseña: "));
                o.WriteLine(error is null ? "Contraseña cambiada." : $"No se pudo cambiar ({error}).");
                return error is null ? 0 : 1;
            }
            case "remove" when name is not null:
            {
                var account = accounts.FindByName(name);
                var error = account is null ? "notFound" : accounts.Remove(account.Id);
                o.WriteLine(error is null ? "Cuenta eliminada." : error == "lastAdmin" ? "No se puede eliminar al último administrador." : $"No se pudo eliminar ({error}).");
                return error is null ? 0 : 1;
            }
            default:
                o.WriteLine("Uso: user list | user add <nombre> [--admin] | user passwd <nombre> | user remove <nombre>");
                return 2;
        }
    }

    /// <summary>La contraseña se lee de la entrada si viene redirigida (scripts); en una terminal se pide dos veces y sin mostrarla.</summary>
    private static string? ReadPassword(string prompt)
    {
        if (Console.IsInputRedirected) return Console.In.ReadLine();
        string? Once(string text)
        {
            Console.Error.Write(text);
            var sb = new StringBuilder();
            while (Console.ReadKey(true) is var k && k.Key != ConsoleKey.Enter)
            {
                if (k.Key == ConsoleKey.Backspace) { if (sb.Length > 0) sb.Length--; }
                else if (!char.IsControl(k.KeyChar)) sb.Append(k.KeyChar);
            }
            Console.Error.WriteLine();
            return sb.ToString();
        }
        var first = Once(prompt);
        return first == Once("Repítela: ") ? first : null;
    }
}
