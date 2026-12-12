using System;
using System.Collections.Generic;
using Diligent.Core.Serialization;

namespace Diligent.Editor.Animation;

/// One clip's stored preview rig, keyed by the clip asset's guid: the skeleton it samples on and
/// the skinned mesh drawn over the wireframe, either nil for none.
[Serialized(1)]
public sealed partial class ClipPreviewPref
{
    public Guid Asset = Guid.Empty;
    public Guid Skeleton = Guid.Empty;
    public Guid Mesh = Guid.Empty;
}

/// The settings section holding every clip's preview rig.
[Serialized(1)]
public sealed partial class ClipPreviewSettings
{
    public List<ClipPreviewPref> Prefs = [];
}

/// One graph's stored preview rig, keyed by the graph asset's guid.
[Serialized(1)]
public sealed partial class GraphPreviewPref
{
    public Guid Asset = Guid.Empty;
    public Guid Skeleton = Guid.Empty;
    public Guid Mesh = Guid.Empty;
}

/// The settings section holding every graph's preview rig.
[Serialized(1)]
public sealed partial class GraphPreviewSettings
{
    public List<GraphPreviewPref> Prefs = [];
}

/// Registers the animation pages' serializable types (their preview preferences), so a settings
/// store can rebuild them from a file.
[SerializableRegistry]
public static partial class AnimationEditorSerializables
{
    /// The generated registration. THE BEEF ALSO REGISTERED FOUR RENAMES here, for the types that
    /// moved from Editor.Scene with their pages; decision 5's clean break means no payload of the
    /// Beef's reads here at all, so there is nothing for a rename to rescue.
    public static void Register() => RegisterAll();
}
