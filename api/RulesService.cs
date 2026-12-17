using Grpc.Core;
namespace LuckyDraw.Api;

public class RulesService : Rules.RulesBase
{
    public override Task<RulesReply> GetRules(RulesRequest request, ServerCallContext context) =>
        Task.FromResult(new RulesReply {
            Minimum = GameEngine.Min, Maximum = GameEngine.Max, WinPoints = GameEngine.Prize
        });
}
