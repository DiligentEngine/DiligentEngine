using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Core.Serialization;
using Diligent.Engine.Project;
using Diligent.Pipeline.Core;
using Diligent.Runtime;
using Diligent.VFS;

using static Diligent.Xml.Serialization.XmlFormat;
using IoPath = System.IO.Path;

namespace Diligent.Editor.Project;

/// A script language New Project offers: its plugin id and the name its manifest gives it.
///
/// THE LIST IS ALWAYS EMPTY in this engine, and the type stays because New Project's surface asks
/// the question. The no-scripting decision leaves no language plugin to find.
public sealed class ScriptLanguageChoice
{
    public string Id = string.Empty;

    public string Name = string.Empty;
}

/// One of the project's quality levels as the editor offers it: its id and its asset's path.
public sealed class ProjectQualityLevel
{
    public Guid Id;

    public string Name = string.Empty;
}

/// An opened project: the manifest, and the source and cooked content databases mounted over its
/// fixed layout.
///
/// The layout is the engine's (ProjectLayout), so the player and the editor cannot disagree about
/// where anything lives; what is here is the editor's and the tools' way in: the manifest read, the
/// generated directories recreated, the two databases scanned. The cooker, the exporter and the
/// headless MCP host open a project through this without an editor around it.
///
/// Each enabled plugin with content has its Content/ linked into the source database's mount as
/// the group Plugins/&lt;id&gt;, and its Sources/ into every sources mount at the same path, so its
/// records are read, cooked and referred to as the project's own.
///
/// The project's explicit "Always Export" set is a separate committed sidecar, export_roots.xml,
/// loaded on Open: absent is the empty set, the common case, and a present but unreadable file
/// leaves the set empty rather than blocking the open, so an export then over includes, which is
/// safe, never mis-prunes.
///
/// THE SCRIPT LANGUAGE HALF IS GONE, with the language plugins it asked about: see
/// `EnableLanguagesInUse`.
public sealed partial class EditorProject : IDisposable
{
    /// What a file cannot hold in its name, on any platform the project is opened on.
    public const string RefusedNameCharacters = "/\\:*?\"<>|";

    private static readonly string[] Directories =
    [
        ProjectLayout.ContentDir,
        ProjectLayout.SourcesDir,
        ProjectLayout.CookedDir,
        ProjectLayout.EditorDir,
        ProjectLayout.CacheDir,
    ];

    private readonly string m_directory;
    private readonly ProjectSettings m_settings;
    private readonly ExportRootsSet m_exportRoots = new ExportRootsSet();
    private readonly NativeFileSystem m_contentMount;
    private readonly NativeFileSystem m_cookedMount;

    /// Sources/ with Code/ laid in (SourcesMount).
    private readonly NativeFileSystem m_sourcesMount;
    private readonly ContentDatabase m_sourceDatabase;
    private readonly ContentDatabase m_cookedDatabase;

    /// The plugins' content, linked into the mounts.
    private readonly List<PluginContentLink> m_pluginLinks = [];

    /// The enabled plugins' ids, in the manifest's order when the project opened: of two records
    /// with one guid, the project's own answers, then the plugin listed first (KeepsIdentity).
    private readonly List<string> m_identityOrder = [];

    /// PluginLinksRevision.
    private ulong m_pluginLinksRevision;

    /// The cooked database over the sources, for the resources (ResourceDb).
    private readonly LayeredContentDatabase m_resourceDatabase;

    /// The paths written through the Content/ mount while a watcher listens (RecordContentWrites),
    /// from whichever thread wrote, until it takes them (TakeContentWrites). The project holds
    /// them, not the watcher: a write on a worker can land while the watcher goes, and the mount's
    /// hook must never reach a listener that is gone.
    private readonly object m_contentWritesLock = new object();
    private readonly List<string> m_contentWrites = [];

    private bool m_recordContentWrites;
    private bool m_disposed;

    /// Use Create and Open. Takes the settings the manifest read produced.
    private EditorProject(string directory, ProjectSettings settings,
        Action<int>? onScanned = null)
    {
        m_directory = directory;
        m_settings = settings;

        PluginLinksFor(directory, settings, m_pluginLinks);
        m_contentMount = new NativeFileSystem(IoPath.Join(directory, ProjectLayout.ContentDir));

        // The plugins' content, linked in before the database scans the mount.
        foreach (PluginContentLink link in m_pluginLinks)
        {
            m_contentMount.Link(link.Path, link.Content, link.ReadOnly);
        }

        m_contentMount.OnWritten = NoteContentWrite;
        m_cookedMount = new NativeFileSystem(IoPath.Join(directory, ProjectLayout.CookedDir));
        SerializerFactory sourceFactory = XmlSerializerFactory();
        SerializerFactory cookedFactory = (stream, mode) => new BinarySerializerContext(stream, mode);

        // The sources' scan reads each envelope's header alone, not the payload after it.
        ContentScanOptions scan = new ContentScanOptions
        {
            HeaderFactory = XmlLeadingSerializerFactory(ContentDatabase.HeaderKeyCount),
            OnScanned = onScanned,

            // One rank: the first keeps it, as with none.
            KeepsIdentity = (held, claiming) => IdentityRank(held) <= IdentityRank(claiming),
        };
        foreach (EnabledPlugin entry in settings.Plugins)
        {
            m_identityOrder.Add(entry.Id);
        }

        m_sourceDatabase = new ContentDatabase(m_contentMount, sourceFactory,
            ProjectLayout.SourceAssetExtension, scan);
        m_cookedDatabase = new ContentDatabase(m_cookedMount, cookedFactory,
            ProjectLayout.CookedAssetExtension);
        m_resourceDatabase = new LayeredContentDatabase(m_cookedDatabase, m_sourceDatabase);
        m_sourcesMount = new NativeFileSystem(IoPath.Join(directory, ProjectLayout.SourcesDir));
        LinkSourceFolders(m_sourcesMount);

        NativeFileSystem root = new NativeFileSystem(directory);
        _ = ExportRootsFile.Load(root, m_exportRoots);
    }

    /// The script languages a new project enables unless it is given others. EMPTY: the Beef's one
    /// entry was AngelScript.
    public static System.Collections.ObjectModel.ReadOnlyCollection<string> NewProjectLanguages { get; } =
        new System.Collections.ObjectModel.ReadOnlyCollection<string>([]);

    /// The plugins every new project enables beside its languages: physics and its Jolt backend,
    /// and audio and its miniaudio backend, so a new game has rigid bodies, colliders and sound as
    /// it had when they were the engine's.
    public static System.Collections.ObjectModel.ReadOnlyCollection<string> NewProjectPlugins { get; } =
        new System.Collections.ObjectModel.ReadOnlyCollection<string>(
            ["physics_jolt", "physics", "audio_miniaudio", "audio"]);

    /// The "Always Export" roots; the export driver seeds from these.
    public ExportRootsSet ExportRoots => m_exportRoots;

    public string Name => m_settings.Name;

    public string Directory => m_directory;

    public ProjectSettings Settings => m_settings;

    /// The authored source database, XML envelopes: what the editor edits.
    public ContentDatabase SourceDb => m_sourceDatabase;

    /// The cooked output database, binary envelopes: what the runtime loads.
    public ContentDatabase CookedDb => m_cookedDatabase;

    /// What the editor's resources read: the cooked products first, and beneath them the sources,
    /// for the authored records the cook never builds (a prefab). It lives with the two databases
    /// it borrows. Nothing falls through until a resource manager gives it its predicate
    /// (LayeredContentDatabase.SetFallthrough), and whoever gives it clears it before that manager
    /// goes.
    public LayeredContentDatabase ResourceDb => m_resourceDatabase;

    /// The Content/ mount the source database reads and writes through: what the Content/ watcher
    /// sweeps.
    public NativeFileSystem ContentMount => m_contentMount;

    /// The script languages among the `linked` plugin parts (the official language plugins, by the
    /// ids their manifests give), one each, ordered by name and appended to `outLanguages`: what
    /// New Project offers. None in a build with no language, which is every build of this engine.
    public static void LinkedScriptLanguages(ReadOnlySpan<PluginPart> linked,
        List<ScriptLanguageChoice> outLanguages)
    {
        ArgumentNullException.ThrowIfNull(outLanguages);
        foreach (PluginPart part in linked)
        {
            PluginManifest manifest = new PluginManifest();
            if (PluginManifest.Read(part.ManifestXml, manifest).IsError)
            {
                continue;
            }

            bool language = false;
            foreach (ProjectSettings.FormerlyBuiltIn former in ProjectSettings.LanguagesBecamePlugins)
            {
                language = language || (former.Id == manifest.Id);
            }

            // A plugin's other parts.
            foreach (ScriptLanguageChoice known in outLanguages)
            {
                language = language && (known.Id != manifest.Id);
            }

            if (!language)
            {
                continue;
            }

            outLanguages.Add(new ScriptLanguageChoice
            {
                Id = manifest.Id,
                Name = (manifest.Name.Length == 0) ? manifest.Id : manifest.Name,
            });
        }

        outLanguages.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
    }

    /// Scaffolds a new project at `directory`, created when absent, its PARENT existing: the
    /// manifest, enabling `plugins` (default NewProjectPlugins: physics, audio and their backends)
    /// and the script `languages` (their plugin ids; default NewProjectLanguages), and the fixed
    /// subdirectories. AlreadyExists when a manifest is there.
    public static Result Create(string directory, string name) =>
        Create(directory, name, NewProjectLanguages);

    public static Result Create(string directory, string name, IReadOnlyList<string> languages) =>
        Create(directory, name, languages, NewProjectPlugins);

    public static Result Create(string directory, string name, IReadOnlyList<string> languages,
        IReadOnlyList<string> plugins)
    {
        ArgumentNullException.ThrowIfNull(languages);
        ArgumentNullException.ThrowIfNull(plugins);
        if (!FileSystem.DirectoryExists(directory) && !FileSystem.CreateDirectory(directory))
        {
            return Result.Fail(ErrorCode.NotFound);
        }

        NativeFileSystem root = new NativeFileSystem(directory);
        if (root.Exists(ProjectLayout.ManifestFile))
        {
            return Result.Fail(ErrorCode.AlreadyExists);
        }

        if (!EnsureDirectories(directory))
        {
            return Result.Fail(ErrorCode.Internal);
        }

        ProjectSettings settings = new ProjectSettings
        {
            Name = name,
        };
        foreach (string plugin in plugins)
        {
            settings.Plugins.Add(new EnabledPlugin { Id = plugin });
        }

        foreach (string language in languages)
        {
            settings.Plugins.Add(new EnabledPlugin { Id = language });
        }

        return ProjectManifest.Save(root, settings);
    }

    /// Opens an existing project: reads the manifest, ensures the fixed subdirectories exist and
    /// mounts and scans both databases. Null when there is no readable manifest; a present but
    /// unreadable one is logged, since the caller's shell may only show a status line.
    /// `onScanned` (borrowed, for the call) hears how many source assets the scan has read, as it
    /// reads them.
    public static EditorProject? Open(string directory, Action<int>? onScanned = null)
    {
        NativeFileSystem root = new NativeFileSystem(directory);
        ProjectSettings settings = new ProjectSettings();
        if (ProjectManifest.Load(root, settings).IsError)
        {
            if (root.Exists(ProjectLayout.ManifestFile))
            {
                GlobalLogger.Log(LogLevel.Error,
                    $"Project: '{directory}/{ProjectLayout.ManifestFile}' exists but failed to parse (an old or corrupt format?); the project was not opened");
            }

            return null;
        }

        // The generated directories may be missing on a fresh checkout, Cooked, Editor and .cache
        // being ignored by version control: recreated so mounts and state saves always have a
        // target.
        if (!EnsureDirectories(directory))
        {
            return null;
        }

        if ((settings.EngineVersion.Length > 0)
            && (settings.EngineVersion != Diligent.Engine.Project.EngineVersion.Version))
        {
            // Informational today; a launcher routing projects to their engine version and driving
            // a migration is planned.
            GlobalLogger.Log(LogLevel.Warning,
                $"Project: last saved by engine {settings.EngineVersion}, this is {Diligent.Engine.Project.EngineVersion.Version}");
        }

        // Read from the manifest here: a copy of the settings carries no count (it is never
        // written).
        uint msaaBeforeLevels = settings.MsaaSamplesBeforeLevels;
        EditorProject project = new EditorProject(directory, settings, onScanned);
        if ((msaaBeforeLevels != 0) && (settings.QualityLevelIds.Count == 0))
        {
            ProjectSeed.UpgradeToQualityLevels(project, msaaBeforeLevels);
        }

        // An older project's files, flat under Sources/ with its code among them, into their
        // groups' folders, code under Code/.
        PlaceFilesAtOpen(project);
        EnableLanguagesInUse(project);
        return project;
    }

    /// A project written before a script language became a plugin keeps the languages its scripts
    /// are written in: each one its script assets use is enabled, and no other. The manifest keeps
    /// it from the next save.
    ///
    /// THE TABLE IT WALKS IS EMPTY in this engine (`ProjectSettings.LanguagesBecamePlugins`), so
    /// this does nothing and cannot. The Beef then scanned every source instance for a
    /// `ScriptClassAsset` and read the language off it; there is no such asset here, and the
    /// greenfield behaviour module has no language field to read. What stays is the question, for
    /// a language plugin a later engine may have: the loop is the whole of it.
    public static void EnableLanguagesInUse(EditorProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        ProjectSettings settings = project.m_settings;
        foreach (ProjectSettings.FormerlyBuiltIn language in ProjectSettings.LanguagesBecamePlugins)
        {
            if (!settings.ReadBefore(language.LeftAt) || (settings.FindPlugin(language.Id) != null))
            {
                continue;
            }

            settings.Plugins.Add(new EnabledPlugin { Id = language.Id });
            GlobalLogger.Log(LogLevel.Information,
                $"Project: enabled the {language.Id} plugin: the project used it");
        }
    }

    /// Why `name` cannot name an asset (empty, a character a file cannot hold, a space at an end, a
    /// dot at its end), appended to `why`; nothing when it can. The one rule for a name a file
    /// takes.
    public static void AssetNameRefusal(string name, StringBuilder why)
    {
        ArgumentNullException.ThrowIfNull(why);
        if (string.IsNullOrEmpty(name))
        {
            _ = why.Append("Enter a name.");
            return;
        }

        foreach (char c in name)
        {
            if (RefusedNameCharacters.Contains(c, StringComparison.Ordinal))
            {
                _ = why.AppendFormat(CultureInfo.InvariantCulture, "A name cannot hold {0}.", c);
                return;
            }
        }

        if ((name[0] == ' ') || (name[^1] == ' ') || (name[^1] == '.'))
        {
            _ = why.Append("A name cannot start or end with a space, or end with a dot.");
        }
    }

    /// The picture the launcher shows a project by: its scene view, captured by the editor (when
    /// the default scene opens without one, when it is saved, on Set as Project Thumbnail) or an
    /// image the user chose, in the project's per machine editor folder (not under version
    /// control).
    public static string ThumbnailPath(string projectDirectory) =>
        IoPath.Join(projectDirectory, ProjectLayout.EditorDir, "launcher-thumbnail.png");

    /// Persists the export roots to &lt;project&gt;/export_roots.xml; the editor calls this after a
    /// right click "Always Export" toggle.
    public Result SaveExportRoots()
    {
        NativeFileSystem root = new NativeFileSystem(m_directory);
        return ExportRootsFile.Save(root, m_exportRoots);
    }

    /// What a write refused as read-only says, appended to `outWhy`: the record is a plugin's
    /// content, read-only in this editor (an official plugin's in an editor distribution).
    public static void ReadOnlyContent(Instance instance, StringBuilder outWhy)
    {
        ArgumentNullException.ThrowIfNull(instance);
        ArgumentNullException.ThrowIfNull(outWhy);
        _ = outWhy.Append(CultureInfo.InvariantCulture,
            $"'{instance.GetPath()}' is a plugin's content, read-only in this editor: nothing was changed");
    }

    /// Renames the asset `id` within its group, its guid kept (everything binds by guid): the
    /// source instance, its cooked product's name, and the default scene's path mirror. True when
    /// it was renamed (or already had the name), else false with why not appended to `why`: no such
    /// asset, a name the rule refuses, one taken in its group, or a failed write.
    public bool RenameAsset(Guid id, string name, StringBuilder why)
    {
        ArgumentNullException.ThrowIfNull(why);
        Instance? instance = m_sourceDatabase.GetInstance(id);
        if (instance == null)
        {
            _ = why.AppendFormat(CultureInfo.InvariantCulture, "no asset with guid {0}", id);
            return false;
        }

        if (instance.Name == name)
        {
            return true;
        }

        int start = why.Length;
        AssetNameRefusal(name, why);
        if (why.Length != start)
        {
            return false;
        }

        if (instance.OwningGroup?.GetInstance(name) != null)
        {
            _ = why.AppendFormat(CultureInfo.InvariantCulture,
                "an asset named '{0}' already exists in '{1}'", name, instance.OwningGroup.GetPath());
            return false;
        }

        string oldPath = instance.GetPath();
        Result renamed = m_sourceDatabase.RenameInstance(id, name);
        if (renamed.IsError)
        {
            if (renamed.Error == ErrorCode.ReadOnly)
            {
                ReadOnlyContent(instance, why);
                return false;
            }

            GlobalLogger.Log(LogLevel.Warning,
                $"Project: the rename of '{oldPath}' failed ({renamed.Error})");
            _ = why.Append("the rename failed (the log says why)");
            return false;
        }

        // Its product keeps step; a product not cooked yet has none.
        _ = m_cookedDatabase.RenameInstance(id, name);

        // The manifest's default scene is the guid; its path the readable mirror. The path's compare
        // covers a manifest with no guid, which then takes it.
        if ((m_settings.DefaultSceneId == id) || (m_settings.DefaultScene == oldPath))
        {
            m_settings.DefaultSceneId = id;
            m_settings.DefaultScene = instance.GetPath();
            _ = SaveSettings();
        }

        return true;
    }

    /// The quality levels the manifest lists, in its order, each named by its asset's path (by its
    /// id when the asset is gone), for the menus that offer them.
    public void QualityLevels(List<ProjectQualityLevel> outLevels)
    {
        ArgumentNullException.ThrowIfNull(outLevels);
        foreach (Guid id in m_settings.QualityLevelIds)
        {
            Instance? instance = m_sourceDatabase.GetInstance(id);
            outLevels.Add(new ProjectQualityLevel
            {
                Id = id,
                Name = (instance == null) ? id.ToString() : instance.GetPath(),
            });
        }
    }

    /// Starts or stops keeping the paths written through the Content/ mount, for the watcher that
    /// must not take the editor's own writes for outside changes. Stopping drops what was kept;
    /// starting begins empty. Any thread.
    public void RecordContentWrites(bool record)
    {
        lock (m_contentWritesLock)
        {
            m_recordContentWrites = record;
            m_contentWrites.Clear();
        }
    }

    /// Moves the paths written since the last take into `outPaths`. Any thread.
    public void TakeContentWrites(List<string> outPaths)
    {
        ArgumentNullException.ThrowIfNull(outPaths);
        lock (m_contentWritesLock)
        {
            outPaths.AddRange(m_contentWrites);
            m_contentWrites.Clear();
        }
    }

    /// Raw import sources, mounted as the build context's sources at cook time.
    public string SourcesRoot() => IoPath.Join(m_directory, ProjectLayout.SourcesDir);

    /// The project's code folder, read through the sources mount as its code group
    /// (LinkSourceFolders).
    public string CodeRoot() => IoPath.Join(m_directory, ProjectLayout.CodeDir);

    /// The file on disk a source path names (an asset's file name): under Code/ when it starts with
    /// Code/, else under Sources/.
    public string SourceFile(string sourceName) => m_sourcesMount.FullPath(sourceName);

    /// The project's sources, its code folder laid in as their code group (LinkSourceFolders):
    /// what an import, a creator or a script page writes and reads a source file through.
    public NativeFileSystem SourcesMount => m_sourcesMount;

    /// Makes a mount of SourcesRoot read the code folder as its code group and each linked
    /// plugin's Sources/ at Plugins/&lt;id&gt;: every mount the sources are read through (the cook,
    /// an export, the tools) is given them.
    public void LinkSourceFolders(NativeFileSystem sources)
    {
        ArgumentNullException.ThrowIfNull(sources);
        sources.Link(SourceGroups.Code, CodeRoot());
        foreach (PluginContentLink link in m_pluginLinks)
        {
            if (link.Sources.Length != 0)
            {
                sources.Link(link.Path, link.Sources, link.ReadOnly);
            }
        }
    }

    /// The enabled plugins' content, linked into the source database as Plugins/&lt;id&gt;.
    public IReadOnlyList<PluginContentLink> PluginLinks => m_pluginLinks;

    /// Counts the changes to the plugin content links: what keeps a copy of them (a sources mount,
    /// the cook's keys) takes them again when it moves.
    public ulong PluginLinksRevision => m_pluginLinksRevision;

    /// Brings the plugin content links in line with the plugins the manifest enables now (one
    /// turned on links its content, one turned off unlinks it), and the source database with them:
    /// the records that came and went, into `outChanges`.
    public void RelinkPluginContent(ContentChanges outChanges)
    {
        ArgumentNullException.ThrowIfNull(outChanges);

        List<PluginContentLink> now = [];
        PluginLinksFor(m_directory, m_settings, now);
        List<string> paths = [];
        foreach (PluginContentLink old in m_pluginLinks)
        {
            if (HoldsLink(now, old))
            {
                continue;
            }

            CollectEnvelopes(old.Path, paths); // the records it showed, gone once it is unlinked
            _ = m_contentMount.Unlink(old.Path);
        }

        foreach (PluginContentLink link in now)
        {
            if (HoldsLink(m_pluginLinks, link))
            {
                continue;
            }

            m_contentMount.Link(link.Path, link.Content, link.ReadOnly);
            CollectEnvelopeFiles(link.Path, paths);
        }

        if ((paths.Count != 0) || (now.Count != m_pluginLinks.Count))
        {
            m_pluginLinksRevision++;
        }

        m_pluginLinks.Clear();
        m_pluginLinks.AddRange(now);
        if (paths.Count == 0)
        {
            return;
        }

        m_sourceDatabase.Refresh(paths, outChanges);
    }

    /// Why plugin `id` may not be enabled in this project (empty when it may): its content would
    /// be linked as Plugins/&lt;id&gt;, and the project has a content group of its own named
    /// Plugins, which must be renamed first (nothing is moved for the user). `packagePath` is a
    /// project package's folder, empty for an official plugin.
    public string PluginEnableRefusal(string id, string packagePath)
    {
        if (!HasOwnPluginContentGroup(m_directory))
        {
            return string.Empty;
        }

        ProjectSettings probe = new ProjectSettings();
        probe.Plugins.Add(new EnabledPlugin { Id = id, Path = packagePath ?? string.Empty });
        List<PluginContentLink> links = [];
        PluginContentLinks.Find(m_directory, probe, DataRoot.FindDataRoot(), links);
        if (links.Count == 0)
        {
            return string.Empty;
        }

        return $"plugin '{id}' has content, which is shown in the group '{ProjectLayout.PluginContentGroup}', and the project has a group of its own named '{ProjectLayout.PluginContentGroup}': rename it first";
    }

    /// Where a record's path ranks for its guid: the project's own first (0), then the plugins in
    /// the manifest's order, then any other plugin's.
    private int IdentityRank(string path)
    {
        if (!SourcePath.AfterFolder(path, ProjectLayout.PluginContentGroup,
            out ReadOnlySpan<char> rest))
        {
            return 0;
        }

        for (int i = 0; i < m_identityOrder.Count; i++)
        {
            if (SourcePath.AfterFolder(rest, m_identityOrder[i], out _))
            {
                return i + 1;
            }
        }

        return m_identityOrder.Count + 1;
    }

    private static bool SameLink(PluginContentLink a, PluginContentLink b) =>
        (a.Path == b.Path) && (a.Content == b.Content) && (a.Sources == b.Sources)
        && (a.ReadOnly == b.ReadOnly);

    private static bool HoldsLink(List<PluginContentLink> links, PluginContentLink link)
    {
        foreach (PluginContentLink other in links)
        {
            if (SameLink(other, link))
            {
                return true;
            }
        }

        return false;
    }

    /// Whether the project's Content/ has a folder of its own named Plugins, where the plugins'
    /// content would be shown.
    private static bool HasOwnPluginContentGroup(string directory) =>
        FileSystem.DirectoryExists(IoPath.Join(directory, ProjectLayout.ContentDir,
            ProjectLayout.PluginContentGroup));

    /// The content links of the plugins `settings` enables, into `outLinks`; none while the
    /// project has its own Plugins group (an older project), which is said once.
    private static void PluginLinksFor(string directory, ProjectSettings settings,
        List<PluginContentLink> outLinks)
    {
        PluginContentLinks.Find(directory, settings, DataRoot.FindDataRoot(), outLinks);
        if (outLinks.Count != 0 && HasOwnPluginContentGroup(directory))
        {
            GlobalLogger.Log(LogLevel.Warning,
                $"Project: the plugins' content is not linked: the project has a content group of its own named '{ProjectLayout.PluginContentGroup}' (rename it to see the plugins' content there)");
            outLinks.Clear();
        }
    }

    /// The envelope paths of the records the database holds under the group at `path`.
    private void CollectEnvelopes(string path, List<string> outPaths)
    {
        Group? group = m_sourceDatabase.RootGroup;
        foreach (string part in path.Split('/'))
        {
            if (group == null)
            {
                break;
            }

            group = group.GetGroup(part);
        }

        if (group != null)
        {
            CollectGroupEnvelopes(group, outPaths);
        }
    }

    private static void CollectGroupEnvelopes(Group group, List<string> outPaths)
    {
        foreach (Instance instance in group.Instances)
        {
            outPaths.Add(instance.EnvelopePath());
        }

        foreach (Group child in group.Groups)
        {
            CollectGroupEnvelopes(child, outPaths);
        }
    }

    /// The envelope files on disk under `folder` of the Content/ mount.
    private void CollectEnvelopeFiles(string folder, List<string> outPaths)
    {
        List<DirEntry> entries = [];
        if (m_contentMount.Enumerate(folder, entries).IsError)
        {
            return;
        }

        string envelopeSuffix = $".{ProjectLayout.SourceAssetExtension}";
        foreach (DirEntry entry in entries)
        {
            string path = $"{folder}/{entry.Name}";
            if (entry.IsDirectory)
            {
                CollectEnvelopeFiles(path, outPaths);
            }
            else if (path.EndsWith(envelopeSuffix, StringComparison.Ordinal))
            {
                outPaths.Add(path);
            }
        }
    }

    /// Per user editor state: the dock layout, the open pages.
    public string EditorStateRoot() => IoPath.Join(m_directory, ProjectLayout.EditorDir);

    /// Play in editor's saves: the `&lt;project&gt;.saves` folder in EditorStateRoot, apart from a
    /// player's (in the user data directory), so testing never touches them. A Game tab's run reads
    /// and writes it; the save tools and the Game menu show and clear it.
    public string PlaySavesFolder() =>
        IoPath.Join(EditorStateRoot(), ProjectLayout.SavesFolderName(Settings.Name));

    /// Thumbnails and cook hashes.
    public string CacheRoot() => IoPath.Join(m_directory, ProjectLayout.CacheDir);

    /// Persists the manifest after the editor changed the settings.
    public Result SaveSettings()
    {
        NativeFileSystem root = new NativeFileSystem(m_directory);
        return ProjectManifest.Save(root, m_settings);
    }

    /// THE ONE DETERMINISTIC RELEASE: the mount's hook. A write landing on a worker must not reach a
    /// project that is going, which is what the hook's own comment is about; the databases and the
    /// mounts themselves are the collector's, as everywhere else in the port.
    public void Dispose()
    {
        if (m_disposed)
        {
            return;
        }

        m_disposed = true;
        m_contentMount.OnWritten = null;
    }

    /// Every instance under `group`, its subgroups' included, appended.
    internal static void CollectInstances(Group group, List<Instance> outInstances)
    {
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(outInstances);
        outInstances.AddRange(group.Instances);
        foreach (Group child in group.Groups)
        {
            CollectInstances(child, outInstances);
        }
    }

    private static bool EnsureDirectories(string directory)
    {
        foreach (string name in Directories)
        {
            string path = IoPath.Join(directory, name);
            if (!FileSystem.DirectoryExists(path) && !FileSystem.CreateDirectory(path))
            {
                return false;
            }
        }

        return true;
    }

    private void NoteContentWrite(string path)
    {
        lock (m_contentWritesLock)
        {
            if (m_recordContentWrites)
            {
                m_contentWrites.Add(path);
            }
        }
    }
}
