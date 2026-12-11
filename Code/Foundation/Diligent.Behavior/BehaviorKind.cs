namespace Diligent.Behavior;

/// What a behaviour class is attached to, and so what the engine may put it in.
///
/// A class declares this by the base it derives from, which is why a slot that takes one kind
/// refuses another: a scene's Level slot takes a SceneBehavior, an entity's takes an
/// EntityBehavior, and the run's takes a RunBehavior.
public enum BehaviorKind : byte
{
    /// Not a behaviour class: a helper type the game happens to register, or one whose base is
    /// not a behaviour at all.
    None = 0,

    /// Lives for the run, across scene loads: the game's own object.
    Run,

    /// One scene's, made when the scene starts.
    Scene,

    /// Attached to an entity, one per slot of its behaviour component.
    Entity,
}

public static class BehaviorKinds
{
    /// The base a class of this kind derives from, as a refusal names it.
    public static string TypeName(BehaviorKind kind) => kind switch
    {
        BehaviorKind.Run => nameof(RunBehavior),
        BehaviorKind.Scene => nameof(SceneBehavior),
        BehaviorKind.Entity => nameof(EntityBehavior),
        _ => "none",
    };

    /// The kind `behavior` is, from the base it actually derives from. The engine asks the OBJECT
    /// rather than trusting what an asset recorded, so a class whose base changed cannot be put
    /// somewhere it no longer belongs.
    public static BehaviorKind Of(Behavior? behavior) => behavior switch
    {
        RunBehavior => BehaviorKind.Run,
        SceneBehavior => BehaviorKind.Scene,
        EntityBehavior => BehaviorKind.Entity,
        _ => BehaviorKind.None,
    };
}
