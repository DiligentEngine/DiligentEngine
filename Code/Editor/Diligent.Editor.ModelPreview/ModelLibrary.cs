using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Models;

using static Diligent.Core.Hashing;
using static Diligent.Core.Math;

namespace Diligent.Editor.ModelPreview;

// A model file opened for viewing without a project (the import window's model preview). The file
// loads through the model loaders (glTF and GLB; ufbx for FBX and OBJ) into the in-memory model,
// whose stats are shown. The model cooks into its own content database in a cache folder, and the
// cooked model binds through a resource manager with the engine's factories. The cache folder is
// named by the file's path, size and modification time, so reopening a model binds what was cooked
// before while a changed file cooks again. A record beside the cooked files keeps the model's guid
// and its stats.

/// A material as the file defines it: its name, how it shades, and the textures in its slots.
public sealed class ModelMaterialInfo
{
    public string Name = string.Empty;

    /// "PBR", "Phong", "Lambert", "Unlit".
    public string Shading = string.Empty;

    public List<Slot> Slots { get; } = [];

    public sealed class Slot
    {
        /// "base color", "normal", ...
        public string SlotName = string.Empty;

        /// An index into ModelStats.TextureList.
        public uint Texture;
    }
}

/// A texture as the file defines it: its name, its size in pixels, and where its image is.
public sealed class ModelTextureInfo
{
    public string Name = string.Empty;

    public uint Width;

    public uint Height;

    /// The image's file name; empty when the image is inside the model file.
    public string File = string.Empty;
}

/// What a preview says of a model, counted from the file as it loaded.
public sealed class ModelStats
{
    public uint Meshes;

    public uint Vertices;

    public uint Triangles;

    public uint Materials;

    public uint Textures;

    public uint Bones;

    public uint Skins;

    /// The extent of the bounds, in the file's units.
    public Float3 Size = Float3.Zero;

    /// The animations' names, in the file's order, and their lengths.
    public List<string> Clips { get; } = [];

    public List<float> ClipSeconds { get; } = [];

    /// Each material and its textures (after the loose texture rule).
    public List<ModelMaterialInfo> MaterialList { get; } = [];

    public List<ModelTextureInfo> TextureList { get; } = [];
}

public static class ModelLibrary
{
    /// The file types the loaders read, for a dialog's filter and a folder scan.
    public const string ModelExtensions = "gltf;glb;fbx;obj";

    /// The version of the cache's cooked files. Raise it when the import changes what it makes, so a
    /// model opened again cooks afresh.
    ///
    /// 7: the loose texture rule takes only an image named like the material or the model.
    public const uint CacheVersion = 7;

    /// Whether `path` names a model file (by its extension, any case).
    public static bool IsModelFile(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        int dot = path.Length;
        while ((dot > 0) && (path[dot - 1] != '.') && (path[dot - 1] != '/'))
        {
            --dot;
        }

        if ((dot == 0) || (path[dot - 1] != '.'))
        {
            return false;
        }

        string suffix = path[dot..];
        foreach (string known in new[] { "gltf", "glb", "fbx", "obj" })
        {
            if (string.Equals(suffix, known, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// A name for what is made from the file at `path`: 16 hex digits hashed from its path, size,
    /// modification time and `version`, so a changed file or a raised version gets a new name. Empty
    /// when the file does not exist.
    public static string FileKey(string path, uint version)
    {
        if (!FileSystem.TryStat(path, out long size, out long modified))
        {
            return string.Empty;
        }

        ulong hash = HashBytes(Encoding.UTF8.GetBytes(path));
        hash = HashBytes(BitConverter.GetBytes(size), hash);
        hash = HashBytes(BitConverter.GetBytes(modified), hash);
        hash = HashBytes(BitConverter.GetBytes(version), hash);
        StringBuilder key = new StringBuilder(16);
        for (int i = 0; i < 16; i++)
        {
            _ = key.Append("0123456789abcdef"[(int)((hash >> (60 - (4 * i))) & 0xF)]);
        }

        return key.ToString();
    }

    /// The folder under `cacheRoot` that holds the cooked files for `path`: named by FileKey with the
    /// cache version and by whether loose textures were applied, since they change what cooks. Empty
    /// when the file does not exist.
    public static string CacheFolderFor(string cacheRoot, string path, bool looseTextures = true)
    {
        string key = FileKey(path, (CacheVersion * 2) + (looseTextures ? 1u : 0u));
        return (key.Length > 0) ? Path.Join(cacheRoot, key) : string.Empty;
    }

    /// The loose texture rule: a material that names no colour texture (the link is often lost on
    /// export, common with FBX files from packs and extractions) takes an image beside the model file
    /// named like the material, else one named like the model. Any other image there is left alone,
    /// and so is a material neither names: a model of plain colours in a folder of other images (a
    /// game's sources) keeps its colours. Returns how many materials took an image.
    public static uint ApplyLooseTextures(Models.Model model, string modelPath)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(modelPath);
        int slash = modelPath.Length;
        while ((slash > 0) && (modelPath[slash - 1] != '/') && (modelPath[slash - 1] != '\\'))
        {
            --slash;
        }

        string folder = (slash > 0) ? modelPath[..(slash - 1)] : ".";
        string modelStem = Stem(modelPath[slash..]);
        List<string> images = [];
        _ = FileSystem.ListDirectory(folder, (name, isDirectory) =>
        {
            string entry = new string(name);
            if (!isDirectory && IsImageFile(entry))
            {
                images.Add(entry);
            }
        });
        if (images.Count == 0)
        {
            return 0;
        }

        // "The first" is the same each time.
        images.Sort(StringComparer.Ordinal);

        string? Find(string stem)
        {
            foreach (string image in images)
            {
                if (string.Equals(Stem(image), stem, StringComparison.OrdinalIgnoreCase))
                {
                    return image;
                }
            }

            return null;
        }

        // The image file each added texture was made for, and that texture's index in the model.
        Dictionary<string, int> added = new Dictionary<string, int>(StringComparer.Ordinal);
        uint applied = 0;
        foreach (ModelMaterial material in model.Materials)
        {
            if ((material == null) || (material.BaseColorTextureIndex >= 0))
            {
                continue;
            }

            string? chosen = Find(material.Name) ?? Find(modelStem);
            if (chosen == null)
            {
                // No image of its name or the model's: its own colour stays.
                continue;
            }

            if (!added.TryGetValue(chosen, out int index))
            {
                ModelTexture texture = new ModelTexture();
                texture.Name = Stem(chosen);
                texture.Uri = chosen;
                texture.SourceFile = Path.Join(folder, chosen);
                index = model.AddTexture(texture);
                added[chosen] = index;
            }

            material.BaseColorTextureIndex = index;
            material.BaseColorFactor = new Float4(1.0f, 1.0f, 1.0f, 1.0f);
            applied++;
        }

        return applied;
    }

    /// A file's name: what follows its last slash or backslash.
    public static string FileTitle(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        int start = path.Length;
        while ((start > 0) && (path[start - 1] != '/') && (path[start - 1] != '\\'))
        {
            --start;
        }

        return path[start..];
    }

    /// Counts the stats of a loaded model into `outStats`.
    public static void CountModel(Models.Model model, ModelStats outStats)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(outStats);
        foreach (ModelMesh mesh in model.Meshes)
        {
            outStats.Meshes++;
            outStats.Vertices += (uint)Max(mesh.VertexCount, 0);

            // A mesh with no index buffer draws its vertices three at a time (glTF allows it).
            int corners = (mesh.IndexCount > 0) ? mesh.IndexCount : mesh.VertexCount;
            outStats.Triangles += (uint)Max(corners, 0) / 3;
        }

        outStats.Materials = (uint)model.Materials.Length;
        outStats.Textures = (uint)model.Textures.Length;
        foreach (ModelTexture texture in model.Textures)
        {
            ModelTextureInfo info = new ModelTextureInfo();
            if (texture != null)
            {
                info.Name = texture.Name;
                info.Width = (uint)Max(texture.Width, 0);
                info.Height = (uint)Max(texture.Height, 0);

                // The texture's own file (FBX, a DDS, the loose texture rule), else a glTF uri beside
                // the model; none when the image is inside the model file.
                if (texture.SourceFile.Length > 0)
                {
                    info.File = FileTitle(texture.SourceFile);
                }
                else if ((texture.Uri.Length > 0)
                    && !texture.Uri.StartsWith("data:", StringComparison.Ordinal))
                {
                    info.File = FileTitle(texture.Uri);
                }
            }

            outStats.TextureList.Add(info);
        }

        foreach (ModelMaterial material in model.Materials)
        {
            ModelMaterialInfo info = new ModelMaterialInfo();
            if (material != null)
            {
                info.Name = material.Name;
                info.Shading = material.Shading switch
                {
                    ShadingModel.Phong => "Phong",
                    ShadingModel.Lambert => "Lambert",
                    ShadingModel.Unlit => "Unlit",
                    _ => "PBR",
                };
                AddSlot(info, "base color", material.BaseColorTextureIndex, outStats);
                AddSlot(info, "normal", material.NormalTextureIndex, outStats);
                AddSlot(info, "metal rough", material.MetallicRoughnessTextureIndex, outStats);
                AddSlot(info, "roughness", material.SeparateRoughnessTextureIndex, outStats);
                AddSlot(info, "metalness", material.SeparateMetalnessTextureIndex, outStats);
                AddSlot(info, "occlusion", material.OcclusionTextureIndex, outStats);
                AddSlot(info, "emissive", material.EmissiveTextureIndex, outStats);
                AddSlot(info, "specular", material.SpecularTextureIndex, outStats);
            }

            outStats.MaterialList.Add(info);
        }

        // The joints of the skin the preview animates (the cook takes the first skin), not the
        // model's nodes, which include meshes and groups.
        outStats.Bones = (model.Skins.Length > 0) ? (uint)model.Skins[0].JointCount : 0;
        outStats.Skins = (uint)model.Skins.Length;
        foreach (ModelAnimation clip in model.Animations)
        {
            outStats.Clips.Add(clip.Name);
            outStats.ClipSeconds.Add(clip.Duration);
        }

        model.CalculateBounds();
        outStats.Size = model.Bounds.Max - model.Bounds.Min;
    }

    /// The record kept beside a model's cooked files: its guid, then its stats, one per line. A
    /// texture line holds its size, then its name and file separated by a tab (a name may hold
    /// spaces); a material line holds its shading and name, followed by a line per slot.
    public static string WriteRecord(Guid model, ModelStats stats)
    {
        ArgumentNullException.ThrowIfNull(stats);
        StringBuilder text = new StringBuilder();
        _ = text.Append(CultureInfo.InvariantCulture,
            $"model {model}\nmeshes {stats.Meshes}\nvertices {stats.Vertices}\ntriangles {stats.Triangles}\nmaterials {stats.Materials}\ntextures {stats.Textures}\nbones {stats.Bones}\nskins {stats.Skins}\nsize {stats.Size.X} {stats.Size.Y} {stats.Size.Z}\n");
        for (int i = 0; i < stats.Clips.Count; i++)
        {
            _ = text.Append(CultureInfo.InvariantCulture,
                $"clip {stats.ClipSeconds[i]} {stats.Clips[i]}\n");
        }

        foreach (ModelTextureInfo texture in stats.TextureList)
        {
            _ = text.Append(CultureInfo.InvariantCulture,
                $"texture {texture.Width} {texture.Height} {texture.Name}\t{texture.File}\n");
        }

        foreach (ModelMaterialInfo material in stats.MaterialList)
        {
            _ = text.Append(CultureInfo.InvariantCulture,
                $"material {material.Shading} {material.Name}\n");
            foreach (ModelMaterialInfo.Slot slot in material.Slots)
            {
                _ = text.Append(CultureInfo.InvariantCulture,
                    $"slot {slot.Texture} {slot.SlotName}\n");
            }
        }

        return text.ToString();
    }

    /// Parses a record into `outModel` and `outStats`; false when the text is not a valid record (no
    /// model guid), in which case the model cooks again.
    public static bool ReadRecord(string text, out Guid outModel, ModelStats outStats)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(outStats);
        outModel = Guid.Empty;
        bool haveModel = false;
        foreach (string line in text.Split('\n'))
        {
            int space = line.IndexOf(' ', StringComparison.Ordinal);
            if (space < 0)
            {
                continue;
            }

            string key = line[..space];
            string value = line[(space + 1)..];
            switch (key)
            {
                case "model":
                    if (Guid.TryParse(value, out Guid parsed))
                    {
                        outModel = parsed;
                        haveModel = true;
                    }

                    break;
                case "meshes":
                    outStats.Meshes = Number(value);
                    break;
                case "vertices":
                    outStats.Vertices = Number(value);
                    break;
                case "triangles":
                    outStats.Triangles = Number(value);
                    break;
                case "materials":
                    outStats.Materials = Number(value);
                    break;
                case "textures":
                    outStats.Textures = Number(value);
                    break;
                case "bones":
                    outStats.Bones = Number(value);
                    break;
                case "skins":
                    outStats.Skins = Number(value);
                    break;
                case "size":
                {
                    float[] parts = new float[3];
                    int at = 0;
                    foreach (string part in value.Split(' '))
                    {
                        if (at < 3)
                        {
                            parts[at++] = Decimal(part);
                        }
                    }

                    outStats.Size = new Float3(parts[0], parts[1], parts[2]);
                    break;
                }

                case "texture":
                {
                    ModelTextureInfo texture = new ModelTextureInfo();
                    string rest = value;
                    int first = rest.IndexOf(' ', StringComparison.Ordinal);
                    texture.Width = Number((first >= 0) ? rest[..first] : rest);
                    rest = (first >= 0) ? rest[(first + 1)..] : string.Empty;
                    int second = rest.IndexOf(' ', StringComparison.Ordinal);
                    texture.Height = Number((second >= 0) ? rest[..second] : rest);
                    rest = (second >= 0) ? rest[(second + 1)..] : string.Empty;
                    int tab = rest.IndexOf('\t', StringComparison.Ordinal);
                    texture.Name = (tab >= 0) ? rest[..tab] : rest;
                    if (tab >= 0)
                    {
                        texture.File = rest[(tab + 1)..];
                    }

                    outStats.TextureList.Add(texture);
                    break;
                }

                case "material":
                {
                    ModelMaterialInfo material = new ModelMaterialInfo();
                    int gap = value.IndexOf(' ', StringComparison.Ordinal);
                    material.Shading = (gap >= 0) ? value[..gap] : value;
                    if (gap >= 0)
                    {
                        material.Name = value[(gap + 1)..];
                    }

                    outStats.MaterialList.Add(material);
                    break;
                }

                case "slot":
                    if (outStats.MaterialList.Count > 0)
                    {
                        ModelMaterialInfo.Slot slot = new ModelMaterialInfo.Slot();
                        int gap = value.IndexOf(' ', StringComparison.Ordinal);
                        slot.Texture = Number((gap >= 0) ? value[..gap] : value);
                        if (gap >= 0)
                        {
                            slot.SlotName = value[(gap + 1)..];
                        }

                        outStats.MaterialList[^1].Slots.Add(slot);
                    }

                    break;
                case "clip":
                {
                    int gap = value.IndexOf(' ', StringComparison.Ordinal);
                    outStats.ClipSeconds.Add(Decimal((gap >= 0) ? value[..gap] : value));
                    outStats.Clips.Add((gap >= 0) ? value[(gap + 1)..] : string.Empty);
                    break;
                }

                default:
                    break;
            }
        }

        return haveModel;
    }

    private static void AddSlot(ModelMaterialInfo info, string name, int index, ModelStats stats)
    {
        if ((index < 0) || (index >= stats.TextureList.Count))
        {
            return;
        }

        info.Slots.Add(new ModelMaterialInfo.Slot { SlotName = name, Texture = (uint)index });
    }

    private static uint Number(string text) =>
        uint.TryParse(text, CultureInfo.InvariantCulture, out uint value) ? value : 0;

    private static float Decimal(string text) =>
        float.TryParse(text, CultureInfo.InvariantCulture, out float value) ? value : 0.0f;

    /// A name without what follows its last dot.
    private static string Stem(string name)
    {
        int dot = name.LastIndexOf('.');
        return (dot > 0) ? name[..dot] : name;
    }

    private static bool IsImageFile(string name)
    {
        int dot = name.LastIndexOf('.');
        if (dot < 0)
        {
            return false;
        }

        string suffix = name[(dot + 1)..];
        return string.Equals(suffix, "png", StringComparison.OrdinalIgnoreCase)
            || string.Equals(suffix, "jpg", StringComparison.OrdinalIgnoreCase)
            || string.Equals(suffix, "jpeg", StringComparison.OrdinalIgnoreCase);
    }
}
