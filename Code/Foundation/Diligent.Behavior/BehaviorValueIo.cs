using System;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Scenes;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Behavior;

/// One format for a behaviour value, read and written two ways.
///
/// The Beef had the same value serialized by `BehaviorPropertyValue.Serialize` for an asset and
/// written by hand into the replication bytes, and the two agreeing was a thing to maintain. They
/// are the same code here: an asset's default and a replicated entry carry the same kinds in the
/// same order, so a value that round trips through one round trips through the other.
public static class BehaviorValueIo
{
    /// For an asset's payload: keyed, so the document is readable and a kind added later reads as
    /// nothing rather than as garbage.
    public static void Serialize(ISerializer ar, ref BehaviorValue value)
    {
        ArgumentNullException.ThrowIfNull(ar);

        byte kind = (byte)value.Kind;
        SerializeValue(ar, "kind", ref kind);
        BehaviorValueKind read = (kind <= (byte)BehaviorValueKind.Asset)
            ? (BehaviorValueKind)kind
            : BehaviorValueKind.None;

        bool flag = value.AsBool();
        long number = value.AsInt();
        float real = value.AsFloat();
        string text = value.AsText();
        Guid asset = value.AsAsset();
        Float4 vector = value.AsFloat4();

        switch (read)
        {
            case BehaviorValueKind.Bool:
                SerializeValue(ar, "bool", ref flag);
                value = BehaviorValue.FromBool(flag);
                break;

            case BehaviorValueKind.Int:
                SerializeValue(ar, "int", ref number);
                value = BehaviorValue.FromInt(number);
                break;

            case BehaviorValueKind.Float:
                SerializeValue(ar, "float", ref real);
                value = BehaviorValue.FromFloat(real);
                break;

            case BehaviorValueKind.Text:
                Serializing.Serialize(ar, "text", ref text);
                value = BehaviorValue.FromText(text);
                break;

            case BehaviorValueKind.Asset:
                SerializeValue(ar, "asset", ref asset);
                value = BehaviorValue.FromAsset(asset);
                break;

            case BehaviorValueKind.Float3:
                SerializeValue(ar, "vector", ref vector);
                value = BehaviorValue.FromFloat3(new Float3(vector.X, vector.Y, vector.Z));
                break;

            case BehaviorValueKind.Float4:
                SerializeValue(ar, "vector", ref vector);
                value = BehaviorValue.FromFloat4(vector);
                break;

            case BehaviorValueKind.Entity:

                // An AUTHORED entity reference is the scene's guid, not a live handle: a handle
                // means nothing in a file, and the engine resolves the guid when it applies the
                // value. It shares the id slot with an asset, as the Beef's one `Id` field did,
                // and KEEPS ITS KIND on the way back: read as an Asset it would be collected as a
                // reference to an asset that does not exist, and written back under `asset`.
                SerializeValue(ar, "entity", ref asset);
                value = BehaviorValue.FromEntityId(asset);
                break;

            default:
                value = BehaviorValue.None;
                break;
        }
    }

    /// For the wire: kind, then the value by its kind, as compactly as the replication format
    /// wants. An entity goes as its scene guid for the same reason an authored one does.
    public static void Write(BinaryWriter writer, BehaviorValue value, Scene? scene)
    {
        ArgumentNullException.ThrowIfNull(writer);

        _ = writer.Write((byte)value.Kind);
        switch (value.Kind)
        {
            case BehaviorValueKind.Bool:
                _ = writer.Write(value.AsBool() ? (byte)1 : (byte)0);
                break;

            case BehaviorValueKind.Int:
                _ = writer.Write(value.AsInt());
                break;

            case BehaviorValueKind.Float:
                _ = writer.Write(value.AsFloat());
                break;

            case BehaviorValueKind.Text:
                _ = writer.WriteString(value.AsText());
                break;

            case BehaviorValueKind.Asset:
                _ = writer.Write(value.AsAsset());
                break;

            case BehaviorValueKind.Float3:
            case BehaviorValueKind.Float4:
                _ = writer.Write(value.AsFloat4());
                break;

            case BehaviorValueKind.Entity:

                // A LIVE value carries the handle, which only the scene can name; an authored one
                // already carries the guid, and travels whether a scene was handed over or not.
                _ = writer.Write(value.AsEntity().IsAssigned && (scene != null)
                    ? scene.GetEntityId(value.AsEntity())
                    : value.AsAsset());
                break;

            default:
                break;
        }
    }

    /// Reads what Write wrote. An entity's guid is resolved in `scene`, which answers an invalid
    /// handle for one it does not have, as a reference to an entity that did not replicate yet.
    public static bool Read(BinaryReader reader, Scene? scene, out BehaviorValue value)
    {
        ArgumentNullException.ThrowIfNull(reader);

        value = BehaviorValue.None;
        if (!reader.Read(out byte kind))
        {
            return false;
        }

        switch ((BehaviorValueKind)kind)
        {
            case BehaviorValueKind.Bool:
                if (!reader.Read(out byte flag))
                {
                    return false;
                }

                value = BehaviorValue.FromBool(flag != 0);
                return true;

            case BehaviorValueKind.Int:
                if (!reader.Read(out long number))
                {
                    return false;
                }

                value = BehaviorValue.FromInt(number);
                return true;

            case BehaviorValueKind.Float:
                if (!reader.Read(out float real))
                {
                    return false;
                }

                value = BehaviorValue.FromFloat(real);
                return true;

            case BehaviorValueKind.Text:
                if (!reader.ReadString(out string text))
                {
                    return false;
                }

                value = BehaviorValue.FromText(text);
                return true;

            case BehaviorValueKind.Asset:
                if (!reader.Read(out Guid asset))
                {
                    return false;
                }

                value = BehaviorValue.FromAsset(asset);
                return true;

            case BehaviorValueKind.Float3:
            case BehaviorValueKind.Float4:
                if (!reader.Read(out Float4 vector))
                {
                    return false;
                }

                value = ((BehaviorValueKind)kind == BehaviorValueKind.Float3)
                    ? BehaviorValue.FromFloat3(new Float3(vector.X, vector.Y, vector.Z))
                    : BehaviorValue.FromFloat4(vector);
                return true;

            case BehaviorValueKind.Entity:
                if (!reader.Read(out Guid id))
                {
                    return false;
                }

                // With a scene, the handle it names; without one, the id itself, so the reference
                // is not lost between a peer that has the scene and one that does not.
                value = (scene != null)
                    ? BehaviorValue.FromEntity(scene.FindEntity(id))
                    : BehaviorValue.FromEntityId(id);
                return true;

            default:
                value = BehaviorValue.None;
                return true;
        }
    }
}
