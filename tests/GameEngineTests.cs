using LuckyDraw.Api;
using Xunit;

public class GameEngineTests
{
    private class FakeGenerator : INumberGenerator
    {
        public int Generate() => 7;
    }

    private readonly GameEngine _engine =
        new GameEngine(new FakeGenerator());

    [Fact]
    public void CorrectNumber_Returns100Points()
    {
        var result = _engine.Play(
            new PlayRequest(Guid.NewGuid(), 7));

        Assert.True(result.IsWinner);
        Assert.Equal(100, result.Points);
    }

    [Fact]
    public void WrongNumber_ReturnsZeroPoints()
    {
        var result = _engine.Play(
            new PlayRequest(Guid.NewGuid(), 3));

        Assert.False(result.IsWinner);
        Assert.Equal(0, result.Points);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(11)]
    [InlineData(-1)]
    public void InvalidNumber_ThrowsException(int number)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => _engine.Play(
                new PlayRequest(Guid.NewGuid(), number)));
    }
}

public class BoundaryTests
{
    private class Fixed(int value) : INumberGenerator
    {
        public int Generate() => value;
    }

    [Theory]
    [InlineData(1)]
    [InlineData(10)]
    public void BoundariesArePlayable(int pick)
    {
        var engine = new GameEngine(new Fixed(pick));
        var id = Guid.NewGuid();
        Assert.Equal(new GameResult(id, pick, pick, true, 100),
            engine.Play(new PlayRequest(id, pick)));
    }

    [Fact]
    public void RejectsEmptyId() =>
        Assert.Throws<ArgumentException>(() =>
            new GameEngine(new Fixed(2)).Play(new PlayRequest(Guid.Empty, 2)));
}
