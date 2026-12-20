using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Core;
using Diligent.Materials;
using Diligent.PropertyAnimation;
using Diligent.Resource;
using Diligent.Scenes;

namespace Diligent.Engine.Render;

/// The properties of an entity's mesh materials, for property tracks: a track's Target is the
/// material slot ("0"), its path the property's name as the material editor shows it
/// (`EmissiveColor`, `Roughness`, an effect's `Wind.Strength`), so a clip or a sequence animates
/// a mesh's material beside its transform, a custom shader's properties included.
///
/// The writes go through the mesh's own overrides (MeshComponentManager.SetMaterialProperty), so
/// the material, shared by every mesh that uses it, stays as authored; a value written back to
/// the material's own (a restoring finish puts back what it read) clears the override.
///
/// A property's kind comes from its declaration: a float animates as a float, a Float2 or a
/// Float3 as a Float3 (a Float2 in x and y), a Float4 or a colour as a colour, an HDR colour
/// with its intensity in alpha. Textures, samplers, integers and matrices are not offered.
public sealed class MaterialTargetSource : PropertyTargetSource
{
    /// The name a track saves as its Source.
    public const string SourceId = "material";

    public override string Id => SourceId;

    public override bool NeedsEntity => true;

    /// The kind a property of `type` animates as; null for one that does not.
    public static TrackValueKind? KindOf(MaterialPropertyType type) =>
        type switch
        {
            MaterialPropertyType.Float => TrackValueKind.Float,
            MaterialPropertyType.Float2 or MaterialPropertyType.Float3 => TrackValueKind.Float3,
            MaterialPropertyType.Float4 or MaterialPropertyType.Color
                or MaterialPropertyType.ColorHdr => TrackValueKind.Color,
            _ => null,
        };

    public override bool Resolve(Scene scene, string target, TrackTarget outTarget)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(outTarget);

        MeshComponentManager? meshes = scene.GetSystem<MeshComponentManager>();
        if ((meshes == null)
            || !int.TryParse(target, NumberStyles.None, CultureInfo.InvariantCulture, out int slot))
        {
            return false;
        }

        outTarget.Owner = new MaterialSlot(meshes, slot);
        outTarget.Type = null;
        return true;
    }

    /// By name: which properties there are depends on each entity's material, so the name is
    /// looked up on every read and write.
    public override void Bind(TrackTarget target, string propertyPath)
    {
        ArgumentNullException.ThrowIfNull(target);
        target.Binding.Clear();
        if (!string.IsNullOrEmpty(propertyPath))
        {
            target.Binding.BindKey(propertyPath, null);
        }
    }

    public override PropertyValue Read(Scene scene, TrackTarget target, EntityHandle entity)
    {
        ArgumentNullException.ThrowIfNull(target);

        if (!Find(target, entity, out MaterialSlot slot, out string name,
                out MaterialPropertyDef property, out TrackValueKind kind, out Float4 own))
        {
            return PropertyValue.Empty;
        }

        Float4 value = slot.Meshes.Get(entity).FindMaterialProperty((uint)slot.Slot, name,
            out Float4 set)
            ? set
            : own;
        return new PropertyValue { Kind = kind, Channels = value, HasValue = true };
    }

    public override bool Write(Scene scene, TrackTarget target, EntityHandle entity,
        PropertyValue value)
    {
        ArgumentNullException.ThrowIfNull(target);

        if (!value.HasValue
            || !Find(target, entity, out MaterialSlot slot, out string name,
                out MaterialPropertyDef property, out TrackValueKind kind, out Float4 own)
            || (value.Kind != kind))
        {
            return false;
        }

        // The material's own value is no override: clearing it leaves the mesh drawing with the
        // shared material again.
        if (SameChannels(value.Channels, own, ChannelCount(property.Type)))
        {
            _ = slot.Meshes.ClearMaterialProperty(entity, slot.Slot, name);
            return true;
        }

        return slot.Meshes.SetMaterialProperty(entity, slot.Slot, name, value.Channels,
            property.Size);
    }

    /// One target per material slot of the entity's mesh, each listing its material's properties
    /// a track can key.
    public override void Targets(Scene scene, EntityHandle entity,
        List<PropertyTargetInfo> outTargets)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(outTargets);

        MeshComponentManager? meshes = scene.GetSystem<MeshComponentManager>();
        if ((meshes == null) || !meshes.HasComponent(entity))
        {
            return;
        }

        List<Ref<Material>>? materials = meshes.Get(entity).Materials;
        if (materials == null)
        {
            return;
        }

        for (int i = 0; i < materials.Count; i++)
        {
            Material? material = materials[i].Get;
            if (material == null)
            {
                continue;
            }

            string name = i.ToString(CultureInfo.InvariantCulture);
            List<AnimatablePropertyInfo> properties = [];
            foreach (MaterialPropertyDef property in material.Properties)
            {
                Offer(name, property.Name, property, properties);
            }

            foreach (MaterialEffectGroup group in material.EffectGroups)
            {
                foreach (MaterialPropertyDef property in group.Properties)
                {
                    Offer(name, string.Create(CultureInfo.InvariantCulture,
                        $"{group.Name}.{property.Name}"), property, properties);
                }
            }

            outTargets.Add(new PropertyTargetInfo { Name = name, Properties = properties });
        }
    }

    private static void Offer(string target, string path, MaterialPropertyDef property,
        List<AnimatablePropertyInfo> outProperties)
    {
        TrackValueKind? kind = property.IsUniform ? KindOf(property.Type) : null;
        if (kind.HasValue)
        {
            outProperties.Add(new AnimatablePropertyInfo(SourceId, target, path, kind.Value));
        }
    }

    /// The property the track names, on the material the entity draws the target's slot with.
    private static bool Find(TrackTarget target, EntityHandle entity, out MaterialSlot slot,
        out string name, out MaterialPropertyDef property, out TrackValueKind kind,
        out Float4 own)
    {
        slot = (MaterialSlot)target.Owner!;
        name = target.Binding.Key ?? string.Empty;
        property = default;
        kind = default;
        own = default;

        Material? material = slot.Meshes.MaterialIn(entity, slot.Slot);
        if ((material == null) || !material.FindUniformDefault(name, out property, out own))
        {
            return false;
        }

        TrackValueKind? found = KindOf(property.Type);
        if (!found.HasValue)
        {
            return false;
        }

        kind = found.Value;
        return true;
    }

    private static int ChannelCount(MaterialPropertyType type) =>
        type switch
        {
            MaterialPropertyType.Float => 1,
            MaterialPropertyType.Float2 => 2,
            MaterialPropertyType.Float3 => 3,
            _ => 4,
        };

    private static bool SameChannels(Float4 a, Float4 b, int count) =>
        (a.X == b.X)
        && ((count < 2) || (a.Y == b.Y))
        && ((count < 3) || (a.Z == b.Z))
        && ((count < 4) || (a.W == b.W));

    /// What a resolved target keeps: the scene's mesh manager and the slot its name gave.
    private sealed record MaterialSlot(MeshComponentManager Meshes, int Slot);
}

/// Registers the render domain's property track sources (the material one) as the domain loads.
public static class RenderPropertyTargets
{
    private static ResourceModule? s_module;

    public static ResourceModule Module =>
        s_module ??= new ResourceModule("render.targets", Register, null);

    /// Idempotent: a second registration replaces the first.
    public static void Register() => PropertyTargetSources.Register(new MaterialTargetSource());
}
