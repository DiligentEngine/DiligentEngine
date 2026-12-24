using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Core.Reflection;
using Diligent.Models;
using Diligent.Models.Resource;
using Diligent.Pipeline.Core;
using Diligent.Pipeline.Importer;

namespace Diligent.ModelImporter;

/// Imports a model file: the source file lands in the sources tree and everything inside it fans
/// out as its own asset in a subgroup named after the file.
///
/// A subgroup rather than a flat drop, because one model can carry dozens of meshes, materials and
/// textures, and a browser that mixed them in with everything else would be unusable after two
/// imports.
public sealed class ModelFileImporter : IFileImporter
{
    private const string ManifestType = "Diligent.ModelImporter.ModelManifestAsset";

    public string Label => "Model";

    /// The import makes the model's folder group, named after the file.
    public bool ImportsIntoItsOwnGroup => true;

    /// Parsing the file and decoding its images is nearly all of a model import, and none of it
    /// touches the project, so it belongs off the interface thread.
    public bool WantsWorkerPrepare => true;

    /// `count` with its thousands grouped ("4,992").
    public static string Grouped(ulong count) =>
        count.ToString("N0", CultureInfo.InvariantCulture);

    /// Listed by its manifest, while it names no single asset type (AssetTypeName): it makes
    /// several.
    public string ListedTypeName(string sourcePath) => ManifestType;

    public bool Accepts(string extension) => extension switch
    {
        "glb" or "gltf" or "fbx" or "obj" => true,
        _ => false,
    };

    /// The model's own settings, and beside them each contributor's (physics' collision).
    public ImportOptions CreateOptions()
    {
        ModelImportOptions options = new ModelImportOptions();
        foreach (ModelImportContributor contributor in ModelImportContributors.All)
        {
            object? settings = contributor.CreateSettings();
            if (settings != null)
            {
                options.AddSettings(contributor.Id, settings);
            }
        }

        return options;
    }

    /// A clip's looping and root motion: as its asset has them from an earlier import into
    /// `group`, else not looping and the file's Root motion default (travel and turn).
    public object? PartSettings(string sourcePath, ImportOptions? options, ImportPlanEntry part,
        Group? group)
    {
        ArgumentNullException.ThrowIfNull(part);

        if (part.Kind != ImportResourceKind.AnimationClip)
        {
            return null;
        }

        ClipImportSettings settings = new ClipImportSettings();
        settings.Travel = settings.Turn =
            (options is ModelImportOptions opt) && opt.RootMotion;

        // The clip as an earlier import made it: its folder group, named after the file.
        string stem = ImportPaths.StemOf(ImportPaths.FileNameOf(sourcePath)).ToString();
        Group? folder = group?.GetGroup(stem);
        string name = (part.TargetName.Length == 0) ? part.SourceName : part.TargetName;
        Instance? clip = folder?.GetInstance(name);
        if ((clip != null)
            && (clip.ReadObject() is Animation.Pipeline.AnimationClipAsset before))
        {
            settings.Loop = before.Source.IsLooping;
            settings.Travel = before.Source.RootHorizontal;
            settings.Vertical = before.Source.RootVertical;
            settings.Turn = before.Source.RootYaw;
        }

        return settings;
    }

    /// Root motion is each clip's own; the file's setting is the default for new clips.
    public bool SettingIsPerPart(string setting) =>
        string.Equals(setting, "RootMotion", StringComparison.Ordinal);

    /// Textures, materials, and the skeleton with its clips each have a setting that leaves them
    /// out.
    public string KindSetting(ImportResourceKind kind) => kind switch
    {
        ImportResourceKind.Texture => "ImportTextures",
        ImportResourceKind.Material => "ImportMaterials",
        ImportResourceKind.Skeleton or ImportResourceKind.AnimationClip => "ImportAnimations",
        _ => string.Empty,
    };

    public object? PrepareOnWorker(string sourcePath)
    {
        LoadedModel loaded = new LoadedModel();
        if (ModelFileLoad.Load(sourcePath, loaded.Model) != ModelLoadResult.Ok)
        {
            return null;
        }

        return loaded;
    }

    /// What a part holds, read from the model the worker read: a mesh's triangles and its parts by
    /// material; a material's shading, colour, metallic, roughness, textures and the parts that draw
    /// with it; a texture's size and the materials using it; the skeleton's bones; a clip's length; a
    /// contributor's part, as it describes it. A part is matched to the model by the name the plan
    /// gives it.
    /// Nothing without that read.
    public void DescribePart(string sourcePath, ImportOptions? options, object? prepared,
        ImportPlanEntry part, List<ImportPartFact> outFacts)
    {
        ArgumentNullException.ThrowIfNull(part);
        ArgumentNullException.ThrowIfNull(outFacts);

        if (prepared is not LoadedModel loaded)
        {
            return;
        }

        Models.Model model = loaded.Model;
        switch (part.Kind)
        {
            case ImportResourceKind.Mesh:
                DescribeMeshPart(model, part, outFacts);
                break;
            case ImportResourceKind.Material:
                DescribeMaterialPart(model, part, outFacts);
                break;
            case ImportResourceKind.Texture:
                DescribeTexturePart(model, part, outFacts);
                break;
            case ImportResourceKind.Skeleton:
                if (!model.Skins.IsEmpty)
                {
                    ModelSkin skin = model.Skins[0];
                    Fact(outFacts, "Bones", Grouped((ulong)skin.JointCount));
                    ReadOnlySpan<int> joints = skin.Joints;
                    if (!joints.IsEmpty && (joints[0] >= 0) && (joints[0] < model.Bones.Length))
                    {
                        Fact(outFacts, "Root bone", model.Bones[joints[0]].Name);
                    }
                }

                break;
            case ImportResourceKind.AnimationClip:
                ReadOnlySpan<ModelAnimation> animations = model.Animations;
                for (int a = 0; a < animations.Length; a++)
                {
                    string name = ImportedNames.ForAsset(animations[a].Name, "anim", a);
                    if (!string.Equals(name, part.SourceName, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    Fact(outFacts, "Length",
                        $"{animations[a].Duration.ToString("F2", CultureInfo.InvariantCulture)} s");
                    Fact(outFacts, "Channels", Grouped((ulong)animations[a].ChannelCount));
                    break;
                }

                break;
            default:
                DescribeContributedPart(model, options, part, outFacts);
                break;
        }
    }

    /// The scale's note: how tall the model comes in with it (and the up axis), from the model read
    /// on the worker.
    public void DescribeSetting(string sourcePath, ImportOptions? options, object? prepared,
        FieldAccessor setting, out string outEffect, out string outReason)
    {
        ArgumentNullException.ThrowIfNull(setting);

        outEffect = string.Empty;
        outReason = string.Empty;

        if ((prepared is not LoadedModel loaded) || (options is not ModelImportOptions chosen)
            || !string.Equals(setting.Name, "Scale", StringComparison.Ordinal))
        {
            return;
        }

        AABB bounds = loaded.Model.Bounds;
        if (!bounds.IsValid())
        {
            return;
        }

        float scale = (chosen.Scale > 0.0f) ? chosen.Scale : 1.0f;
        float height = ((chosen.UpAxis == ModelUpAxis.Z)
            ? (bounds.Max.Z - bounds.Min.Z)
            : (bounds.Max.Y - bounds.Min.Y)) * scale;
        outEffect = (height < 1.0f)
            ? $"Makes it {height.ToString("F3", CultureInfo.InvariantCulture)} m tall"
            : $"Makes it {height.ToString("F2", CultureInfo.InvariantCulture)} m tall";
    }

    public void DescribeImport(string sourcePath, ImportOptions? options, object? prepared,
        ImportPlan outPlan)
    {
        ArgumentNullException.ThrowIfNull(outPlan);

        ModelImportOptions opt = (options as ModelImportOptions) ?? new ModelImportOptions();

        // The worker already loaded it in the two phase path; a headless caller or a test gets the
        // inline load instead.
        Models.Model model;
        if (prepared is LoadedModel payload)
        {
            model = payload.Model;
        }
        else
        {
            model = new Models.Model();
            if (ModelFileLoad.Load(sourcePath, model) != ModelLoadResult.Ok)
            {
                return;
            }
        }

        if (opt.ImportTextures)
        {
            ReadOnlySpan<ModelTexture> textures = model.Textures;
            for (int i = 0; i < textures.Length; i++)
            {
                ModelTexture texture = textures[i];

                // An undecodable image never becomes an asset, so it is not offered either.
                if ((texture == null) || texture.Data.IsEmpty || (texture.Width <= 0)
                    || (texture.Height <= 0)
                    || (texture.DataSize != texture.Width * texture.Height * 4))
                {
                    continue;
                }

                Add(outPlan, ImportResourceKind.Texture, ImportedNames.ForTexture(texture, i));
            }
        }

        if (opt.ImportMaterials)
        {
            ReadOnlySpan<ModelMaterial> materials = model.Materials;
            for (int i = 0; i < materials.Length; i++)
            {
                Add(outPlan, ImportResourceKind.Material,
                    ImportedNames.ForAsset(materials[i].Name, "mat", i));
            }
        }

        if (opt.ImportAnimations && !model.Skins.IsEmpty)
        {
            Add(outPlan, ImportResourceKind.Skeleton,
                ImportedNames.ForSkeleton(model.Skins[0]));

            ReadOnlySpan<ModelAnimation> animations = model.Animations;
            for (int a = 0; a < animations.Length; a++)
            {
                Add(outPlan, ImportResourceKind.AnimationClip,
                    ImportedNames.ForAsset(animations[a].Name, "anim", a));
            }
        }

        // The SAME fold the fan out runs, so the dialog lists exactly the mesh assets the import
        // will create rather than one per model mesh.
        bool hasSkin = !model.Skins.IsEmpty;
        ReadOnlySpan<ModelMesh> meshes = model.Meshes;
        List<int> foldsInto = [];
        List<List<int>> lodLevels = [];
        ModelLodFold.Compute(model, foldsInto, lodLevels);

        for (int i = 0; i < meshes.Length; i++)
        {
            if (foldsInto[i] >= 0)
            {
                continue;
            }

            string name = ImportedNames.ForAsset(meshes[i].Name, "mesh", i);
            Add(outPlan, ImportResourceKind.Mesh, name);

            bool skinned = ModelCook.IsSkinned(meshes[i]) && hasSkin;
            foreach (ModelImportContributor contributor in ModelImportContributors.All)
            {
                List<string> parts = [];
                contributor.PlanMesh(meshes[i], name, skinned, opt.Added(contributor.Id), parts);
                foreach (string made in parts)
                {
                    Add(outPlan, contributor.Kind, made);
                }
            }
        }
    }

    public void StoredSelection(Group? group, string sourcePath, ImportPlan outPlan)
    {
        ArgumentNullException.ThrowIfNull(outPlan);

        string stem = ImportPaths.StemOf(ImportPaths.FileNameOf(sourcePath)).ToString();
        Group? modelGroup = group?.GetGroup(stem);
        if (modelGroup == null)
        {
            return;
        }

        Instance? instance = modelGroup.GetInstance(stem);
        if ((instance == null)
            || !string.Equals(instance.TypeName, ManifestType, StringComparison.Ordinal))
        {
            return;
        }

        if (instance.ReadObject() is not ModelManifestAsset asset)
        {
            return;
        }

        // COPIED out rather than handed over: the plan outlives the asset the read made.
        foreach (ImportPlanEntry entry in asset.ImportSelection.Entries)
        {
            ImportPlanEntry copy = new ImportPlanEntry(entry.Kind, entry.SourceName,
                entry.TargetName)
            {
                Enabled = entry.Enabled,
            };
            outPlan.Add(copy);
        }
    }

    /// A model claims its folder (named after the file) and the manifest in it: another file's model
    /// there is a clash of its type; anything else in the folder keeps the name apart as before (the
    /// manifest takes the next free one).
    public void FindClash(Group? group, string sourcePath, ImportPlan? plan, string ledgerPath,
        ImportClash outClash)
    {
        ArgumentNullException.ThrowIfNull(outClash);

        outClash.Clear();
        string stem = ImportPaths.StemOf(ImportPaths.FileNameOf(sourcePath)).ToString();
        Group? modelGroup = group?.GetGroup(stem);
        if (modelGroup == null)
        {
            return;
        }

        ImportPaths.FindImportClash(modelGroup, stem, ManifestType, sourcePath, ledgerPath,
            outClash);
        if (outClash.Kind == ImportClashKind.OtherType)
        {
            outClash.Clear();
        }
    }

    public Result<Instance> Import(string sourcePath, ImportContext context, Group group,
        ImportOptions? options, object? prepared, List<DeferredImportWrite>? deferredWrites)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(group);

        ModelImportOptions opt = (options as ModelImportOptions) ?? new ModelImportOptions();

        // The source's NAME is known without copying it; the copy itself, and the sidecars below,
        // are bulk file work that goes to the worker when there is one.
        string sourceFileName = ImportPaths.FileNameOf(sourcePath).ToString();
        if (sourceFileName.Length == 0)
        {
            return Result<Instance>.Fail(ErrorCode.InvalidArgument);
        }

        // The clash rule (ImportPaths.FindImportClash) over the model's folder: another file's model
        // there is refused, replaced or kept beside under the next folder name, as the context says;
        // this file's own earlier import is re-imported in place.
        ImportClash clash = new ImportClash();
        FindClash(group, sourcePath, null, context.LedgerPath, clash);
        if (!ImportPaths.ImportClashAllows(clash, context.OnConflict))
        {
            return Result<Instance>.Fail(ErrorCode.AlreadyExists);
        }

        string folderName = ImportPaths.StemOf(sourceFileName).ToString();

        // A new model never writes over a file another one copied in.
        bool overwriteOwn = false;
        if ((clash.Kind == ImportClashKind.Reimport)
            || ((clash.Kind == ImportClashKind.SameType)
                && (context.OnConflict == ImportConflictChoice.Replace)))
        {
            if (clash.Existing?.ReadObject() is Asset asset)
            {
                overwriteOwn = ImportPaths.FileNameOf(asset.FileName.Value)
                    .SequenceEqual(sourceFileName);
            }
        }
        else if (clash.Kind == ImportClashKind.SameType)
        {
            // KeepBoth.
            folderName = group.UniqueGroupName(folderName);
        }

        // Its files go in its own group's folder (the group it is about to claim, under the one it
        // is imported into): the model file, its sidecars and its textures.
        ImportContext placed = new ImportContext(context.Sources);
        placed.CopyFrom(context);
        placed.Folder = Core.IO.Path.Join(ImportPaths.GroupFolder(group, string.Empty),
            folderName);

        string fileName;
        if (deferredWrites != null)
        {
            // Named now (from what is there and the ledger), copied on the worker.
            fileName = ImportPaths.SourcesNameFor(placed, sourcePath, overwriteOwn);
            DeferredImportWrite copy = new DeferredImportWrite
            {
                CopyFrom = sourcePath,
                CopyTo = placed.FileOf(fileName),
            };
            deferredWrites.Add(copy);
        }
        else
        {
            Result<string> copied = ImportPaths.CopyIntoSources(placed, sourcePath, overwriteOwn);
            if (!copied.IsOk)
            {
                return Result<Instance>.Fail(copied.Error);
            }

            fileName = copied.Value;
        }

        // The load either arrived from the worker phase or runs inline. Either way it reads the
        // ORIGINAL path: a .gltf names sidecars living beside the file it was dropped from, not
        // beside the copy in the sources tree.
        //
        // A PREPARED model outlives the deferred flush, the caller holding it for exactly that; an
        // inline one dies with this call. Only the former can have its mesh work deferred onto the
        // worker.
        Models.Model model;
        bool preparedModel = false;
        if (prepared is LoadedModel payload)
        {
            model = payload.Model;
            preparedModel = true;
        }
        else
        {
            model = new Models.Model();
            if (ModelFileLoad.Load(sourcePath, model) != ModelLoadResult.Ok)
            {
                return Result<Instance>.Fail(ErrorCode.InvalidArgument);
            }
        }

        // Before anything reads a length or a direction.
        ModelImportFrame.Apply(model, opt.Scale, opt.UpAxis);

        bool sidecarsCopied = string.Equals(ImportPaths.ExtensionLower(sourcePath), "gltf",
            StringComparison.Ordinal);
        if (sidecarsCopied)
        {
            GltfSidecars.Copy(sourcePath, placed, deferredWrites);
        }

        // The folder's and the manifest's name.
        string stem = folderName;
        Group? modelGroup = group.CreateGroup(stem);
        if (modelGroup == null)
        {
            return Result<Instance>.Fail(ErrorCode.Unknown);
        }

        ModelManifestAsset manifestAsset = new ModelManifestAsset();
        manifestAsset.FileName.Set(fileName);
        ModelManifestSource manifest = manifestAsset.Manifest;
        manifest.BoundsMin = model.Bounds.Min;
        manifest.BoundsMax = model.Bounds.Max;

        // Re-import memory: what the dialog settled this time is what the next import starts from.
        foreach (ImportPlanEntry entry in opt.Selection.Entries)
        {
            ImportPlanEntry copy = new ImportPlanEntry(entry.Kind, entry.SourceName,
                entry.TargetName)
            {
                Enabled = entry.Enabled,
            };
            manifestAsset.ImportSelection.Add(copy);
        }

        // Names claimed THIS run, which is the scope a numeric suffix disambiguates within. The
        // manifest is named for the file and written last: its name is reserved first, so a
        // sub-asset named like the model (a material "Gem_Blue" in Gem_Blue.gltf) takes a suffix
        // rather than the manifest's instance.
        List<string> claimed = [stem];

        List<Guid> textureGuids = [];

        // A base colour's copies for its other cutoffs (ModelImportTextures.Import).
        Dictionary<ulong, Guid> alphaCopies = [];
        if (opt.ImportTextures)
        {
            ModelImportTextures.Import(model, placed, sidecarsCopied, modelGroup, opt,
                textureGuids, alphaCopies, claimed, deferredWrites);
        }
        else
        {
            // The list stays parallel to the model's textures whether they imported or not, so a
            // material's texture index still lands where it should.
            for (int i = 0; i < model.Textures.Length; i++)
            {
                textureGuids.Add(Guid.Empty);
            }
        }

        // What an earlier import of this model wrote, which a re-import keeps the user's changes
        // against and removes what it no longer makes by.
        ModelManifestAsset? before = PreviousManifest(modelGroup, stem);

        if (opt.ImportMaterials)
        {
            ModelImportMaterials.Import(model, modelGroup, textureGuids, alphaCopies, manifestAsset,
                before, claimed, deferredWrites, opt, fileName);
        }

        if (opt.ImportAnimations)
        {
            ModelImportSkeleton.Import(model, modelGroup, manifest, claimed, opt);
        }

        // Per manifest mesh slot, which is what contributors key their parts on.
        List<string> meshSourceNames = [];
        Result meshes = ModelImportMeshes.Import(model, modelGroup, manifest, claimed,
            deferredWrites, opt.GenerateLods, opt, meshSourceNames,
            preparedModel && (deferredWrites != null));
        if (!meshes.IsOk)
        {
            return Result<Instance>.Fail(meshes.Error);
        }

        ModelImportContributions.Import(modelGroup, manifest, claimed, opt, meshSourceNames);
        ModelImportContributions.KeepAbsent(modelGroup, stem, manifest);
        ModelImportNodes.Import(model, manifest);

        // What this import made, recorded so the next one can tell what it no longer makes. The
        // manifest's own name is reserved in the list, not made.
        foreach (string name in claimed)
        {
            Instance? made = Group.NamesEqualIgnoringCase(name, stem)
                ? null
                : modelGroup.GetInstanceIgnoringCase(name);
            if (made != null)
            {
                manifestAsset.Imported.Add(made.Id);
            }
        }

        // A previous import's manifest is reused (its guid survives a re-import); a different type
        // squatting the name (an import from before the name was reserved) keeps its instance, and
        // the manifest takes the next free name, as does a part holding it in another case.
        Instance? instance = modelGroup.GetInstanceIgnoringCase(stem);
        if (instance == null)
        {
            instance = modelGroup.CreateInstance(stem, ManifestType);
        }
        else if (!string.Equals(instance.Name, stem, StringComparison.Ordinal)
            || !string.Equals(instance.TypeName, ManifestType, StringComparison.Ordinal))
        {
            instance = modelGroup.CreateInstance(modelGroup.UniqueInstanceName(stem),
                ManifestType);
        }

        if (instance == null)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Import: '{fileName}': no free name for its manifest in '{modelGroup.GetPath()}'");
            return Result<Instance>.Fail(ErrorCode.Unknown);
        }

        Result written = instance.WriteObject(manifestAsset);
        if (!written.IsOk)
        {
            return Result<Instance>.Fail(written.Error);
        }

        if (before != null)
        {
            RemoveNoLongerMade(modelGroup, before, manifestAsset, fileName);
        }

        return Result<Instance>.Ok(instance);
    }

    /// The manifest an earlier import of this model wrote, or null for a first import.
    private static ModelManifestAsset? PreviousManifest(Group modelGroup, string stem)
    {
        Instance? previous = modelGroup.GetInstanceIgnoringCase(stem);
        if ((previous == null)
            || !string.Equals(previous.TypeName, ManifestType, StringComparison.Ordinal))
        {
            return null;
        }

        return previous.ReadObject() as ModelManifestAsset;
    }

    /// Deletes what the previous import made in the model's folder and this one did not: the
    /// meshes, materials, textures and clips of parts the file no longer has. A part this import
    /// still makes keeps its instance, matched by name, and so its identity. Only the model's own
    /// folder is touched, so an asset moved out of it, or one it borrowed, stays.
    private static void RemoveNoLongerMade(Group modelGroup, ModelManifestAsset before,
        ModelManifestAsset now, string fileName)
    {
        HashSet<Guid> kept = [.. now.Imported];
        List<Guid> earlier = (before.Imported.Count > 0)
            ? before.Imported
            : ListedBy(before.Manifest);

        int removed = 0;
        foreach (Guid id in earlier)
        {
            if ((id == Guid.Empty) || kept.Contains(id))
            {
                continue;
            }

            Instance? stale = modelGroup.Database.GetInstance(id);
            if ((stale == null) || !ReferenceEquals(stale.OwningGroup, modelGroup)
                || string.Equals(stale.TypeName, ManifestType, StringComparison.Ordinal))
            {
                continue;
            }

            if (modelGroup.Database.DeleteInstance(id).IsOk)
            {
                removed++;
            }
        }

        if (removed > 0)
        {
            GlobalLogger.Log(LogLevel.Information,
                $"Import: '{fileName}': removed {removed} asset(s) the model no longer has");
        }
    }

    /// What a manifest written before imports recorded what they made still names: its meshes,
    /// collision shapes, materials and their albedo textures, skeleton, clips and contributions.
    private static List<Guid> ListedBy(ModelManifestSource manifest)
    {
        List<Guid> ids = [];
        ids.AddRange(manifest.MeshGuid);
        ids.AddRange(manifest.CollisionGuid);
        ids.AddRange(manifest.MaterialGuid);
        ids.AddRange(manifest.MaterialAlbedo);
        ids.Add(manifest.SkeletonGuid);
        ids.AddRange(manifest.AnimationGuid);
        ids.AddRange(manifest.ExtraGuid);
        return ids;
    }

    private static void Add(ImportPlan plan, ImportResourceKind kind, string name) =>
        plan.Add(new ImportPlanEntry(kind, name, name));

    private static void Fact(List<ImportPartFact> outFacts, string label, string value) =>
        outFacts.Add(new ImportPartFact(label, value));

    /// A mesh's triangles: its corners, three at a time (a mesh with no index buffer draws its
    /// vertices so).
    public static ulong MeshTriangles(ModelMesh mesh)
    {
        int corners = (mesh.IndexCount > 0) ? mesh.IndexCount : mesh.VertexCount;
        return (ulong)int.Max(corners, 0) / 3;
    }

    /// The material `index` names in `model`; "No material" when it names none.
    private static string MaterialName(Models.Model model, int index) =>
        ((index >= 0) && (index < model.Materials.Length))
            ? model.Materials[index].Name
            : "No material";

    /// The texture `index` names, with its `slot`, appended to the list `outText` holds.
    private static void TextureSlot(Models.Model model, int index, string slot, StringBuilder outText)
    {
        if ((index < 0) || (index >= model.Textures.Length))
        {
            return;
        }

        if (outText.Length != 0)
        {
            _ = outText.Append(", ");
        }

        _ = outText.Append(ImportedNames.ForTexture(model.Textures[index], index));
        _ = outText.Append(" (").Append(slot).Append(')');
    }

    private static void DescribeMeshPart(Models.Model model, ImportPlanEntry part,
        List<ImportPartFact> outFacts)
    {
        ReadOnlySpan<ModelMesh> meshes = model.Meshes;
        for (int i = 0; i < meshes.Length; i++)
        {
            ModelMesh mesh = meshes[i];
            string name = ImportedNames.ForAsset(mesh.Name, "mesh", i);
            if (!string.Equals(name, part.SourceName, StringComparison.Ordinal))
            {
                continue;
            }

            Fact(outFacts, "Triangles", Grouped(MeshTriangles(mesh)));
            Fact(outFacts, "Skinned", ModelCook.IsSkinned(mesh) ? "Yes" : "No");
            ReadOnlySpan<ModelMeshPart> parts = mesh.Parts;
            Fact(outFacts, "Parts", Grouped((ulong)parts.Length));
            for (int p = 0; p < parts.Length; p++)
            {
                string value = MaterialName(model, parts[p].MaterialIndex) + ", "
                    + Grouped((ulong)int.Max(parts[p].IndexCount, 0) / 3) + " triangles";
                Fact(outFacts, $"Part {p + 1}", value);
            }

            break;
        }
    }

    // A contributor's part: the mesh it is made from, described by the contributor.
    private static void DescribeContributedPart(Models.Model model, ImportOptions? options,
        ImportPlanEntry part, List<ImportPartFact> outFacts)
    {
        ModelImportContributor? contributor = ModelImportContributors.ForKind(part.Kind);
        if (contributor == null)
        {
            return;
        }

        object? settings = options?.Added(contributor.Id);
        bool hasSkin = !model.Skins.IsEmpty;
        ReadOnlySpan<ModelMesh> meshes = model.Meshes;
        List<string> parts = [];
        for (int i = 0; i < meshes.Length; i++)
        {
            string name = ImportedNames.ForAsset(meshes[i].Name, "mesh", i);
            parts.Clear();
            contributor.PlanMesh(meshes[i], name, ModelCook.IsSkinned(meshes[i]) && hasSkin,
                settings, parts);
            foreach (string made in parts)
            {
                if (string.Equals(made, part.SourceName, StringComparison.Ordinal))
                {
                    contributor.DescribePart(meshes[i], name, settings, made, outFacts);
                    return;
                }
            }
        }
    }

    private static void DescribeMaterialPart(Models.Model model, ImportPlanEntry part,
        List<ImportPartFact> outFacts)
    {
        ReadOnlySpan<ModelMaterial> materials = model.Materials;
        for (int i = 0; i < materials.Length; i++)
        {
            ModelMaterial material = materials[i];
            string name = ImportedNames.ForAsset(material.Name, "mat", i);
            if (!string.Equals(name, part.SourceName, StringComparison.Ordinal))
            {
                continue;
            }

            string shading = material.Shading switch
            {
                ShadingModel.Phong => "Phong",
                ShadingModel.Lambert => "Lambert",
                ShadingModel.Unlit => "Unlit",
                _ => "PBR, metallic and roughness",
            };
            Fact(outFacts, "Shading", shading);
            Float4 colour = material.BaseColorFactor;
            Fact(outFacts, "Base colour", string.Create(CultureInfo.InvariantCulture,
                $"R {colour.X:F2} G {colour.Y:F2} B {colour.Z:F2}"));
            Fact(outFacts, "Metallic", string.Create(CultureInfo.InvariantCulture,
                $"{material.MetallicFactor:F2}"));
            Fact(outFacts, "Roughness", string.Create(CultureInfo.InvariantCulture,
                $"{material.RoughnessFactor:F2}"));

            StringBuilder slots = new StringBuilder();
            TextureSlot(model, material.BaseColorTextureIndex, "base colour", slots);
            TextureSlot(model, material.NormalTextureIndex, "normal", slots);
            TextureSlot(model, material.MetallicRoughnessTextureIndex, "metal rough", slots);
            TextureSlot(model, material.OcclusionTextureIndex, "occlusion", slots);
            TextureSlot(model, material.EmissiveTextureIndex, "emissive", slots);
            Fact(outFacts, "Textures", (slots.Length == 0) ? "None" : slots.ToString());

            StringBuilder users = new StringBuilder();
            int count = 0;
            ReadOnlySpan<ModelMesh> drawing = model.Meshes;
            for (int mi = 0; mi < drawing.Length; mi++)
            {
                ReadOnlySpan<ModelMeshPart> parts = drawing[mi].Parts;
                for (int pi = 0; pi < parts.Length; pi++)
                {
                    if (parts[pi].MaterialIndex != i)
                    {
                        continue;
                    }

                    if (count < 3)
                    {
                        if (users.Length != 0)
                        {
                            _ = users.Append(", ");
                        }

                        _ = users.Append(ImportedNames.ForAsset(drawing[mi].Name, "mesh", mi));
                        _ = users.Append(CultureInfo.InvariantCulture, $", part {pi + 1}");
                    }

                    count++;
                }
            }

            if (count > 3)
            {
                _ = users.Append(CultureInfo.InvariantCulture, $", and {count - 3} more");
            }

            Fact(outFacts, "Used by", (count == 0) ? "No part" : users.ToString());
            break;
        }
    }

    private static void DescribeTexturePart(Models.Model model, ImportPlanEntry part,
        List<ImportPartFact> outFacts)
    {
        ReadOnlySpan<ModelTexture> textures = model.Textures;
        for (int i = 0; i < textures.Length; i++)
        {
            string name = ImportedNames.ForTexture(textures[i], i);
            if (!string.Equals(name, part.SourceName, StringComparison.Ordinal))
            {
                continue;
            }

            Fact(outFacts, "Size", $"{textures[i].Width} × {textures[i].Height}");

            StringBuilder users = new StringBuilder();
            foreach (ModelMaterial material in model.Materials)
            {
                if (material == null)
                {
                    continue;
                }

                string slot = string.Empty;
                if (material.BaseColorTextureIndex == i)
                {
                    slot = "base colour";
                }
                else if (material.NormalTextureIndex == i)
                {
                    slot = "normal";
                }
                else if (material.MetallicRoughnessTextureIndex == i)
                {
                    slot = "metal rough";
                }
                else if (material.OcclusionTextureIndex == i)
                {
                    slot = "occlusion";
                }
                else if (material.EmissiveTextureIndex == i)
                {
                    slot = "emissive";
                }

                if (slot.Length == 0)
                {
                    continue;
                }

                if (users.Length != 0)
                {
                    _ = users.Append(", ");
                }

                _ = users.Append(material.Name).Append(" (").Append(slot).Append(')');
            }

            Fact(outFacts, "Used by", (users.Length == 0) ? "No material" : users.ToString());
            break;
        }
    }
}
