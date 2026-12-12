using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Editor.Core;
using Diligent.GUI;

namespace Diligent.Editor.App;

// What assets carry when they are dragged: a GUI drag payload of type `asset/instance` holding, for
// each asset, its guid, its type's name (what a target takes it by) and its name (for the preview,
// and for a refusal's reason). A slot, a hierarchy or a page asks whether it takes one before the
// drop (Takes), naming why not when it does not; a group takes them all (ReadAll).

/// An asset a drag carries, read back from its payload.
public sealed class AssetDrag
{
    public const string PayloadType = "asset/instance";

    /// A guid's length in its "D" form (00000000-0000-0000-0000-000000000000), as the payload holds
    /// it.
    private const int GuidLength = 36;

    /// The most digits a count or a name's length is read with: enough for any payload, and few
    /// enough that the number cannot overflow an int.
    private const int MaxDigits = 9;

    public Guid Id;

    /// The instance's type name: the asset type's full name, as the content database stores it.
    public string TypeName = string.Empty;

    public string Name = string.Empty;

    public AssetDrag()
    {
    }

    /// The asset `id`, of the type named `typeName`, called `name`: one of a run to drag.
    public AssetDrag(Guid id, string typeName, string name)
    {
        Id = id;
        TypeName = typeName;
        Name = name;
    }

    /// Fills `outPayload` with what dragging the asset carries, as a source fills its request's.
    public static void Payload(Guid id, string typeName, string name, DragPayload outPayload)
    {
        StringBuilder text = new StringBuilder("1\n");
        AppendRecord(text, id, typeName, name);
        Fill(outPayload, text.ToString(), name);
    }

    /// Fills `outPayload` with what dragging `assets` carries (a browser's selection), in order,
    /// labelled by the one or by how many.
    ///
    /// The value is one text rather than a list of strings (three to an asset), as the Beef wrote
    /// it: the count on a line of its own, then a block per asset: its guid (fixed width), its
    /// type's name (a type's name has no line break) and its name's LENGTH IN CHARACTERS, each on a
    /// line of its own, then the name and a line break. The name is the one part that may hold a
    /// line break, so it is measured rather than escaped: it travels as it is, and a reader takes
    /// exactly its length, never looking inside it for where it ends. The Beef counted UTF-8 bytes
    /// where this counts chars, which is the same number for the names a project holds and, either
    /// way, what the writer and the reader here agree on; the payload never leaves the process.
    public static void Payload(ReadOnlySpan<AssetDrag> assets, DragPayload outPayload)
    {
        StringBuilder text = new StringBuilder();
        _ = text.Append(CultureInfo.InvariantCulture, $"{assets.Length}\n");
        foreach (AssetDrag asset in assets)
        {
            AppendRecord(text, asset.Id, asset.TypeName, asset.Name);
        }

        Fill(outPayload, text.ToString(), (assets.Length == 1)
            ? assets[0].Name
            : string.Create(CultureInfo.InvariantCulture, $"{assets.Length} assets"));
    }

    /// Every asset `payload` carries, in order, into `outAssets`: what it held is dropped first.
    /// False, `outAssets` empty, when it carries none, or when any part of the run is not as
    /// Payload writes it.
    public static bool ReadAll(DragPayload payload, List<AssetDrag> outAssets)
    {
        ArgumentNullException.ThrowIfNull(payload);
        ArgumentNullException.ThrowIfNull(outAssets);
        outAssets.Clear();
        if ((payload.Type != PayloadType) || (payload.Value is not string text))
        {
            return false;
        }

        if (Parse(text, outAssets))
        {
            return true;
        }

        outAssets.Clear();
        return false;
    }

    /// The first asset `payload` carries, into `outAsset`; false, `outAsset` untouched, when it
    /// carries none.
    public static bool Read(DragPayload payload, AssetDrag outAsset)
    {
        ArgumentNullException.ThrowIfNull(outAsset);
        List<AssetDrag> all = [];
        if (!ReadAll(payload, all))
        {
            return false;
        }

        outAsset.Set(all[0]);
        return true;
    }

    /// Whether a target of one asset that takes `types` (asset type names, full or short; empty:
    /// any) takes what `payload` carries, its first asset read into `outAsset`; when not, `outWhy`
    /// says so. Several assets are refused with the first still read, so a target refuses them
    /// rather than passing them by as no asset. A type matches by AssetTypeNames.Matches, since an
    /// instance names its type in full and a target most often by its short name.
    public static bool Takes(DragPayload payload, ReadOnlySpan<string> types, AssetDrag outAsset,
        out string outWhy)
    {
        ArgumentNullException.ThrowIfNull(outAsset);
        outWhy = string.Empty;
        List<AssetDrag> all = [];
        if (!ReadAll(payload, all))
        {
            outWhy = "Not an asset";
            return false;
        }

        outAsset.Set(all[0]);
        if (all.Count > 1)
        {
            outWhy = "This takes one asset";
            return false;
        }

        if (types.IsEmpty)
        {
            return true;
        }

        foreach (string type in types)
        {
            if (AssetTypeNames.Matches(outAsset.TypeName, type))
            {
                return true;
            }
        }

        outWhy = string.Create(CultureInfo.InvariantCulture,
            $"{outAsset.Name} is a {AssetTypeNames.Short(outAsset.TypeName)}, not one this takes");
        return false;
    }

    /// One asset's block, as Payload describes it.
    private static void AppendRecord(StringBuilder text, Guid id, string typeName, string name)
    {
        System.Diagnostics.Debug.Assert(!typeName.Contains('\n', StringComparison.Ordinal),
            "a type's name has no line break");
        _ = text.Append(id.ToString("D", CultureInfo.InvariantCulture)).Append('\n');
        _ = text.Append(typeName);
        _ = text.Append(CultureInfo.InvariantCulture, $"\n{name.Length}\n");
        _ = text.Append(name).Append('\n');
    }

    private static void Fill(DragPayload outPayload, string text, string label)
    {
        outPayload.Type = PayloadType;
        outPayload.Value = text;
        outPayload.Label = label;
        outPayload.Allowed = Events.DropEffectsLink | Events.DropEffectsCopy
            | Events.DropEffectsMove;
    }

    /// The run `text` holds, appended to `outAssets`; false at the first part not as Payload writes
    /// it: a count of none, a block short of its guid, type or name, or text past the last block.
    private static bool Parse(string text, List<AssetDrag> outAssets)
    {
        int at = 0;
        if (!ReadNumber(text, ref at, out int count) || (count == 0))
        {
            return false;
        }

        for (int i = 0; i < count; i++)
        {
            if ((text.Length - at <= GuidLength) || (text[at + GuidLength] != '\n')
                || !Guid.TryParse(text.AsSpan(at, GuidLength), out Guid id))
            {
                return false;
            }

            at += GuidLength + 1;
            int typeEnd = text.IndexOf('\n', at);
            if (typeEnd < 0)
            {
                return false;
            }

            string typeName = text[at..typeEnd];
            at = typeEnd + 1;
            if (!ReadNumber(text, ref at, out int nameLength)
                || (text.Length - at <= nameLength) || (text[at + nameLength] != '\n'))
            {
                return false;
            }

            outAssets.Add(new AssetDrag(id, typeName, text.Substring(at, nameLength)));
            at += nameLength + 1;
        }

        return at == text.Length;
    }

    /// The decimal number at `at` in `text`, its line ended by a break, `at` moved past it; false
    /// when there are no digits there, too many, or anything but digits before the break.
    private static bool ReadNumber(string text, ref int at, out int value)
    {
        value = 0;
        int digits = 0;
        while ((at < text.Length) && char.IsAsciiDigit(text[at]))
        {
            if (++digits > MaxDigits)
            {
                return false;
            }

            value = (value * 10) + (text[at] - '0');
            at++;
        }

        if ((digits == 0) || (at >= text.Length) || (text[at] != '\n'))
        {
            return false;
        }

        at++;
        return true;
    }

    /// This, `other`'s copy.
    private void Set(AssetDrag other)
    {
        Id = other.Id;
        TypeName = other.TypeName;
        Name = other.Name;
    }
}
