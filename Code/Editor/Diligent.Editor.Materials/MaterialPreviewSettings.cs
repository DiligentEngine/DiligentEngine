using System;
using System.Collections.Generic;
using Diligent.Core.Serialization;

namespace Diligent.Editor.Materials;

/// One material's stored preview choice, keyed by the material asset's guid: a primitive shape
/// index, or a mesh asset that overrides it.
[Serialized(1)]
public sealed partial class MaterialPreviewPref
{
    public Guid Asset = Guid.Empty;
    public uint Shape;
    public Guid Mesh = Guid.Empty;
}

/// The settings section holding every material's preview choice.
[Serialized(1)]
public sealed partial class MaterialPreviewSettings
{
    public List<MaterialPreviewPref> Prefs = [];
}

/// Registers the material page's serializable types (its preview preferences), so a settings store
/// can rebuild them from a file.
[SerializableRegistry]
public static partial class MaterialsEditorSerializables
{
    /// The generated registration. THE BEEF ALSO REGISTERED TWO RENAMES here, for the types that
    /// moved from Editor.Scene with the page; decision 5's clean break means no payload of the
    /// Beef's reads here at all, so there is nothing for a rename to rescue.
    public static void Register() => RegisterAll();
}
