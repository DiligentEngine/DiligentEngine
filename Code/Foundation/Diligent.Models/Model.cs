using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using static Diligent.Core.Math;

namespace Diligent.Models;

/// A whole imported model: meshes, materials, bones, skins, animations and textures.
///
/// This is the IMPORTER's representation of a file, not the engine's runtime form. A converter
/// turns it into runtime meshes; keeping the two apart is what lets the importer carry things the
/// runtime has no use for, such as the file's original up axis.
///
/// The model OWNS everything in it. Bones reference each other as a tree, but that tree is shape
/// rather than ownership.
public sealed class Model
{
    private readonly List<ModelMesh> m_meshes = [];
    private readonly List<ModelMaterial> m_materials = [];
    private readonly List<ModelBone> m_bones = [];
    private readonly List<ModelSkin> m_skins = [];
    private readonly List<ModelAnimation> m_animations = [];
    private readonly List<ModelTexture> m_textures = [];
    private readonly List<TextureSampler> m_samplers = [];

    public string Name = string.Empty;

    /// The root of the bone hierarchy, or -1 when there is none.
    public int RootBoneIndex = -1;

    /// The up axis the SOURCE file used. Kept so a later stage can stand a Z up model up without
    /// guessing which way it was meant to face.
    public CoordinateAxis OriginalUpAxis = CoordinateAxis.PositiveY;

    public AABB Bounds;

    public ReadOnlySpan<ModelMesh> Meshes => CollectionsMarshal.AsSpan(m_meshes);

    public ReadOnlySpan<ModelMaterial> Materials => CollectionsMarshal.AsSpan(m_materials);

    public ReadOnlySpan<ModelBone> Bones => CollectionsMarshal.AsSpan(m_bones);

    public ReadOnlySpan<ModelSkin> Skins => CollectionsMarshal.AsSpan(m_skins);

    public ReadOnlySpan<ModelAnimation> Animations => CollectionsMarshal.AsSpan(m_animations);

    public ReadOnlySpan<ModelTexture> Textures => CollectionsMarshal.AsSpan(m_textures);

    public ReadOnlySpan<TextureSampler> Samplers => CollectionsMarshal.AsSpan(m_samplers);

    // Adding TAKES OWNERSHIP in every case, and every one returns the INDEX the thing landed at. A
    // model refers to its own parts by index throughout (a mesh part names a material, a texture
    // names a sampler, a bone names its parent), so a loader that adds something and then has to
    // point at it needs the index back rather than counting.
    public int AddMesh(ModelMesh mesh)
    {
        int index = m_meshes.Count;
        m_meshes.Add(mesh);
        return index;
    }

    public int AddMaterial(ModelMaterial material)
    {
        int index = m_materials.Count;
        m_materials.Add(material);
        return index;
    }

    /// Also STAMPS the bone with its index, which is what everything downstream reads:
    /// BuildBoneHierarchy takes the root from it, a skin's joints are bone indices, and an
    /// animation channel names the bone it drives by index.
    public int AddBone(ModelBone bone)
    {
        ArgumentNullException.ThrowIfNull(bone);

        int index = m_bones.Count;
        bone.Index = index;
        m_bones.Add(bone);
        return index;
    }

    public int AddSkin(ModelSkin skin)
    {
        int index = m_skins.Count;
        m_skins.Add(skin);
        return index;
    }

    public int AddAnimation(ModelAnimation animation)
    {
        int index = m_animations.Count;
        m_animations.Add(animation);
        return index;
    }

    public int AddTexture(ModelTexture texture)
    {
        int index = m_textures.Count;
        m_textures.Add(texture);
        return index;
    }

    public int AddSampler(TextureSampler sampler)
    {
        int index = m_samplers.Count;
        m_samplers.Add(sampler);
        return index;
    }

    /// The bounds of every mesh together. Each mesh's own bounds have to be current first.
    public void CalculateBounds()
    {
        if (m_meshes.Count == 0)
        {
            Bounds = new AABB(Float3.Zero, Float3.Zero);
            return;
        }

        Float3 min = new Float3(FloatMax, FloatMax, FloatMax);
        Float3 max = new Float3(-FloatMax, -FloatMax, -FloatMax);

        foreach (ModelMesh mesh in m_meshes)
        {
            min = Min(min, mesh.Bounds.Min);
            max = Max(max, mesh.Bounds.Max);
        }

        Bounds = new AABB(min, max);
    }

    /// Rebuilds the child links from the parent indices, and finds the root.
    ///
    /// Rebuilt rather than maintained, because an importer sets parent indices as it reads nodes
    /// and cannot link a child to a parent it has not seen yet.
    public void BuildBoneHierarchy()
    {
        foreach (ModelBone bone in m_bones)
        {
            bone.ClearChildren();
        }

        foreach (ModelBone bone in m_bones)
        {
            // A parent index outside the list is bad data. Treated as a root rather than followed,
            // so a malformed file gives a flat skeleton instead of an out of range read.
            if ((bone.ParentIndex >= 0) && (bone.ParentIndex < m_bones.Count))
            {
                m_bones[bone.ParentIndex].AddChild(bone);
            }
            else if (bone.ParentIndex < 0)
            {
                RootBoneIndex = bone.Index;
            }
        }
    }

    public ModelMesh? GetMesh(string name)
    {
        foreach (ModelMesh mesh in m_meshes)
        {
            if (string.Equals(mesh.Name, name, StringComparison.Ordinal))
            {
                return mesh;
            }
        }

        return null;
    }

    public ModelMaterial? GetMaterial(string name)
    {
        foreach (ModelMaterial material in m_materials)
        {
            if (string.Equals(material.Name, name, StringComparison.Ordinal))
            {
                return material;
            }
        }

        return null;
    }

    public ModelBone? GetBone(string name)
    {
        foreach (ModelBone bone in m_bones)
        {
            if (string.Equals(bone.Name, name, StringComparison.Ordinal))
            {
                return bone;
            }
        }

        return null;
    }

    public ModelAnimation? GetAnimation(string name)
    {
        foreach (ModelAnimation animation in m_animations)
        {
            if (string.Equals(animation.Name, name, StringComparison.Ordinal))
            {
                return animation;
            }
        }

        return null;
    }
}
