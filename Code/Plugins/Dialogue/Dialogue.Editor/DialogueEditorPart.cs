using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Runtime.CompilerServices;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Runtime;

namespace Dialogue;

/// Dialogue.Editor: the Editor part of the engine's official dialogue package, which only the
/// editor loads. Load adds the dialogue file's, the cast's and the dialogue assets' pages to the
/// editor's page registry (the file's checking against the plugin's settings), where the editor
/// offers its context and its page services; Unload removes them, closing the pages they made,
/// since those run this part's code.
public sealed class DialogueEditorPart : PluginPart
{
    /// The package's manifest, carried as this part's own resource: see DialoguePipelinePart.
    public const string ManifestResource = "Dialogue.Editor.Plugin.xml";

    private static string? s_manifest;

    /// The page factories' keys while loaded.
    private readonly List<ulong> m_pages = [];

    public override string PluginId => "dialogue";

    public override PluginPartKind Kind => PluginPartKind.Editor;

    public override string ManifestXml => s_manifest ??= ReadManifest();

    public override void Load(PluginContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        EditorContext? editor = context.Find<EditorContext>();
        AssetPageServicesSource? services = context.Find<AssetPageServicesSource>();
        DialogueSettings? settings = context.Settings<DialogueSettings>();
        if ((editor == null) || (services == null) || (settings == null))
        {
            return;
        }

        DialoguePages.Register(editor, services, settings, m_pages);
    }

    public override void Unload(PluginContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        EditorContext? editor = context.Find<EditorContext>();
        if (editor != null)
        {
            foreach (ulong key in m_pages)
            {
                editor.RemovePageFactory(key);
            }
        }

        m_pages.Clear();
    }

    [ModuleInitializer]
    [SuppressMessage("Usage", "CA2255",
        Justification = "A plugin part registers as its assembly loads, which is the only moment a part nothing names runs in; see PluginRegistry.")]
    internal static void Register() => PluginRegistry.Register(new DialogueEditorPart());

    private static string ReadManifest()
    {
        using Stream? stream = typeof(DialogueEditorPart).Assembly
            .GetManifestResourceStream(ManifestResource);
        if (stream == null)
        {
            return string.Empty;
        }

        using StreamReader reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
