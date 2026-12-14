using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Runtime.CompilerServices;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Runtime;

namespace Diligent.Editor.Physics;

/// Physics.Editor: the Editor part of the engine's official physics package, which only the editor
/// loads. Load adds the collision shape page with its thumbnails and what physics adds to the scene
/// editor (the collider gizmos, the collision groups and the notes); Unload takes each back, since
/// they run this part's code.
public sealed class PhysicsEditorPart : PluginPart
{
    /// The package's manifest, carried as this part's own resource: see ParticlesEnginePart.
    public const string ManifestResource = "Physics.Editor.Plugin.xml";

    private static string? s_manifest;

    /// The page factory's key while loaded; nought while not.
    private ulong m_page;

    private bool m_loaded;

    public override string PluginId => "physics";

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

        m_page = CollisionShapeEditor.Register(editor, services);
        PhysicsSceneEditor.Register();
        m_loaded = true;
    }

    public override void Unload(PluginContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        EditorContext? editor = context.Find<EditorContext>();
        if ((editor != null) && m_loaded)
        {
            PhysicsSceneEditor.Unregister();
            CollisionShapeEditor.Unregister(editor, m_page);
        }

        m_page = 0;
        m_loaded = false;
    }

    [ModuleInitializer]
    [SuppressMessage("Usage", "CA2255",
        Justification = "A plugin part registers as its assembly loads, which is the only moment a part nothing names runs in; see PluginRegistry.")]
    internal static void Register() => PluginRegistry.Register(new PhysicsEditorPart());

    private static string ReadManifest()
    {
        using Stream? stream = typeof(PhysicsEditorPart).Assembly
            .GetManifestResourceStream(ManifestResource);
        if (stream == null)
        {
            return string.Empty;
        }

        using StreamReader reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
