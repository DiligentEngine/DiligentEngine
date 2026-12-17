using System;
using System.Collections.Generic;
using Diligent.Behavior;
using Diligent.Behavior.Resource;
using Diligent.Core.Logging;
using Diligent.Resource;
using Diligent.Scenes;

namespace Diligent.Engine.Behavior;

/// Putting the author's values into a fresh object: the class's defaults first, then the overrides
/// the author set, each by the name hash the two agree on; then binding the assets they name.
///
/// The Beef wrote these through the script runtime's property path, and its native path wrote a
/// field it had matched by reflection. Here the OBJECT ITSELF says what it exposes
/// (BehaviorProperties), so applying a value is a call to the setter the class handed over, and a
/// name nothing exposes is a warning rather than a silent miss.
internal static class BehaviorApply
{
    /// Applies `behaviorClass`'s defaults and then `overrides` to `instance`. `where` names the
    /// entity or the scene in a warning, as the Beef's did. The assets its references name are
    /// bound through `resources` (null: left unbound), so its start finds them.
    public static void All(Diligent.Behavior.Behavior instance, BehaviorClass behaviorClass,
        List<BehaviorPropertyOverride> overrides, Scene? scene, ResourceManager? resources,
        string where)
    {
        ArgumentNullException.ThrowIfNull(instance);
        ArgumentNullException.ThrowIfNull(behaviorClass);
        ArgumentNullException.ThrowIfNull(overrides);

        // The defaults the asset recorded. A class whose code already holds the same value is
        // written the same value, which costs a call and keeps the asset authoritative.
        foreach (BehaviorPropertyDescriptor property in behaviorClass.Properties)
        {
            if (property.Default.IsNone)
            {
                continue;
            }

            Write(instance, behaviorClass, property.Hash, property.Default, scene, where);
        }

        foreach (BehaviorPropertyOverride entry in overrides)
        {
            Write(instance, behaviorClass, entry.Hash, entry.Value, scene, where);
        }

        instance.Properties.BindAssets(resources);
    }

    /// One value into the property `hash` names. An entity reference is authored as a guid and
    /// resolved in the scene here, which is the one place that knows both.
    private static void Write(Diligent.Behavior.Behavior instance, BehaviorClass behaviorClass,
        ulong hash, BehaviorValue value, Scene? scene, string where)
    {
        BehaviorPropertyBinding? binding = instance.Properties.FindByHash(hash);
        if (binding == null)
        {
            // Named by the asset and not exposed by the class: the author's value has nowhere to
            // go, which is worth saying once rather than losing quietly.
            BehaviorPropertyDescriptor? described = behaviorClass.FindProperty(hash);
            string name = described?.Name ?? hash.ToString(
                System.Globalization.CultureInfo.InvariantCulture);
            GlobalLogger.Log(LogLevel.Warning,
                $"Behavior: '{where}': '{behaviorClass.ClassName}' exposes no property '{name}': the authored value is ignored");
            return;
        }

        // An authored entity reference is a guid, and a live property wants a handle: this is the
        // one place that knows both the scene and the property's declared kind. An Entity value
        // that already carries a handle (a message's, or one just read back) passes through.
        BehaviorValue applied = value;
        if ((binding.Kind == BehaviorValueKind.Entity)
            && ((value.Kind == BehaviorValueKind.Asset)
                || ((value.Kind == BehaviorValueKind.Entity) && !value.AsEntity().IsAssigned)))
        {
            applied = BehaviorValue.FromEntity((scene != null)
                ? scene.FindEntity(value.AsAsset())
                : EntityHandle.Invalid);
        }

        binding.Write(applied);
    }
}
