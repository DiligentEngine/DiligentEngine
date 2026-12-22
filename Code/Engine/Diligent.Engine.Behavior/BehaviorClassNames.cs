using System;
using Diligent.Core.Serialization;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Engine.Behavior;

/// How a scene, a prefab or a project names a behaviour class: by its registered full type name.
public static class BehaviorClassNames
{
    /// The data version of a behaviour component and of a scene's behaviour settings that names a
    /// class by its type. Version 1 named a class asset by its id.
    public const uint NamedVersion = 2;

    /// What a behaviour component's payload is stored as.
    public const string ComponentTypeId = "behavior";

    /// What a scene's behaviour settings are stored as.
    public const string SettingsTypeId = "sceneBehavior";

    /// Whether `name` is the id of a class asset, as a reference of version 1 was stored. The
    /// editor's migration rewrites such a reference to the class's name; a host meets one only in
    /// data the migration has not reached, and treats it as naming no class.
    public static bool IsFormerAssetId(string name) => Guid.TryParse(name, out _);

    /// The class reference under "class": its name, or from data of version 1 the class asset's id
    /// as text (empty for none), which the migration finds by.
    public static void Serialize(ISerializer ar, ref string name)
    {
        ArgumentNullException.ThrowIfNull(ar);

        // Nought is a payload with no version recorded (a bare copy), never an old one.
        if ((ar.Mode == SerializeMode.Read) && (ar.Version != 0) && (ar.Version < NamedVersion))
        {
            Guid id = Guid.Empty;
            SerializeValue(ar, "class", ref id);
            name = (id != Guid.Empty) ? id.ToString("D") : string.Empty;
            return;
        }

        Serializing.Serialize(ar, "class", ref name);
    }
}
