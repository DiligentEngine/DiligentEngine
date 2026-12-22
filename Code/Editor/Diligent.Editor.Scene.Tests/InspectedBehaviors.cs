using System;
using Diligent.Behavior;
using Diligent.Behavior.Resource;
using Diligent.Core;

namespace Diligent.Editor.Scene.Tests;

/// Behaviour classes the inspector tests show, registered in a registry of the test's own.
public static class InspectedBehaviors
{
    /// A catalog over a fresh registry holding both classes.
    public static BehaviorClassCatalog Catalog()
    {
        BehaviorRegistry registry = new BehaviorRegistry();
        registry.Register<InspectedLevel>("Tests.InspectedLevel");
        registry.Register<InspectedGuard>("Tests.InspectedGuard");
        registry.Register<McpGuard>("Tests.McpGuard");
        return new BehaviorClassCatalog(registry);
    }
}

/// A Level with a number and a vector.
public sealed class InspectedLevel : SceneBehavior
{
    [BehaviorProperty]
    private float m_speed = 2.0f;

    [BehaviorProperty]
    private Float3 m_spawn;

    public float Speed => m_speed;

    public Float3 Spawn => m_spawn;
}

public enum GuardMode
{
    Idle = 0,
    HuntsPlayer = 5,
}

/// A behaviour whose properties say how each shows.
public sealed class InspectedGuard : EntityBehavior
{
    [BehaviorProperty, Description("The topSpeed"), Range(1.0f, 9.0f, 0.5f)]
    private float m_topSpeed = 2.0f;

    [BehaviorProperty, Description("The mode")]
    private GuardMode m_mode = GuardMode.Idle;

    [BehaviorProperty, Description("The reach"), DisplayName("Arm Length"), VisibleWhen("mode=5")]
    private float m_reach = 1.0f;

    [BehaviorProperty, ReadOnly]
    private int m_kills;

    [BehaviorProperty, Hidden]
    private bool m_secret;

    [BehaviorProperty]
    private Float4 m_plane = new Float4(1.0f, 2.0f, 3.0f, 4.0f);

    [BehaviorProperty, References("Diligent.Scenes.Resource.PrefabResource")]
    private Guid m_next;

    public override string ToString() =>
        $"{m_topSpeed} {m_mode} {m_reach} {m_kills} {m_secret} {m_plane} {m_next}";
}

public enum GuardMood
{
    Idle = 0,
    Hunting = 5,
}

/// A behaviour the MCP tools write: an enum by its enumerator, and a property its code keeps.
public sealed class McpGuard : EntityBehavior
{
    [BehaviorProperty]
    private GuardMood m_mode = GuardMood.Idle;

    [BehaviorProperty, ReadOnly]
    private int m_kills;

    public override string ToString() => $"{m_mode} {m_kills}";
}
