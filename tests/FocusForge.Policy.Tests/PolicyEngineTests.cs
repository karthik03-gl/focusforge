using FocusForge.Contracts;
using FocusForge.Service.Policy;
using Xunit;

namespace FocusForge.Policy.Tests;

public sealed class PolicyEngineTests
{
    private readonly PolicyEngine _engine = new();
    private static readonly Guid BlockRuleId = Guid.Parse("513ad25d-c4d7-461a-a70e-dd6429f38287");

    [Fact]
    public void ExactPathMatch_IsBlockedDuringActiveSession()
    {
        var decision = _engine.DecideApplication(
            "c:/games/arcade/GAME.exe",
            ActivePolicy(),
            isSystemProtected: false);

        Assert.Equal(RuleAction.Block, decision.Action);
        Assert.Equal(BlockRuleId, decision.RuleId);
    }

    [Fact]
    public void SameFileNameAtDifferentPath_IsAllowed()
    {
        var decision = _engine.DecideApplication(
            "C:/work/game.exe",
            ActivePolicy(),
            isSystemProtected: false);

        Assert.Equal(RuleAction.Allow, decision.Action);
    }

    [Fact]
    public void SystemProtectedProcess_IsAlwaysAllowed()
    {
        var decision = _engine.DecideApplication(
            "C:/games/arcade/game.exe",
            ActivePolicy(),
            isSystemProtected: true);

        Assert.Equal(RuleAction.Allow, decision.Action);
    }

    [Fact]
    public void ExplicitException_HasPriorityOverBlock()
    {
        var policy = ActivePolicy() with
        {
            ApplicationRules =
            [
                .. ActivePolicy().ApplicationRules,
                new(Guid.NewGuid(), "C:/games/arcade/game.exe", RuleAction.Allow, true)
            ]
        };

        var decision = _engine.DecideApplication(
            "C:/games/arcade/game.exe",
            policy,
            isSystemProtected: false);

        Assert.Equal(RuleAction.Allow, decision.Action);
    }

    private static PolicySnapshot ActivePolicy() => new(
        1,
        true,
        [new(BlockRuleId, "C:/games/arcade/game.exe", RuleAction.Block, true)]);
}
