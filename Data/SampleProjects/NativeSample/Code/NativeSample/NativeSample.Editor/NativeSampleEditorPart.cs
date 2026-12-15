using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using Diligent.Content;
using Diligent.Editor.Core;
using Diligent.Runtime;
using NativeSample.Notes;

namespace NativeSample;

/// NativeSample.Editor: the Editor part of the game's plugin package, loaded by the editor alone.
/// Its load adds an editor action, Project > Native Sample Notes, that says how many notes (the
/// Pipeline part's asset type) the open project has; its unload removes it, since the action
/// registry is not one the recording reverses.
public sealed class NativeSampleEditorPart : PluginPart
{
    public const string NotesAction = "nativesample.notes";

    /// The package's manifest, carried as this part's own resource.
    public const string ManifestResource = "NativeSample.Editor.Plugin.xml";

    private static string? s_manifest;

    public override string PluginId => "nativesample";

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

        EditorActionDeclaration action = new EditorActionDeclaration(NotesAction,
            "Native Sample Notes",
            "Say how many notes the project has (NativeSample's own asset type)",
            "Project/Native Sample Notes", 900)
        {
            ReadOnly = true,
            Execute = page => SayNoteCount(editor),
        };
        _ = editor.Actions.Register(action);
    }

    public override void Unload(PluginContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        _ = context.Find<EditorContext>()?.Actions.Unregister(NotesAction);
    }

    [ModuleInitializer]
    [SuppressMessage("Usage", "CA2255",
        Justification = "A plugin part registers as its assembly loads, which is the only moment a part nothing names runs in; see PluginRegistry.")]
    internal static void Register() => PluginRegistry.Register(new NativeSampleEditorPart());

    private static void SayNoteCount(EditorContext editor)
    {
        Group? root = editor.Project?.SourceDb.RootGroup;
        if (root == null)
        {
            return;
        }

        List<Instance> notes = [];
        ProjectNotes.Collect(root, notes);
        string plural = (notes.Count == 1) ? string.Empty : "s";
        editor.Notify(NoticeKind.Info, string.Create(CultureInfo.InvariantCulture,
            $"The project has {notes.Count} note{plural}."));
    }

    private static string ReadManifest()
    {
        using Stream? stream = typeof(NativeSampleEditorPart).Assembly
            .GetManifestResourceStream(ManifestResource);
        if (stream == null)
        {
            return string.Empty;
        }

        using StreamReader reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
