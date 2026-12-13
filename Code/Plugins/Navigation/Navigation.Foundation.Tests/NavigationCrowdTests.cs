using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Xunit;
using static Navigation.Tests.NavigationFixture;

namespace Navigation.Tests;

/// The crowd: agents that steer to their targets and avoid one another.
public class NavigationCrowdTests
{
    /// Two agents crossing HEAD ON both arrive, and neither passes through the other. That is
    /// the whole point of a crowd rather than two independent path followers.
    [Fact]
    public void TwoAgentsCrossHeadOnAndBothArrive()
    {
        List<byte> blob = [];
        Assert.True(BakeGround(blob, 10.0f).IsOk, "an open field, nothing in the way");

        using NavigationMesh mesh = new NavigationMesh();
        Assert.True(mesh.Load(CollectionsMarshal.AsSpan(blob)).IsOk);

        using NavigationCrowd crowd = new NavigationCrowd(mesh, 4, 0.6f);
        Assert.True(crowd.IsValid);

        NavigationAgentParams parameters = new NavigationAgentParams();
        NavigationAgentId a = crowd.AddAgent(new Float3(-5, 0, 0), parameters);
        NavigationAgentId b = crowd.AddAgent(new Float3(5, 0, 0), parameters);
        Assert.True(a.IsValid);
        Assert.True(b.IsValid);
        Assert.True(crowd.IsAgentValid(a));
        Assert.True(crowd.IsAgentValid(b));

        Float3 targetA = new Float3(5, 0, 0);
        Float3 targetB = new Float3(-5, 0, 0);
        Assert.True(crowd.SetTarget(a, targetA));
        Assert.True(crowd.SetTarget(b, targetB));

        // Twelve seconds at thirty hertz, tracking how close they ever came.
        float minSeparation = float.MaxValue;
        for (int step = 0; step < 360; step++)
        {
            crowd.Update(1.0f / 30.0f);
            Float3 pa = crowd.AgentPosition(a);
            Float3 pb = crowd.AgentPosition(b);
            Assert.True(Finite(pa));
            Assert.True(Finite(pb));
            minSeparation = MathF.Min(minSeparation, DistXZ(pa, pb));
        }

        Assert.True(DistXZ(crowd.AgentPosition(a), targetA) < 1.5f);
        Assert.True(DistXZ(crowd.AgentPosition(b), targetB) < 1.5f);

        // Their radii sum to a little over one; this allows for steering slack.
        Assert.True(minSeparation > 0.5f, "they went round each other, not through");
    }

    /// The agent's own state is the debugging window into why it is or is not moving.
    [Fact]
    public void AnAgentReportsItsState()
    {
        List<byte> blob = [];
        Assert.True(BakeGround(blob, 10.0f).IsOk);

        using NavigationMesh mesh = new NavigationMesh();
        Assert.True(mesh.Load(CollectionsMarshal.AsSpan(blob)).IsOk);
        using NavigationCrowd crowd = new NavigationCrowd(mesh, 4, 0.6f);

        NavigationAgentId agent = crowd.AddAgent(new Float3(-5, 0, 0),
            new NavigationAgentParams());
        Assert.True(agent.IsValid);

        NavigationAgentState idle = crowd.AgentState(agent);
        Assert.True(idle.Valid);
        Assert.Equal(NavAgentCrowdState.Walking, idle.State);
        Assert.Equal(NavAgentTargetState.None, idle.TargetState);

        Assert.True(crowd.SetTarget(agent, new Float3(5, 0, 0)));
        for (int step = 0; step < 30; step++)
        {
            crowd.Update(1.0f / 30.0f);
        }

        NavigationAgentState moving = crowd.AgentState(agent);
        Assert.True(moving.Valid);
        Assert.Equal(NavAgentTargetState.Valid, moving.TargetState);
        Assert.True(moving.DesiredSpeed > 0.0f, "it intends to move");
        Assert.True(moving.CornerCount > 0, "there is path left ahead of it");

        // Cleared, it stops wanting to be anywhere.
        crowd.ClearTarget(agent);
        crowd.Update(1.0f / 30.0f);
        Assert.Equal(NavAgentTargetState.None, crowd.AgentState(agent).TargetState);

        // Removed, it reports nothing rather than stale values.
        crowd.RemoveAgent(agent);
        Assert.False(crowd.IsAgentValid(agent));
        NavigationAgentState gone = crowd.AgentState(agent);
        Assert.False(gone.Valid);
        Assert.Equal(NavAgentCrowdState.Invalid, gone.State);
        Assert.Equal(new Float3(0, 0, 0), crowd.AgentPosition(agent));
    }

    /// A live agent's profile changes WITHOUT removing and re-adding it, which is how a speed
    /// changes mid stride.
    [Fact]
    public void ALiveAgentsProfileChangesInPlace()
    {
        List<byte> blob = [];
        Assert.True(BakeGround(blob, 10.0f).IsOk);

        using NavigationMesh mesh = new NavigationMesh();
        Assert.True(mesh.Load(CollectionsMarshal.AsSpan(blob)).IsOk);
        using NavigationCrowd crowd = new NavigationCrowd(mesh, 4, 0.6f);

        NavigationAgentParams parameters = new NavigationAgentParams();
        NavigationAgentId agent = crowd.AddAgent(new Float3(-8, 0, 0), parameters);
        Assert.True(agent.IsValid);
        Assert.True(crowd.SetTarget(agent, new Float3(8, 0, 0)));

        for (int step = 0; step < 60; step++)
        {
            crowd.Update(1.0f / 30.0f);
        }

        float fastPosition = crowd.AgentPosition(agent).X;

        // A tenth of the speed: the next two seconds cover far less ground than the last.
        parameters.MaxSpeed = 0.35f;
        crowd.SetAgentParams(agent, parameters);
        for (int step = 0; step < 60; step++)
        {
            crowd.Update(1.0f / 30.0f);
        }

        float slowAdvance = crowd.AgentPosition(agent).X - fastPosition;
        Assert.True(slowAdvance < (fastPosition - -8.0f) * 0.5f, "it slowed down");

        // An id of this crowd's for a slot it never used is a no-op rather than a crash.
        NavigationAgentId never = new NavigationAgentId(999, agent.Generation);
        crowd.SetAgentParams(never, parameters);
        crowd.ClearTarget(never);
        crowd.RemoveAgent(never);
        Assert.True(crowd.IsAgentValid(agent));
    }

    /// The backend gives a removed agent's slot to the next one added: an id kept past the
    /// remove steers, reads and removes nothing, and the agent in the slot now is left alone.
    [Fact]
    public void ARemovedAgentsIdStaysStaleWhenTheCrowdReusesItsSlot()
    {
        List<byte> blob = [];
        Assert.True(BakeGround(blob, 10.0f).IsOk);
        using NavigationMesh mesh = new NavigationMesh();
        Assert.True(mesh.Load(CollectionsMarshal.AsSpan(blob)).IsOk);
        using NavigationCrowd crowd = new NavigationCrowd(mesh, 4, 0.6f);
        Assert.True(crowd.IsValid);

        NavigationAgentParams parameters = new NavigationAgentParams();
        NavigationAgentId first = crowd.AddAgent(new Float3(-5, 0, 0), parameters);
        Assert.True(first.IsValid);
        crowd.RemoveAgent(first);
        Assert.False(crowd.IsAgentValid(first));

        NavigationAgentId second = crowd.AddAgent(new Float3(5, 0, 0), parameters);
        Assert.True(second.IsValid);
        Assert.NotEqual(first, second);
        Assert.False(crowd.IsAgentValid(first));
        Assert.False(crowd.SetTarget(first, new Float3(0, 0, 5)), "stale: refused");
        Assert.False(crowd.SetVelocity(first, new Float3(1, 0, 0)));
        Assert.Equal(new Float3(0, 0, 0), crowd.AgentPosition(first));
        Assert.False(crowd.AgentState(first).Valid);

        // Stale: leaves the new agent in the crowd.
        crowd.RemoveAgent(first);
        Assert.True(crowd.IsAgentValid(second));
        Assert.True(MathF.Abs(crowd.AgentPosition(second).X - 5.0f) < 0.25f);
    }
}
