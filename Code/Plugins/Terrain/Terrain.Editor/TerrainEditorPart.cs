using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Runtime.CompilerServices;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Runtime;

namespace Terrain;

/// Terrain.Editor: the Editor part of the engine's official terrain package, which only the
/// editor loads. Load adds, where the editor offers its context and page services, the scene
/// view's terrain brushes (sculpt, paint layers, cut holes) and vegetation brushes (paint
/// vegetation, paint props) with their panels, the splatmap thumbnails, and the Terrain and
/// Vegetation Mask pages with their import previews; Unload takes each back, since they run
/// this part's code.
public sealed class TerrainEditorPart : PluginPart
{
    public const string PluginIdentifier = "terrain";

    /// The package's manifest, carried as this part's own resource, as the Engine part's is.
    public const string ManifestResource = "Terrain.Editor.Plugin.xml";

    private static string? s_manifest;

    /// The page factories' keys while loaded; nought while not.
    private ulong m_terrainPage;
    private ulong m_maskPage;
    private bool m_loaded;

    public override string PluginId => PluginIdentifier;

    public override PluginPartKind Kind => PluginPartKind.Editor;

    public override string ManifestXml => s_manifest ??= ReadManifest();

    public override void Load(PluginContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        EditorContext? editor = context.Find<EditorContext>();
        AssetPageServicesSource? services = context.Find<AssetPageServicesSource>();
        if ((editor == null) || (services == null))
        {
            return;
        }

        // Sculpt, paint layers, cut holes; their panels; splatmap thumbnails.
        TerrainEditor.RegisterSceneTools(editor);

        // Paint vegetation, paint props.
        VegetationEditor.RegisterViewportTools();
        VegetationEditor.RegisterToolPanels();
        m_terrainPage = TerrainEditor.Register(editor, services);
        m_maskPage = VegetationEditor.Register(editor, services);
        m_loaded = true;
    }

    public override void Unload(PluginContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        EditorContext? editor = context.Find<EditorContext>();
        if ((editor != null) && m_loaded)
        {
            VegetationEditor.Unregister(editor, m_maskPage);
            TerrainEditor.Unregister(editor, m_terrainPage);
            VegetationEditor.UnregisterToolPanels();
            VegetationEditor.UnregisterViewportTools();
            TerrainEditor.UnregisterSceneTools(editor);
        }

        m_terrainPage = 0;
        m_maskPage = 0;
        m_loaded = false;
    }

    [ModuleInitializer]
    [SuppressMessage("Usage", "CA2255",
        Justification = "A plugin part registers as its assembly loads, which is the only moment a part nothing names runs in; see PluginRegistry.")]
    internal static void Register() => PluginRegistry.Register(new TerrainEditorPart());

    private static string ReadManifest()
    {
        using Stream? stream = typeof(TerrainEditorPart).Assembly
            .GetManifestResourceStream(ManifestResource);
        if (stream == null)
        {
            return string.Empty;
        }

        using StreamReader reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
