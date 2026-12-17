using System.Security.Cryptography;
using LuckyDraw.Api;
using Microsoft.EntityFrameworkCore;
using StackExchange.Redis;
using Microsoft.AspNetCore.Server.Kestrel.Core;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton<INumberGenerator, NumberGenerator>();
builder.Services.AddSingleton<GameEngine>();
builder.WebHost.ConfigureKestrel(options =>
{
    options.ListenAnyIP(8080, port => port.Protocols = HttpProtocols.Http1);
    options.ListenAnyIP(8081, port => port.Protocols = HttpProtocols.Http2);
});
builder.Services.AddGrpc();
builder.Services.AddDbContext<GameDb>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("Game")));
builder.Services.AddSingleton<IConnectionMultiplexer>(_ =>
    ConnectionMultiplexer.Connect(builder.Configuration["Redis"] ??
        "localhost:6379,abortConnect=false,connectRetry=0,connectTimeout=700,asyncTimeout=700"));
builder.Services.AddScoped<GameRepository>();

var app = builder.Build();

app.Use(async (context, next) =>
{
    context.Response.Headers["Cache-Control"] = "no-store";
    await next();
});

await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<GameDb>();
    await db.Database.EnsureCreatedAsync();
}
app.MapGrpcService<RulesService>();
app.MapGet("/api/ready", async (GameDb db) =>
    Results.StatusCode(await db.Database.CanConnectAsync() ? 200 : 503));
app.UseDefaultFiles();
app.UseStaticFiles();

app.MapGet("/api/health", () => Results.Ok(
    new { message = "Lucky Draw API is running!" }
));

// Only the hash is stored in PostgreSQL. Never accept a player ID from the JSON body.
const string cookie = "LuckyDraw.Cloud.v1";
static string KeyFor(string token) =>
    Convert.ToHexString(SHA256.HashData(Convert.FromHexString(token)));

static string? ReadToken(HttpContext context)
{
    var value = context.Request.Cookies["LuckyDraw.Cloud.v1"];
    return value is { Length: 64 } && value.All(Uri.IsHexDigit) ? value : null;
}

app.MapPost("/api/game/profile", (HttpContext context) =>
{
    var token = ReadToken(context) ?? Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    context.Response.Cookies.Append(cookie, token, new CookieOptions
    {
        HttpOnly = true, SameSite = SameSiteMode.Strict, Path = "/api/game",
        Secure = context.Request.IsHttps, MaxAge = TimeSpan.FromDays(90)
    });
    return Results.Ok(new { profile = KeyFor(token)[..12] });
});

var games = app.MapGroup("/api/game");
games.AddEndpointFilter(async (invocation, next) =>
{
    var ctx = invocation.HttpContext;
    var token = ReadToken(ctx);
    if (token is null) return Results.Unauthorized();
    var key = KeyFor(token);
    if (ctx.Request.Headers.TryGetValue("X-Profile", out var expected)
        && expected.ToString() != key[..12]) return Results.Unauthorized();
    ctx.Items["player"] = key;
    return await next(invocation);
});

static string Player(HttpContext ctx) => (string)ctx.Items["player"]!;

games.MapPost("/play",
    async (HttpContext ctx, PlayRequest request, GameEngine engine,
     GameRepository repository) =>
{
    if (request.Number < GameEngine.Min || request.Number > GameEngine.Max ||
        request.RoundId == Guid.Empty)
    {
        return Results.BadRequest(
            "Choose a number from 1 to 10 and a valid round ID.");
    }

    var (saved, cache) = await repository.SaveOrGet(Player(ctx), request, engine, ctx.RequestAborted);
    ctx.Response.Headers["X-Round-Cache"] = cache;

    if (saved.SelectedNumber != request.Number)
    {
        return Results.Conflict(
            "Round ID already used with a different number.");
    }

    return Results.Ok(saved);
});

games.MapGet("/history", async (HttpContext ctx, GameRepository repository) =>
    Results.Ok(await repository.History(Player(ctx), ctx.RequestAborted)));
games.MapGet("/stats", async (HttpContext ctx, GameRepository repository) =>
    Results.Ok(await repository.Stats(Player(ctx), ctx.RequestAborted)));

app.Run();
