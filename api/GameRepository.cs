using Microsoft.EntityFrameworkCore;
using StackExchange.Redis;
using System.Text.Json;

namespace LuckyDraw.Api;

public class Round
{
    public long Id { get; set; }
    public required string Player { get; set; }
    public Guid RoundId { get; set; }
    public int Pick { get; set; }
    public int Draw { get; set; }
    public int Points { get; set; }
    public GameResult AsResult() => new(RoundId, Pick, Draw, Pick == Draw, Points);
}

public class GameDb(DbContextOptions<GameDb> options) : DbContext(options)
{
    public DbSet<Round> Rounds => Set<Round>();
    protected override void OnModelCreating(ModelBuilder model)
    {
        var row = model.Entity<Round>();
        row.ToTable("Rounds");
        row.HasIndex(r => new { r.Player, r.RoundId }).IsUnique();
        row.HasIndex(r => new { r.Player, r.Id });
    }
}

public record GameStats(long Rounds, long Wins, long Points);

public class GameRepository(GameDb db, IConnectionMultiplexer redis,
    ILogger<GameRepository> log)
{
    private IQueryable<Round> For(string player) =>
        db.Rounds.AsNoTracking().Where(r => r.Player == player);

    public async Task<(GameResult Result, string Cache)> SaveOrGet(
        string player, PlayRequest request, GameEngine engine, CancellationToken ct)
    {
        // Cache immutable outcomes only. Scores and history always come from Postgres.
        var key = $"lucky:v1:{player}:{request.RoundId:N}";
        var status = "MISS";
        try
        {
            var hit = await redis.GetDatabase().StringGetAsync(key);
            if (hit.HasValue && JsonSerializer.Deserialize<GameResult>(hit.ToString())
                is GameResult cached && cached.RoundId == request.RoundId)
                return (cached, "HIT");
        }
        catch (Exception e) when (e is RedisException or TimeoutException or JsonException)
        {
            status = "BYPASS";
            log.LogWarning("Round cache unavailable, reading Postgres");
        }

        var candidate = engine.Play(request);
        // The unique constraint arbitrates competing requests across API replicas.
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "Rounds" ("Player", "RoundId", "Pick", "Draw", "Points")
            VALUES ({player}, {request.RoundId}, {request.Number}, {candidate.WinningNumber}, {candidate.Points})
            ON CONFLICT ("Player", "RoundId") DO NOTHING
            """, ct);
        var saved = (await For(player).SingleAsync(r => r.RoundId == request.RoundId, ct)).AsResult();
        if (status != "BYPASS")
        {
            try
            {
                await redis.GetDatabase().StringSetAsync(key, JsonSerializer.Serialize(saved),
                    expiry: TimeSpan.FromMinutes(10));
            }
            catch (Exception e) when (e is RedisException or TimeoutException)
            {
                status = "BYPASS";
                log.LogWarning("Skipping cache write");
            }
        }
        return (saved, status);
    }

    public async Task<IEnumerable<GameResult>> History(string player, CancellationToken ct)
    {
        var rows = await For(player).OrderByDescending(r => r.Id).Take(50).ToListAsync(ct);
        return rows.Select(r => r.AsResult());
    }

    public async Task<GameStats> Stats(string player, CancellationToken ct) =>
        await For(player).GroupBy(r => r.Player)
            .Select(g => new GameStats(g.LongCount(), g.LongCount(r => r.Points > 0),
                g.Sum(r => (long)r.Points))).SingleOrDefaultAsync(ct) ?? new GameStats(0,0,0);
}
