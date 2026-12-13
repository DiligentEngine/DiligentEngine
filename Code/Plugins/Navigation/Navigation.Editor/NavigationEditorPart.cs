using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Runtime.CompilerServices;
using Diligent.Editor.Core;
using Diligent.Editor.Mcp;
using Diligent.Editor.Scene;
using Diligent.Runtime;

namespace Navigation;

/// Navigation.Editor: the Editor part of the engine's official navigation package, which only the
/// editor loads. Load adds the Navigation preferences, the zone's gizmo and its inspector's Bake
/// Navigation action and, where the editor serves MCP, the navigation_bake tool on a scene page;
/// Unload takes each back, since they run this part's code (the tool leaves with the plugin's
/// recorded MCP contribution).
public sealed class NavigationEditorPart : PluginPart
{
    public const string PluginIdentifier = "navigation";

    /// The package's manifest, carried as this part's own resource, as the Engine part's is.
    public const string ManifestResource = "Navigation.Editor.Plugin.xml";

    private static string? s_manifest;

    private bool m_loaded;

    public override string PluginId => PluginIdentifier;

    public override PluginPartKind Kind => PluginPartKind.Editor;

    public override string ManifestXml => s_manifest ??= ReadManifest();

    public override void Load(PluginContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        EditorContext? editor = context.Find<EditorContext>();
        if (editor == null)
        {
            return;
        }

        NavigationEditorPreferences.Register(editor);
        GizmoRendererProviders.Register(NavigationEditorTools.AddGizmos);
        NavigationEditorTools.RegisterInspectorExtras();

        McpPluginServices? tools = context.Find<McpPluginServices>();
        tools?.AddTools(target => NavigationEditorTools.RegisterBakeTool(target, editor));
        m_loaded = true;
    }

    public override void Unload(PluginContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (!m_loaded)
        {
            return;
        }

        NavigationEditorTools.RemoveInspectorExtras();
        GizmoRendererProviders.Unregister(NavigationEditorTools.AddGizmos);
        EditorContext? editor = context.Find<EditorContext>();
        if (editor != null)
        {
            NavigationEditorPreferences.Unregister(editor);
        }

        m_loaded = false;
    }

    [ModuleInitializer]
    [SuppressMessage("Usage", "CA2255",
        Justification = "A plugin part registers as its assembly loads, which is the only moment a part nothing names runs in; see PluginRegistry.")]
    internal static void Register() => PluginRegistry.Register(new NavigationEditorPart());

    private static string ReadManifest()
    {
        using Stream? stream = typeof(NavigationEditorPart).Assembly
            .GetManifestResourceStream(ManifestResource);
        if (stream == null)
        {
            return string.Empty;
        }

        using StreamReader reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
