using System;
using System.Collections.Generic;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Editor.Core;
using Diligent.GUI;
using Diligent.Runtime.Client;
using System.IO;

namespace Diligent.Editor.App;

// What every asset page shares, so each of the twenty libraries does not write its own: the services
// a page asks of the editor when it is made (its markup, the asset slots' table, the type icons,
// what a preview renders through), filled by the application. A page finds its markup's parts by id
// with Node.FindElement; an object's whole state is a snapshot (its own Serialize, which writes its
// versioned envelope itself), and an edit of it made by code that moves many values at once (a
// preset) one undo step. The editor's grids read components, settings and assets through the
// editor-side FieldPropertySource (the user's rulings, 2026-10-29), each edit a snapshot step.

/// What an asset page asks of the editor when it is made. The page that is given it owns it.
public sealed class AssetPageServices
{
    /// The asset slots'; null: none. Not owned.
    public ResourceRefServices? Refs;

    /// The type icons; null: none. Not owned.
    public EditorIcons? Icons;

    /// What a page's preview renders through (the embedded runtime's host, with its scenes and
    /// renderer, the scene page's too) and its window's GUI, which hosts the preview's viewport;
    /// null: none, a test (the preview then draws nothing). Not owned.
    public IApplicationHost? Host;

    public GuiHost? Gui;

    /// The code editors' languages by id; null: none, a test (code shows uncoloured). Not owned.
    public CodeLanguages? Languages;

    /// A page's markup by its path under the data root; null: none (a test), or it could not be
    /// read.
    public Func<string, Node?>? LoadMarkup { get; set; }

    /// Opens the editor's picker for a request (a source file's Browse). Null: none.
    public System.Action<PickerRequest>? Pick { get; set; }
}

/// Where every page factory gets the services a page is made with: one, owned by the editor's
/// application (or a test) and outliving the factories, each of which keeps a borrowed reference and
/// asks it when it makes a page (the window, the host and the GUI exist by then). One source shared
/// by reference, where each factory once held a delegate of its own (and a library with two
/// factories had one ask the other's).
public sealed class AssetPageServicesSource
{
    private readonly Func<AssetPageServices>? m_make;

    /// None: a page made with no services (a test's registration).
    public AssetPageServicesSource()
    {
    }

    /// Takes `make`, which makes the services a page is given.
    public AssetPageServicesSource(Func<AssetPageServices> make) => m_make = make;

    /// The services a page is made with now; the caller (the page) owns them.
    public AssetPageServices Make() => m_make?.Invoke() ?? new AssetPageServices();
}

public static class ObjectSnapshot
{
    /// `value`'s whole state as bytes, into `outBytes`.
    public static void Take(ISerializable value, List<byte> outBytes)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(outBytes);
        outBytes.Clear();
        Diligent.Core.IO.MemoryStream stream = new Diligent.Core.IO.MemoryStream();
        BinarySerializer ar = new BinarySerializer(stream, SerializeMode.Write);
        value.Serialize(ar);
        outBytes.AddRange(stream.Bytes);
    }

    /// Puts Take's `bytes` back into `value`; false when they did not read.
    public static bool Restore(ISerializable value, ReadOnlySpan<byte> bytes)
    {
        ArgumentNullException.ThrowIfNull(value);
        Diligent.Core.IO.MemoryStream stream = new Diligent.Core.IO.MemoryStream();
        _ = stream.Write(bytes);
        _ = stream.Seek(0, SeekOrigin.Begin);
        BinarySerializer ar = new BinarySerializer(stream, SerializeMode.Read);
        value.Serialize(ar);
        return ar.IsOk;
    }
}

/// An edit over a whole object: its state before and after, put back by undo and redo on the object,
/// found again each time; `applied` runs after each.
public sealed class ObjectSnapshotCommand : EditorCommand
{
    private readonly Func<ISerializable?>? m_target;

    private readonly byte[] m_before;

    private readonly byte[] m_after;

    private readonly string m_typeId;

    private readonly System.Action? m_applied;

    public ObjectSnapshotCommand(Func<ISerializable?> target, ReadOnlySpan<byte> before,
        ReadOnlySpan<byte> after, string typeId, System.Action? applied = null)
    {
        m_target = target;
        m_before = before.ToArray();
        m_after = after.ToArray();
        m_typeId = typeId;
        m_applied = applied;
    }

    public override string TypeId => m_typeId;

    public override bool Execute() => Put(m_after);

    public override void Undo() => _ = Put(m_before);

    private bool Put(ReadOnlySpan<byte> bytes)
    {
        ISerializable? value = m_target?.Invoke();
        if (value == null)
        {
            return false;
        }

        bool ok = ObjectSnapshot.Restore(value, bytes);
        m_applied?.Invoke();
        return ok;
    }
}
