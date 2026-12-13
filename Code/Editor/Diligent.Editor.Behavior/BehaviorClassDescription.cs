using System.Collections.Generic;
using Diligent.Behavior;

namespace Diligent.Editor.Behavior;

/// One tunable, as the describer found it on a constructed instance.
public sealed class BehaviorPropertyDescription
{
    public string Name { get; init; } = string.Empty;

    public BehaviorValueKind Kind { get; init; } = BehaviorValueKind.None;

    /// Travels with a networked entity.
    public bool Replicated { get; init; }

    /// THE LIVE VALUE OF A FRESH INSTANCE, which is what a default is: the author wrote
    /// `private float m_spin = 2.0f;` and bound a getter to it, so the only way to learn 2.0 is to
    /// make one and read it. There is nowhere else for it to be.
    public BehaviorValue Default { get; init; } = BehaviorValue.None;
}

/// One behaviour class in a game's assembly, described well enough to cook.
public sealed class BehaviorClassDescription
{
    /// The class, by the name the engine registers it under.
    public string ClassName { get; init; } = string.Empty;

    /// The full name including its namespace, which is what tells two classes of the same short
    /// name apart when a game has them.
    public string FullName { get; init; } = string.Empty;

    public BehaviorKind Kind { get; init; } = BehaviorKind.None;

    public IReadOnlyList<BehaviorPropertyDescription> Properties { get; init; } = [];

    /// The messages and bus events it subscribed to in its constructor, in order. The engine gates
    /// delivery on this set, so an author reads it in the editor to see what a class listens for.
    public IReadOnlyList<string> Messages { get; init; } = [];

    /// Why a class could not be described, empty when it was. A class that cannot be constructed
    /// is still REPORTED rather than dropped: a game whose behaviour throws in its constructor
    /// would otherwise simply not appear in the editor, with nothing said.
    public string Fault { get; init; } = string.Empty;

    public bool IsFaulted => Fault.Length != 0;
}

/// What an assembly answered.
public sealed class BehaviorAssemblyDescription
{
    public IReadOnlyList<BehaviorClassDescription> Classes { get; init; } = [];

    /// Set when the assembly itself could not be read: a file that is not an assembly, one built
    /// against a runtime this editor does not have, or one whose references cannot be resolved.
    public string Fault { get; init; } = string.Empty;

    public bool IsFaulted => Fault.Length != 0;
}
