using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;

namespace ChibiCast.Server;

public class LocalAccountsTests
{
    private sealed class ManualClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static string Temp() => Path.Combine(Path.GetTempPath(), "chibicast-acc-" + Guid.NewGuid().ToString("N"), "cuentas.json");

    [Fact]
    public void Passwords_AreStoredAsHashes_AndSurviveReloading()
    {
        var path = Temp();
        var a = new LocalAccounts(path, iterations: 1000);
        var (account, error) = a.Create("Ana", "una-clave-larga", admin: true);
        Assert.Null(error);

        var text = File.ReadAllText(path);
        Assert.DoesNotContain("una-clave-larga", text, StringComparison.Ordinal);
        Assert.Contains("pbkdf2-sha256$1000$", text, StringComparison.Ordinal);

        var again = new LocalAccounts(path, iterations: 1000);
        again.Load();
        Assert.Equal(account!.Id, again.Verify("ana", "una-clave-larga")?.Id);        // el nombre no distingue mayúsculas
        Assert.Null(again.Verify("Ana", "otra-clave-larga"));
        Assert.Null(again.Verify("Nadie", "una-clave-larga"));
    }

    [Theory]
    [InlineData("", "una-clave-larga", "name")]
    [InlineData("   ", "una-clave-larga", "name")]
    [InlineData("a/b", "una-clave-larga", "name")]
    [InlineData("Ana", "corta", "password")]
    [InlineData("Ana", null, "password")]
    public void Create_RejectsBadNamesAndShortPasswords(string name, string? password, string expected) =>
        Assert.Equal(expected, new LocalAccounts(null, 1000).Create(name, password, false).Error);

    [Fact]
    public void Names_AreUnique_IgnoringCase()
    {
        var a = new LocalAccounts(null, 1000);
        Assert.Null(a.Create("Ana", "una-clave-larga", false).Error);
        Assert.Equal("exists", a.Create("ANA", "otra-clave-larga", false).Error);
    }

    [Fact]
    public void TheLastAdministrator_CannotBeRemovedOrDemoted()
    {
        var a = new LocalAccounts(null, 1000);
        var admin = a.Create("Ana", "una-clave-larga", true).Account!;
        var user = a.Create("Beto", "una-clave-larga", false).Account!;

        Assert.Equal("lastAdmin", a.Remove(admin.Id));
        Assert.Equal("lastAdmin", a.SetAdmin(admin.Id, false));
        Assert.Null(a.SetAdmin(user.Id, true));                  // con otro administrador ya se puede
        Assert.Null(a.SetAdmin(admin.Id, false));
        Assert.Null(a.Remove(admin.Id));
    }

    [Fact]
    public void ChangingThePassword_ChangesTheStamp_SoOpenSessionsStopWorking()
    {
        var a = new LocalAccounts(null, 1000);
        var acc = a.Create("Ana", "una-clave-larga", true).Account!;
        var before = LocalAccounts.Stamp(acc);
        a.SetPassword(acc.Id, "clave-nueva-larga");
        Assert.NotEqual(before, LocalAccounts.Stamp(a.Find(acc.Id)!));
    }

    [Fact]
    public void Throttle_BlocksAName_AfterFiveFailures_ForFiveMinutes_AndForgetsOnSuccess()
    {
        var clock = new ManualClock();
        var t = new LoginThrottle(clock);
        for (var i = 0; i < 4; i++) t.Failed("Ana");
        Assert.False(t.Blocked("ana", out _));
        t.Failed("ANA");
        Assert.True(t.Blocked("ana", out var wait));
        Assert.InRange(wait.TotalSeconds, 290, 300);
        Assert.False(t.Blocked("beto", out _));              // solo ese nombre

        clock.Now += TimeSpan.FromMinutes(5.1);
        Assert.False(t.Blocked("ana", out _));

        for (var i = 0; i < 3; i++) t.Failed("beto");
        t.Succeeded("beto");
        for (var i = 0; i < 4; i++) t.Failed("beto");
        Assert.False(t.Blocked("beto", out _));              // el acierto reinició la cuenta
    }

    [Fact]
    public void CommandLine_CreatesListsChangesAndRemovesAccounts()
    {
        var dir = Path.GetDirectoryName(Temp())!;
        string Run(string[] args, string? password = null)
        {
            var o = new StringWriter();
            AccountApi.RunCommand(args, dir, o, _ => password);
            return o.ToString();
        }

        Assert.Null(AccountApi.RunCommand(["--urls", "x"], dir));                         // no es una instrucción: se arranca el servidor
        Assert.Contains("creada (administrador)", Run(["user", "add", "Ana", "--admin"], "una-clave-larga"));
        Assert.Contains("No se pudo crear", Run(["user", "add", "Beto"], "corta"));
        Assert.Contains("Ana  (administrador)", Run(["user", "list"]));
        Assert.Contains("cambiada", Run(["user", "passwd", "ana"], "clave-nueva-larga"));
        Assert.Contains("último administrador", Run(["user", "remove", "Ana"]));

        var a = new LocalAccounts(Path.Combine(dir, "cuentas.json"), 1000);
        a.Load();
        Assert.NotNull(a.Verify("Ana", "clave-nueva-larga"));
    }
}

public class LocalLoginApiTests
{
    private static LocalAccounts Accounts(ServerFixture s) => s.Services.GetRequiredService<LocalAccounts>();

    private static Task<HttpResponseMessage> Login(HttpClient c, string user, string password) =>
        c.PostAsJsonAsync("/api/login", new LoginRequest(null, user, password));

    private static ServerFixture Server(bool withAdmin = true)
    {
        var s = new ServerFixture(localLogin: true);
        if (withAdmin) Accounts(s).Create("Ana", "una-clave-larga", true);
        return s;
    }

    [Fact]
    public async Task WithoutLoggingIn_TheApiIsClosed_AndTheStatusSaysHowToEnter()
    {
        using var s = Server();
        Assert.Equal(HttpStatusCode.Unauthorized, (await s.Client.GetAsync("/api/movies")).StatusCode);
        var status = await s.GetAsync<StatusDto>("/api/status");
        Assert.Equal("local", status.AuthMode);
        Assert.False(status.Authorized);
    }

    [Fact]
    public async Task Login_WithRightCredentials_OpensASession_AndLogoutClosesIt()
    {
        using var s = Server();
        Assert.Equal(HttpStatusCode.Unauthorized, (await Login(s.Client, "Ana", "mala-clave-larga")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Login(s.Client, "Nadie", "una-clave-larga")).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await Login(s.Client, "ana", "una-clave-larga")).StatusCode);
        var me = await s.GetAsync<MeDto>("/api/me");
        Assert.Equal("Ana", me.Name);
        Assert.True(me.Admin);
        Assert.StartsWith("local:", me.Id, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, (await s.Client.GetAsync("/api/movies")).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await s.Client.PostAsync("/api/logout", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await s.Client.GetAsync("/api/movies")).StatusCode);
    }

    [Fact]
    public async Task AfterFiveFailures_TheNameIsLocked_EvenWithTheRightPassword()
    {
        using var s = Server();
        for (var i = 0; i < 5; i++) Assert.Equal(HttpStatusCode.Unauthorized, (await Login(s.Client, "Ana", "mala-clave-larga")).StatusCode);

        var locked = await Login(s.Client, "Ana", "una-clave-larga");
        Assert.Equal(HttpStatusCode.TooManyRequests, locked.StatusCode);
        Assert.True(locked.Headers.RetryAfter?.Delta?.TotalSeconds > 0);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Login(s.Client, "Otro", "una-clave-larga")).StatusCode);   // otros nombres no se ven afectados
    }

    [Fact]
    public async Task OnlyAdministrators_ManageAccounts_AndTheNewOnesCanEnter()
    {
        using var s = Server();
        await Login(s.Client, "Ana", "una-clave-larga");
        var created = await s.Client.PostAsJsonAsync("/api/accounts", new NewAccountBody("Beto", "clave-de-beto", false));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await s.Client.PostAsJsonAsync("/api/accounts", new NewAccountBody("beto", "clave-de-beto", false))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Client.PostAsJsonAsync("/api/accounts", new NewAccountBody("Cris", "corta", false))).StatusCode);
        var list = await s.GetAsync<List<AccountDto>>("/api/accounts");
        Assert.Equal(["Ana", "Beto"], list.Select(a => a.Name));
        Assert.DoesNotContain("pbkdf2", await s.Client.GetStringAsync("/api/accounts"), StringComparison.Ordinal);   // nunca sale el resumen

        using var beto = s.NewClient();
        Assert.Equal(HttpStatusCode.NoContent, (await Login(beto, "Beto", "clave-de-beto")).StatusCode);
        Assert.False((await beto.GetFromJsonAsync<MeDto>("/api/me"))!.Admin);
        Assert.Equal(HttpStatusCode.Forbidden, (await beto.GetAsync("/api/accounts")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await beto.PostAsJsonAsync("/api/accounts", new NewAccountBody("Eve", "clave-de-eve-1", true))).StatusCode);
    }

    [Fact]
    public async Task AnAdministrator_CannotDeleteTheirOwnAccount_NorTheLastAdmin()
    {
        using var s = Server();
        await Login(s.Client, "Ana", "una-clave-larga");
        var id = (await s.GetAsync<List<AccountDto>>("/api/accounts"))[0].Id;
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Client.DeleteAsync("/api/accounts/" + id)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await s.Client.PutAsJsonAsync("/api/accounts/" + id, new EditAccountBody(null, false))).StatusCode);
    }

    [Fact]
    public async Task ResettingAPassword_ClosesThatAccountsOpenSessions()
    {
        using var s = Server();
        var beto = Accounts(s).Create("Beto", "clave-de-beto", false).Account!;
        using var phone = s.NewClient();
        await Login(phone, "Beto", "clave-de-beto");
        Assert.Equal(HttpStatusCode.OK, (await phone.GetAsync("/api/movies")).StatusCode);

        await Login(s.Client, "Ana", "una-clave-larga");
        Assert.Equal(HttpStatusCode.NoContent, (await s.Client.PutAsJsonAsync("/api/accounts/" + beto.Id, new EditAccountBody("clave-nueva-beto", null))).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await phone.GetAsync("/api/movies")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Login(phone, "Beto", "clave-nueva-beto")).StatusCode);
    }

    [Fact]
    public async Task ChangingYourOwnPassword_NeedsTheCurrentOne_AndKeepsYouIn()
    {
        using var s = Server();
        await Login(s.Client, "Ana", "una-clave-larga");
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Client.PostAsJsonAsync("/api/account/password", new PasswordBody("no-es-esa", "clave-nueva-larga"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Client.PostAsJsonAsync("/api/account/password", new PasswordBody("una-clave-larga", "corta"))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await s.Client.PostAsJsonAsync("/api/account/password", new PasswordBody("una-clave-larga", "clave-nueva-larga"))).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await s.Client.GetAsync("/api/movies")).StatusCode);      // sigue dentro
        using var other = s.NewClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await Login(other, "Ana", "una-clave-larga")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Login(other, "Ana", "clave-nueva-larga")).StatusCode);
    }

    [Fact]
    public async Task EachAccount_HasItsOwnWatchedState()
    {
        using var s = Server();
        Accounts(s).Create("Beto", "clave-de-beto", false);
        await Login(s.Client, "Ana", "una-clave-larga");
        await s.ScanAsync();
        var movie = (await s.GetAsync<List<MovieDto>>("/api/movies"))[0];
        await s.Client.PutAsJsonAsync("/api/watched", new WatchedBody([movie.Id], true));

        using var beto = s.NewClient();
        await Login(beto, "Beto", "clave-de-beto");
        Assert.False((await beto.GetFromJsonAsync<List<MovieDto>>("/api/movies"))![0].Watched);
        Assert.True((await s.GetAsync<List<MovieDto>>("/api/movies"))[0].Watched);
    }

    [Fact]
    public async Task WithoutTheLocalSwitch_LoginKeepsUsingTheSingleKey()
    {
        using var s = new ServerFixture("clave-secreta");
        Assert.Equal("token", (await s.GetAsync<StatusDto>("/api/status")).AuthMode);
        Assert.Equal(HttpStatusCode.NoContent, (await s.Client.PostAsJsonAsync("/api/login", new LoginRequest("clave-secreta"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await s.Client.GetAsync("/api/accounts")).StatusCode);   // sin modo local no hay cuentas
    }
}
