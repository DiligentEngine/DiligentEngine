using System.Collections.Generic;

namespace Diligent.Scenes.Tests;

/// A plain value component, which is all a component is meant to be.
public struct Health
{
    public float Value;

    public Health() => Value = 100.0f;
}

/// A second component type, so "distinct per type" has something to be distinct from.
public struct Mana
{
    public float Value;

    public Mana() => Value = 0.0f;
}

/// A component that points at heap data its MANAGER owns, which is the only way a component can
/// have any: a component is a struct in a packed pool, and the pool copies it.
public struct Owning
{
    public List<int>? Payload;

    public Owning() => Payload = null;
}

/// A concrete manager that COUNTS its lifecycle hooks, which is how the deferred initialisation
/// and the destroy on remove are observed at all.
public class HealthManager : ComponentManager<Health>
{
    public int Created { get; private set; }

    public int Initialized { get; private set; }

    public int Destroyed { get; private set; }

    protected override void OnComponentCreated(ref Health component, EntityHandle entity) =>
        Created++;

    protected override void OnComponentInitialized(ref Health component, EntityHandle entity) =>
        Initialized++;

    protected override void OnComponentDestroyed(ref Health component, EntityHandle entity) =>
        Destroyed++;
}

/// Creates and clears each component's payload through the lifecycle hooks, and counts both so a
/// teardown that skips them is visible.
///
/// The Beef deleted the payload in the destroy hook, since nothing else would. A C# list is
/// collected once nothing names it, so the hook drops the reference instead and the counts, which
/// are what the tests read, say the same thing.
public class OwningManager : ComponentManager<Owning>
{
    public int Created { get; private set; }

    public int Destroyed { get; private set; }

    protected override void OnComponentCreated(ref Owning component, EntityHandle entity)
    {
        component.Payload = [];
        Created++;
    }

    protected override void OnComponentDestroyed(ref Owning component, EntityHandle entity)
    {
        component.Payload = null;
        Destroyed++;
    }
}
