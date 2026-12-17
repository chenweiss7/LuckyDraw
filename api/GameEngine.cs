using System.Security.Cryptography;

namespace LuckyDraw.Api;

public record PlayRequest(Guid RoundId, int Number);

public record GameResult(
    Guid RoundId,
    int SelectedNumber,
    int WinningNumber,
    bool IsWinner,
    int Points
);

public interface INumberGenerator
{
    int Generate();
}

public class NumberGenerator : INumberGenerator
{
    public int Generate()
    {
        return RandomNumberGenerator.GetInt32(GameEngine.Min, GameEngine.Max + 1);
    }
}

public class GameEngine
{
    public const int Min = 1, Max = 10, Prize = 100;
    private readonly INumberGenerator _generator;

    public GameEngine(INumberGenerator generator)
    {
        _generator = generator;
    }

    public GameResult Play(PlayRequest request)
    {
        if (request.Number < Min || request.Number > Max)
            throw new ArgumentOutOfRangeException(
                nameof(request.Number));

        if (request.RoundId == Guid.Empty)
            throw new ArgumentException("Invalid round ID");

        int winningNumber = _generator.Generate();
        bool won = request.Number == winningNumber;

        return new GameResult(
            request.RoundId,
            request.Number,
            winningNumber,
            won,
            won ? Prize : 0
        );
    }
}
