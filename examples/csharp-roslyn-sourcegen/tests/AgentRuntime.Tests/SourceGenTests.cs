using Xunit;

namespace Everapp.Generated.Tests;

/// <summary>
/// Verifies the `Agent` and `AgentState` types generated in-process by `KernelDslIncrementalGenerator`
/// during `dotnet build` from `model/domain.dsl`.
/// </summary>
public sealed class SourceGenTests
{
    [Fact]
    public void CompilerGeneratedAgentFollowsDeclaredTransitionsAndPartialHook()
    {
        var agent = new Agent();
        Assert.Equal(AgentState.OFF, agent.State);

        agent.Activate();
        Assert.Equal(AgentState.IDLE, agent.State);

        agent.AssignTask();
        Assert.Equal(AgentState.WORKING, agent.State);

        agent.CompleteTask();
        Assert.Equal(AgentState.IDLE, agent.State);

        Assert.Equal(
            ["activate:OFF->IDLE", "assignTask:IDLE->WORKING", "completeTask:WORKING->IDLE"],
            agent.AuditTrail);
    }

    [Fact]
    public void IllegalTransitionThrowsInvalidOperationException()
    {
        var agent = new Agent();
        var ex = Assert.Throws<InvalidOperationException>(() => agent.CompleteTask());
        Assert.Equal("Cannot completeTask from state OFF", ex.Message);
    }

    [Fact]
    public void WindowsGuardedHostDescriptionRunsCleanlyAcrossWindowsLinuxAndMac()
    {
        var agent = new Agent();
        agent.Activate();
        string summary = agent.DescribeHostLane();
        Assert.Contains("State=IDLE", summary);
    }
}
