using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Editor.Core;
using Diligent.Engine.Behavior;
using Diligent.Engine.Physics;
using Diligent.Engine.Sequencing;
using Diligent.GUI;
using Diligent.Scenes;

namespace Diligent.Editor.Scene;

// What a section in the inspector shows besides its reflected rows, a component's or, while the
// scene is selected, a settings block's: notices that hold while something is so (a rigid body with
// no collider), actions (a zone's Bake) and sections of their own (a behavior component's
// behaviours, the physics block's collision groups). The inspector asks the section's type for
// them, so it names no type: a domain registers its type's extras (SceneEditor.Register registers
// the built-in ones), and the inspector adds what a provider gives under the section's header, a
// notice shown only while its message is not empty.

/// What a provider fills, for the entities the inspector shows (each has the component; none for a
/// settings block's).
public abstract class InspectorExtras
{
    public abstract SceneEditContext Edit { get; }

    /// Null in a host with no editor context.
    public abstract EditorContext? Context { get; }

    public abstract ReadOnlySpan<Guid> Entities { get; }

    /// A notice under the header: `message` asked again as the inspector shows its values (a notice
    /// is current), shown while it says something.
    public abstract void AddNotice(string name, System.Action<StringBuilder> message);

    /// An action under the header: a button `label` that runs `run`.
    public abstract void AddAction(string name, string label, string description, System.Action run);

    /// Rows of a source of its own under the header (a behavior component's behaviours, which
    /// reflection does not show); `refresh` (may be null) runs as the inspector shows its values.
    public abstract void AddSection(IPropertySource source, System.Action? refresh);
}

/// Fills a component's extras.
public delegate void InspectorExtrasProvider(InspectorExtras extras);

/// The extras each component type has, by its type: the editor's one registry.
public static class InspectorExtrasRegistry
{
    private static readonly List<(Type Type, InspectorExtrasProvider Provider)> Entries = [];

    /// `type`'s extras are what `provider` adds.
    public static void Register(Type type, InspectorExtrasProvider provider) =>
        Entries.Add((type, provider));

    /// Removes every provider of `type`'s extras (the plugin that owns the type unloading).
    public static void Remove(Type type)
    {
        for (int i = Entries.Count - 1; i >= 0; i--)
        {
            if (Entries[i].Type == type)
            {
                Entries.RemoveAt(i);
            }
        }
    }

    /// Every provider of `type`'s extras, in their registration's order.
    public static void ForEach(Type type, System.Action<InspectorExtrasProvider> visit)
    {
        ArgumentNullException.ThrowIfNull(visit);

        foreach ((Type entryType, InspectorExtrasProvider provider) in Entries)
        {
            if (entryType == type)
            {
                visit(provider);
            }
        }
    }
}
