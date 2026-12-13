using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Core.Serialization;
using Diligent.Engine.Composition;
using Diligent.Input;
using Diligent.Input.Pipeline;
using Diligent.Pipeline.Core;
using Diligent.Pipeline.Importer;
using Diligent.Scenes;
using Diligent.Scenes.Resource;

namespace Dialogue;

/// A dialogue file: a `.dialogue` text in the project's sources, which the cook parses and checks,
/// and the cast and dialogue assets its conversations name, which several files may share.
[Category("Dialogue")]
[DisplayName("Dialogue")]
[Serialized]
public sealed partial class DialogueAsset : Asset
{
    [DisplayName("Cast")]
    [References("Dialogue.DialogueCastAsset")]
    public Guid Cast;

    [DisplayName("Dialogue Assets")]
    [References("Dialogue.DialogueAssetListAsset")]
    public Guid Assets;
}

/// The project's cast, edited in the inspector: the speakers its conversations name.
[Category("Dialogue")]
[DisplayName("Dialogue Cast")]
[Serialized]
public sealed partial class DialogueCastAsset : Asset
{
    [DisplayName("Speakers")]
    public List<DialogueSpeaker> Speakers = [];
}

/// The project's dialogue assets, edited in the inspector: the sounds, sequences and other assets
/// its conversations name, each by a name of its own, so a rename or a move breaks no conversation.
[Category("Dialogue")]
[DisplayName("Dialogue Assets")]
[Serialized]
public sealed partial class DialogueAssetListAsset : Asset
{
    [DisplayName("Assets")]
    public List<DialogueAssetEntry> Entries = [];
}

/// The dialogue's asset types' registration, which the Pipeline part's load runs (recorded and
/// reversed).
[SerializableRegistry]
public static partial class DialoguePipelineTypes
{
}

/// Reads the source file `fileName` (as an asset names it); the text, or a failure when it cannot
/// be read.
public delegate Result<string> DialogueSourceReader(string fileName);

/// A dialogue file's project: what its checks read, gathered from a source database and the
/// sources it links. The cook and the MCP tools build it the same way.
public sealed class DialogueProject
{
    public bool HasCast;
    public bool HasDialogueAssets;
    public bool HasInputMap;

    /// The file's own asset; nil when it has none yet.
    public Guid Self;

    public List<DialogueCommandForm> Commands { get; } = [];

    /// A command whose form is not one (line 0).
    public List<DialogueProblem> SettingsProblems { get; } = [];

    public List<DialogueSpeaker> Cast { get; } = [];

    public List<DialogueAssetEntry> DialogueAssets { get; } = [];

    /// Every other dialogue file's conversations.
    public List<DialogueFileConversations> OtherFiles { get; } = [];

    /// The flags every other file sets or clears.
    public List<string> FlagsSet { get; } = [];

    /// Every other dialogue file's asset.
    public List<Guid> Files { get; } = [];

    /// Every input map's actions.
    public List<string> Actions { get; } = [];

    public List<Guid> InputMaps { get; } = [];

    /// Every dialogue file's instance under `group`, its subgroups included.
    public static void DialogueAssetsOf(Group group, List<Instance> outInstances) =>
        InstancesOf(group, typeof(DialogueAsset), outInstances);

    /// Every instance of the asset type `type` under `group`, its subgroups included.
    public static void InstancesOf(Group group, Type type, List<Instance> outInstances)
    {
        ArgumentNullException.ThrowIfNull(type);

        InstancesNamed(group, type.FullName ?? string.Empty, outInstances);
    }

    /// Gathers it for the dialogue file `file` (its cast and dialogue assets; `self`, its id, nil
    /// for none) from `db`, reading the other files' sources through `readSource`.
    public void Gather(DialogueSettings settings, DialogueAsset file, IContentDatabase db,
        DialogueSourceReader? readSource, Guid self)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(db);

        Self = self;
        foreach (string text in settings.Commands)
        {
            DialogueCommandForm form = new DialogueCommandForm();
            if (!DialogueFormat.ParseCommandForm(text, form, out string error))
            {
                SettingsProblems.Add(new DialogueProblem(0,
                    string.Create(CultureInfo.InvariantCulture,
                        $"the dialogue settings' command `{text}`: {error}")));
                continue;
            }

            foreach (DialogueCommandForm other in Commands)
            {
                if (other.Name == form.Name)
                {
                    SettingsProblems.Add(new DialogueProblem(0,
                        string.Create(CultureInfo.InvariantCulture,
                            $"the dialogue settings declare two commands named `{form.Name}`")));
                }
            }

            Commands.Add(form);
        }

        if (file.Cast != Guid.Empty)
        {
            if (db.ReadObject(file.Cast) is DialogueCastAsset castAsset)
            {
                Cast.AddRange(castAsset.Speakers);
                HasCast = true;
            }
        }

        if (file.Assets != Guid.Empty)
        {
            if (db.ReadObject(file.Assets) is DialogueAssetListAsset list)
            {
                DialogueAssets.AddRange(list.Entries);
                HasDialogueAssets = true;
            }
        }

        Group? root = db.RootGroup;
        if (root == null)
        {
            return;
        }

        List<Instance> maps = [];
        InstancesOf(root, typeof(InputMapAsset), maps);
        foreach (Instance instance in maps)
        {
            if (db.ReadObject(instance.Id) is not InputMapAsset map)
            {
                continue;
            }

            HasInputMap = true;
            InputMaps.Add(instance.Id);
            foreach (ActionSet set in map.Map.Sets)
            {
                foreach (InputAction action in set.Actions)
                {
                    Actions.Add(action.Name);
                }
            }
        }

        List<Instance> files = [];
        DialogueAssetsOf(root, files);
        foreach (Instance instance in files)
        {
            if (instance.Id == self)
            {
                continue;
            }

            Files.Add(instance.Id);
            if ((db.ReadObject(instance.Id) is not DialogueAsset other) || (readSource == null))
            {
                // Its own cook says so.
                continue;
            }

            Result<string> text = readSource(other.FileName.Value);
            if (text.IsError)
            {
                continue;
            }

            DialogueParse parse = new DialogueParse();
            DialogueFormat.ParseDialogue(text.Value, Commands, parse);

            // What a file reads is no other file's business.
            List<string> flagsRead = [];
            DialogueFileConversations facts = new DialogueFileConversations
            {
                File = instance.Id,
            };

            OtherFiles.Add(facts);
            DialogueChecks.CollectDialogueFacts(parse, facts.Conversations, FlagsSet, flagsRead);
        }
    }

    private static void InstancesNamed(Group group, string typeName, List<Instance> outInstances)
    {
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(outInstances);

        foreach (Instance instance in group.Instances)
        {
            if (instance.TypeName == typeName)
            {
                outInstances.Add(instance);
            }
        }

        foreach (Group child in group.Groups)
        {
            InstancesNamed(child, typeName, outInstances);
        }
    }
}

/// The project's assets by guid, as the checks ask for them: an asset's name, and its type by its
/// short name ("AudioClipAsset"), as the checks and the forms' `asset(Type)` name types.
public sealed class DatabaseDialogueAssets : IDialogueAssets
{
    /// The caller's.
    private readonly IContentDatabase m_db;

    public DatabaseDialogueAssets(IContentDatabase db) => m_db = db;

    public string NameOf(Guid id)
    {
        Instance? instance = m_db.GetInstance(id);
        return (instance != null) ? instance.Name : string.Empty;
    }

    public string AssetTypeOf(Guid id)
    {
        Instance? instance = m_db.GetInstance(id);
        if (instance == null)
        {
            return string.Empty;
        }

        string name = instance.TypeName;
        int dot = name.LastIndexOf('.');
        return (dot >= 0) ? name[(dot + 1)..] : name;
    }
}

/// The levels conversations name, each loaded once into a scratch scene (its prefabs placed, as a
/// load places them) for its entities' names.
public sealed class LoadedLevels : IDialogueLevels
{
    /// The caller's.
    private readonly IContentDatabase m_db;

    private readonly List<Loaded> m_loaded = [];

    public LoadedLevels(IContentDatabase db) => m_db = db;

    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "A level loads here to read its entities' names; the cook is not trimmed.")]
    public IReadOnlyList<string>? EntityNames(Guid level)
    {
        foreach (Loaded already in m_loaded)
        {
            if (already.Level == level)
            {
                return already.Ok ? already.Names : null;
            }
        }

        Loaded loaded = new Loaded
        {
            Level = level,
        };

        m_loaded.Add(loaded);
        Instance? instance = m_db.GetInstance(level);
        if (instance == null)
        {
            return null;
        }

        using Scene scratch = new Scene("__dialogue_level");
        EngineSceneComposition.AddAllSceneManagers(scratch);
        if (SceneStorage.LoadScene(instance, scratch).IsError)
        {
            return null;
        }

        if (scratch.PendingPrefabInstanceCount > 0)
        {
            // The spawn owns each stream it is handed; a nested prefab resolves through the same
            // reader, one level at a time.
            IContentDatabase db = m_db;
            ScenePrefabs.ResolveScenePrefabs(scratch, prefabId =>
            {
                Instance? prefab = db.GetInstance(prefabId);
                return prefab?.ReadData(SceneExportSupport.SceneStream);
            });
        }

        scratch.ForEachEntity(entity => loaded.Names.Add(scratch.GetEntityName(entity)));
        loaded.Ok = true;
        return loaded.Names;
    }

    private sealed class Loaded
    {
        public Guid Level;
        public bool Ok;

        public List<string> Names { get; } = [];
    }
}

public static class DialogueCook
{
    /// Parses `text` into `outParse` and checks it against `project`, its assets reached through
    /// `db` (null: their names and types are not checked) and the levels its conversations name
    /// loaded into scratch scenes from it.
    public static void CookDialogue(string text, DialogueSettings settings,
        DialogueProject project, IContentDatabase? db, DialogueParse outParse)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(outParse);

        DialogueFormat.ParseDialogue(text, project.Commands, outParse);
        foreach (DialogueProblem problem in project.SettingsProblems)
        {
            outParse.Problems.Add(new DialogueProblem(problem.Line, problem.Message,
                problem.Warning));
        }

        DialogueCheckInputs inputs = new DialogueCheckInputs
        {
            Cast = project.HasCast ? project.Cast : null,
            DialogueAssets = project.HasDialogueAssets ? project.DialogueAssets : null,
            Commands = project.Commands,
            ProvidedFlags = settings.ProvidedFlags,
            Self = project.Self,
            OtherFiles = project.OtherFiles,
            OtherFlagsSet = project.FlagsSet,
            Assets = (db != null) ? new DatabaseDialogueAssets(db) : null,
            Actions = project.HasInputMap ? project.Actions : null,
            Levels = (db != null) ? new LoadedLevels(db) : null,
        };

        DialogueChecks.CheckDialogue(outParse, inputs);
    }

    /// Checks `text` as the dialogue file `self` (its asset in `db`) into `outParse`, as the cook
    /// does: its project gathered, every other file read through `read`. What the MCP tools check;
    /// a file with no asset in `db` checks against no cast or dialogue assets.
    public static void CheckDialogueText(string text, DialogueSettings settings, Guid self,
        IContentDatabase db, DialogueSourceReader? read, DialogueParse outParse)
    {
        ArgumentNullException.ThrowIfNull(db);

        DialogueProject project = new DialogueProject();
        DialogueAsset file = ((self != Guid.Empty) ? db.ReadObject(self) : null) as DialogueAsset
            ?? new DialogueAsset();
        project.Gather(settings, file, db, read, self);
        CookDialogue(text, settings, project, db, outParse);
    }

    /// The source database the cook reads asset envelopes from: a scan's context carries it as
    /// Database, a build's as SourceDatabase.
    public static IContentDatabase? SourceDatabase(AssetBuildContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        return context.SourceDatabase ?? context.Database;
    }
}

/// Cooks a dialogue file: gathers the project (the settings' commands, the cast, the dialogue
/// assets and what the other dialogue files hold), parses and checks the file, logs each problem
/// at its line, and writes the conversations, or fails on an error.
public sealed class DialogueBuilder : IAssetBuilder
{
    /// The plugin's, held by the host while the plugin is loaded.
    private readonly DialogueSettings m_settings;

    public DialogueBuilder(DialogueSettings settings) => m_settings = settings;

    public Type AssetType => typeof(DialogueAsset);

    public Type ProductType => typeof(DialogueSource);

    /// What the checks read from the settings: a change recooks every dialogue file.
    public ulong EnvironmentHash
    {
        get
        {
            ulong hash = Hashing.FnvOffsetBasis;
            foreach (string form in m_settings.Commands)
            {
                hash = Hashing.HashText(form, hash);
                hash = Hashing.HashText("\n", hash);
            }

            foreach (string flag in m_settings.ProvidedFlags)
            {
                hash = Hashing.HashText(flag, hash);
                hash = Hashing.HashText("\n", hash);
            }

            return hash;
        }
    }

    /// The cast, the dialogue assets and the input maps are read, and every other dialogue file's
    /// text: a change to any of them can change what this file's checks find (the flags the others
    /// set, the conversations a jump into one names). The other files are their text, not reads: a
    /// read folds in the read asset's own recipe, and each file reading every other is a cycle. The
    /// cast and every dialogue asset but the file itself are what the cooked file refers to at
    /// runtime.
    public void ScanDependencies(Asset asset, AssetBuildContext context, AssetDependencies outDeps)
    {
        ArgumentNullException.ThrowIfNull(outDeps);

        DialogueAsset file = (DialogueAsset)asset;
        IContentDatabase? db = DialogueCook.SourceDatabase(context);
        if (db == null)
        {
            return;
        }

        Guid self = (context.Source != null) ? context.Source.Id : Guid.Empty;
        if (file.Cast != Guid.Empty)
        {
            outDeps.Reads.Add(file.Cast);

            // The runner loads it for the lines' speakers.
            outDeps.References.Add(file.Cast);
        }

        if (file.Assets != Guid.Empty)
        {
            outDeps.Reads.Add(file.Assets);

            // What the conversations play (sounds, sequences, other dialogue files, commands'
            // assets) is reached through the dialogue assets, so an export takes every one.
            if (db.ReadObject(file.Assets) is DialogueAssetListAsset list)
            {
                foreach (DialogueAssetEntry entry in list.Entries)
                {
                    if ((entry.Asset != Guid.Empty) && (entry.Asset != self))
                    {
                        outDeps.References.Add(entry.Asset);
                    }
                }
            }
        }

        Group? root = db.RootGroup;
        if (root == null)
        {
            return;
        }

        List<Instance> maps = [];
        DialogueProject.InstancesOf(root, typeof(InputMapAsset), maps);
        foreach (Instance instance in maps)
        {
            outDeps.Reads.Add(instance.Id);
        }

        List<Instance> files = [];
        DialogueProject.DialogueAssetsOf(root, files);
        foreach (Instance instance in files)
        {
            if (instance.Id == self)
            {
                continue;
            }

            if (db.ReadObject(instance.Id) is DialogueAsset other)
            {
                outDeps.AddFile(other.FileName.Value);
            }
        }
    }

    public Result Build(Asset asset, AssetBuildContext context)
    {
        ArgumentNullException.ThrowIfNull(asset);
        ArgumentNullException.ThrowIfNull(context);

        if (context.Output == null)
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        string file = asset.FileName.Value;
        Result<string> text = AssetSource.ReadText(context, file);
        if (text.IsError)
        {
            GlobalLogger.Log(LogLevel.Error,
                $"Dialogue: '{file}': the dialogue file is missing");
            return Result.Fail(text.Error);
        }

        IContentDatabase? db = DialogueCook.SourceDatabase(context);
        DialogueProject project = new DialogueProject();
        if (db != null)
        {
            project.Gather(m_settings, (DialogueAsset)asset, db,
                fileName => AssetSource.ReadText(context, fileName),
                (context.Source != null) ? context.Source.Id : Guid.Empty);
        }

        DialogueParse parse = new DialogueParse();
        DialogueCook.CookDialogue(text.Value, m_settings, project, db, parse);
        foreach (DialogueProblem problem in parse.Problems)
        {
            GlobalLogger.Log(problem.Warning ? LogLevel.Warning : LogLevel.Error,
                $"Dialogue: {file}:{problem.Line}: {problem.Message}");
        }

        if (!parse.Ok)
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        DialogueSource cooked = new DialogueSource
        {
            Cast = ((DialogueAsset)asset).Cast,
        };

        cooked.Conversations.AddRange(parse.Conversations);
        cooked.Lines.AddRange(parse.Lines);
        return context.Output.WriteObject(cooked);
    }
}

/// Cooks the cast to its speakers.
public sealed class DialogueCastBuilder : IAssetBuilder
{
    public Type AssetType => typeof(DialogueCastAsset);

    public Type ProductType => typeof(DialogueCastSource);

    /// Its scan reads only the asset, so the cook keeps it while the asset is unchanged.
    public bool ScanReadsOnlyTheAsset => true;

    /// What the cast refers to at run time: its portraits, clips and sounds must exist.
    public void ScanDependencies(Asset asset, AssetBuildContext context, AssetDependencies outDeps)
    {
        ArgumentNullException.ThrowIfNull(outDeps);

        DialogueCastAsset cast = (DialogueCastAsset)asset;

        void Refer(Guid id)
        {
            if (id != Guid.Empty)
            {
                outDeps.References.Add(id);
            }
        }

        foreach (DialogueSpeaker speaker in cast.Speakers)
        {
            Refer(speaker.Portrait);
            Refer(speaker.Talk);
            Refer(speaker.Voice);
            foreach (DialogueMood mood in speaker.Moods)
            {
                Refer(mood.Portrait);
            }

            foreach (Guid clip in speaker.Clips)
            {
                Refer(clip);
            }
        }
    }

    public Result Build(Asset asset, AssetBuildContext context)
    {
        ArgumentNullException.ThrowIfNull(asset);
        ArgumentNullException.ThrowIfNull(context);

        if (context.Output == null)
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        // The cooked form borrows the asset's speakers for the write and gives them back.
        DialogueCastSource cooked = new DialogueCastSource();
        cooked.Speakers.AddRange(((DialogueCastAsset)asset).Speakers);
        Result written = context.Output.WriteObject(cooked);
        cooked.Speakers.Clear();
        return written;
    }
}

/// Imports a `.dialogue` file: copied into the sources, a DialogueAsset linking it.
public sealed class DialogueFileImporter : IFileImporter
{
    public string Label => "Dialogue";

    public bool Accepts(string extension) => extension == "dialogue";

    public void DescribeImport(string sourcePath, ImportOptions? options, object? prepared,
        ImportPlan outPlan) => ImportPaths.SingleAssetPlan(sourcePath, outPlan);

    public void StoredSelection(Group? group, string sourcePath, ImportPlan outPlan) =>
        ImportPaths.SingleAssetStoredSelection(group, sourcePath, DialogueCreators.TypeName,
            outPlan);

    public string AssetTypeName(string sourcePath) => DialogueCreators.TypeName;

    public Result<Instance> Import(string sourcePath, ImportContext context, Group group,
        ImportOptions? options, object? prepared, List<DeferredImportWrite>? deferredWrites)
    {
        Result<Instance> claimed = ImportPaths.ClaimSingleAsset(context, group, options, sourcePath,
            DialogueCreators.TypeName, out string fileName);
        if (!claimed.IsOk)
        {
            return claimed;
        }

        Instance instance = claimed.Value;
        DialogueAsset asset = new DialogueAsset();
        asset.FileName.Set(fileName);
        Result written = instance.WriteObject(asset);
        return written.IsOk ? Result<Instance>.Ok(instance) : Result<Instance>.Fail(written.Error);
    }
}

/// File > New's three creators, and the names the dialogue's asset types go by.
public static class DialogueCreators
{
    /// The creators' labels, as File > New and asset_create name them.
    public const string DialogueCreator = "Dialogue";

    public const string DialogueCastCreator = "Dialogue Cast";
    public const string DialogueAssetsCreator = "Dialogue Assets";

    /// A dialogue file's type name, as instances record it.
    public const string TypeName = "Dialogue.DialogueAsset";

    private const string Starter =
        "# One statement a line. A conversation starts with its id, then its lines:\n"
        + "#\n"
        + "# conversation greeting\n"
        + "# @ speaker mood: What the speaker says.\n";

    /// File > New's three creators; a new dialogue file takes the settings' default cast and
    /// dialogue assets (`settings`, the plugin's, outlives the creators, which leave with the
    /// plugin).
    public static void AddCreators(PipelinePluginServices services, DialogueSettings settings)
    {
        ArgumentNullException.ThrowIfNull(services);

        _ = services.AddCreator(new AssetCreator(DialogueCreator, "Dialogue",
            typeof(DialogueAsset), context => CreateDialogueFile(context, settings))
            .Under("Dialogue"));
        _ = services.AddCreator(new AssetCreator(DialogueCastCreator, "Dialogue",
            typeof(DialogueCastAsset),
            context => CreateEmpty(context, "Cast", typeof(DialogueCastAsset),
                new DialogueCastAsset()))
            .Under("Dialogue"));
        _ = services.AddCreator(new AssetCreator(DialogueAssetsCreator, "Dialogue",
            typeof(DialogueAssetListAsset),
            context => CreateEmpty(context, "Dialogue Assets", typeof(DialogueAssetListAsset),
                new DialogueAssetListAsset()))
            .Under("Dialogue"));
    }

    /// An asset with no source file of its own, written as it comes: the cast, the dialogue assets.
    private static Instance? CreateEmpty(AssetCreationContext context, string baseName, Type type,
        Asset asset)
    {
        Group? target = context.Target;
        if (target == null)
        {
            return null;
        }

        Instance? instance = target.CreateInstance(
            target.UniqueInstanceName(context.NameOr(baseName)), type.FullName!);
        if (instance == null)
        {
            return null;
        }

        return instance.WriteObject((ISerializable)asset).IsOk ? instance : null;
    }

    /// A new dialogue file from the starter text in the target group's folder under the sources
    /// (the next free name when another file has that one), and the asset pointing at it. Refused
    /// without a sources folder or for a name that is not one file name.
    private static Instance? CreateDialogueFile(AssetCreationContext context,
        DialogueSettings settings)
    {
        Group? target = context.Target;
        if ((target == null) || (context.SourcesRoot.Length == 0))
        {
            return null;
        }

        string name = target.UniqueInstanceName(context.NameOr("Dialogue"));
        if (!AssetCreator.FreeSourceFileName(context, target, name, ".dialogue",
            out string fileName))
        {
            return null;
        }

        string path = context.FileOf(fileName);
        _ = FileSystem.CreateDirectory(Path.Parent(path).ToString());
        if (!FileSystem.WriteFile(path, Encoding.UTF8.GetBytes(Starter)).IsOk)
        {
            return null;
        }

        Instance? instance = target.CreateInstance(name, TypeName);
        if (instance == null)
        {
            return null;
        }

        DialogueAsset asset = new DialogueAsset
        {
            Cast = settings.Cast,
            Assets = settings.Assets,
        };

        asset.FileName.Set(fileName);
        return instance.WriteObject(asset).IsOk ? instance : null;
    }
}
