using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.GUI;
using Diligent.Xml;
using Diligent.Xml.Serialization;
using CoreMath = Diligent.Core.Math;

namespace Diligent.Samples.GUISandbox;

// The Toolkit page's property source: three lamps, an application's own objects, behind a
// selection of one or all of them, with the undo an application keeps (every lamp as it was before
// and after each change, one entry whatever the gesture previewed). Its paths:
//   - name, a read-only id, enabled, type (an enum), intensity, range, shadows (flags), bounces;
//   - position, a Float3; rotation, a Float3 of Euler degrees over a stored Quaternion, the source
//     converting as the editor's Transform row does; cone, a Float2 shown only on spots (changing
//     the type tells the grid its properties changed);
//   - tags, a list of text of at most four; effects, a list of two types (Flicker, Pulse), each a
//     group of its own values;
//   - flicker, a curve of Core's keys: its row a preview, its editor the toolkit's curve view;
//   - falloff, hinted "falloff", which no editor takes.
// Each lamp's defaults are how it started; a revert puts them back. Copying writes a path and what
// is under it with the engine's XmlSerializer, a shape first, so a paste refuses another shape.
// The page's clip writes sampled values into the lamps (SetAnimatedValue) as it is scrubbed, with
// no history: the grid follows.
//
// WHERE THE BEEF HANDED OUT VIEWS, THIS HANDS OUT VALUES: its Variant could point at a lamp's own
// String or key list, so every value the source gave out was `.Copy()`d. A C# string is immutable
// and a curve is handed over as its own array, so the copies are gone and Read returns the value
// itself.

public sealed class LampSource : IPropertySource
{
    public const int Lamps = 3;
    public const int MostTags = 4;

    private readonly Lamp[] m_lamps = new Lamp[Lamps];
    private readonly Lamp[] m_defaults = new Lamp[Lamps];
    private readonly List<int> m_selection = [];
    private readonly List<Original> m_originals = [];
    private readonly List<Entry> m_undo = [];
    private readonly List<Entry> m_redo = [];
    private Action<string>? m_onHistory;

    public LampSource()
    {
        string[] names = ["Lamp A", "Lamp B", "Lamp C"];
        for (int i = 0; i < Lamps; i++)
        {
            m_lamps[i] = new Lamp();
            m_defaults[i] = new Lamp();
            Lamp lamp = m_lamps[i];
            lamp.Name = names[i];
            lamp.Id = 101 + i;
            lamp.Position[0] = i * 2.0;
            lamp.Position[1] = 3.0;
            lamp.Tags.Add("indoor");

            // A flicker over a second: bright, a dip, a recovery, a smaller dip.
            float[] times = [0.0f, 0.15f, 0.3f, 0.55f, 0.8f, 1.0f];
            float[] values = [1.0f, 0.4f, 0.9f, 0.55f, 1.0f, 0.8f];
            for (int k = 0; k < 6; k++)
            {
                CurveKey key = new CurveKey(
                    times[k], values[k], CurveKeyInterpolation.Cubic)
                {
                    TangentMode = CurveTangentMode.Auto,
                };

                lamp.FlickerCurve.Add(key);
            }

            CoreMath.ApplyCurveTangentModes(CollectionsMarshal.AsSpan(lamp.FlickerCurve));
        }

        // The second differs in intensity, type, a shadow flag, its turn and its effects, so all
        // three show them mixed.
        m_lamps[1].Intensity = 12.5;
        m_lamps[1].Type = 1;
        m_lamps[1].Shadows = 0b011;
        m_lamps[1].Rotation = CoreMath.FromYawPitchRoll(
            CoreMath.DegreesToRadians(30.0f), 0.0f, 0.0f);
        m_lamps[1].Effects.Add(Pulse());
        m_lamps[2].Enabled = false;

        // How each started is its default.
        for (int i = 0; i < Lamps; i++)
        {
            m_defaults[i].Set(m_lamps[i]);
        }

        SetSelection(0);
    }

    public bool CanUndo => m_undo.Count != 0;

    public bool CanRedo => m_redo.Count != 0;

    // === IPropertySource ===

    public override int ObjectCount => m_selection.Count;

    private Lamp Lead => m_lamps[(m_selection.Count == 0) ? 0 : m_selection[0]];

    private bool AllSpots
    {
        get
        {
            foreach (int lamp in m_selection)
            {
                if (m_lamps[lamp].Type != 1)
                {
                    return false;
                }
            }

            return m_selection.Count != 0;
        }
    }

    /// Edits lamp `lamp`, or all of them with Lamps.
    public void SetSelection(int lamp)
    {
        m_selection.Clear();
        for (int i = 0; i < Lamps; i++)
        {
            if ((lamp >= Lamps) || (lamp == i))
            {
                m_selection.Add(i);
            }
        }

        NotifyPropertiesChanged();
    }

    public void Undo() => Step(m_undo, m_redo, true);

    public void Redo() => Step(m_redo, m_undo, false);

    /// A value the page's clip plays into lamp `lamp` at `path`: shown, kept in no history.
    public void SetAnimatedValue(int lamp, string path, double value)
    {
        if ((lamp < 0) || (lamp >= Lamps))
        {
            return;
        }

        Write(m_lamps[lamp], path, new Variant(value));
        NotifyValuesChanged();
    }

    /// The lamp named `name` (Lamp A, B or C); Lamps when none is.
    public int FindLamp(ReadOnlySpan<char> name)
    {
        for (int i = 0; i < Lamps; i++)
        {
            if (name.SequenceEqual(m_lamps[i].Name))
            {
                return i;
            }
        }

        return Lamps;
    }

    /// Told when the history changes (to enable Undo and Redo) and what changed, in words.
    public void SetOnHistoryChanged(Action<string>? changed) => m_onHistory = changed;

    public override void GetProperties(ReadOnlySpan<char> parent, List<PropertyInfo> outInfos)
    {
        ArgumentNullException.ThrowIfNull(outInfos);

        string path = parent.ToString();
        if (path == "position")
        {
            Add(outInfos, "x", PropertyKind.Float, "", "X").Step = 0.1;
            Add(outInfos, "y", PropertyKind.Float, "", "Y").Step = 0.1;
            Add(outInfos, "z", PropertyKind.Float, "", "Z").Step = 0.1;
            return;
        }

        if (path == "rotation")
        {
            _ = Add(outInfos, "pitch", PropertyKind.Float, "", "Pitch");
            _ = Add(outInfos, "yaw", PropertyKind.Float, "", "Yaw");
            _ = Add(outInfos, "roll", PropertyKind.Float, "", "Roll");
            return;
        }

        if (path == "cone")
        {
            string[] parts = ["inner", "outer"];
            foreach (string part in parts)
            {
                PropertyInfo angle = Add(
                    outInfos,
                    part,
                    PropertyKind.Float,
                    "",
                    (part == "inner") ? "Inner" : "Outer");
                angle.HasRange = true;
                angle.Min = 1.0;
                angle.Max = 179.0;
            }

            return;
        }

        if (path == "tags")
        {
            int shown = Fewest(true);
            for (int i = 0; i < shown; i++)
            {
                _ = Add(
                    outInfos,
                    i.ToString(CultureInfo.InvariantCulture),
                    PropertyKind.String,
                    "",
                    string.Create(CultureInfo.InvariantCulture, $"Tag {i + 1}"));
            }

            return;
        }

        if (path == "effects")
        {
            int shown = Fewest(false);
            for (int i = 0; i < shown; i++)
            {
                _ = Add(
                    outInfos,
                    i.ToString(CultureInfo.InvariantCulture),
                    PropertyKind.Group,
                    "",
                    (Lead.Effects[i].Type == 0) ? "Flicker" : "Pulse");
            }

            return;
        }

        if (TryEffectIndex(path, out int index))
        {
            if (index >= Lead.Effects.Count)
            {
                return;
            }

            if (Lead.Effects[index].Type == 0)
            {
                Add(outInfos, "speed", PropertyKind.Float, "", "Speed").Step = 0.1;
                Add(outInfos, "amount", PropertyKind.Float, "", "Amount").Step = 0.05;
            }
            else
            {
                Add(outInfos, "period", PropertyKind.Float, "", "Period").Step = 0.1;
            }

            return;
        }

        if (path.Length != 0)
        {
            return;
        }

        Add(outInfos, "name", PropertyKind.String, "", "Name").Description =
            "What the scene calls it";
        PropertyInfo id = Add(outInfos, "id", PropertyKind.Integer, "", "Id");
        id.ReadOnly = true;
        id.Description = "Given by the scene: read only";
        _ = Add(outInfos, "enabled", PropertyKind.Bool, "Light", "Enabled");
        PropertyInfo type = Add(outInfos, "type", PropertyKind.Enum, "Light", "Type");
        type.AddChoice("Point", 0);
        type.AddChoice("Spot", 1);
        type.AddChoice("Area", 2);
        PropertyInfo intensity = Add(
            outInfos, "intensity", PropertyKind.Float, "Light", "Intensity");
        intensity.HasRange = true;
        intensity.Min = 0.0;
        intensity.Max = 100.0;
        intensity.Step = 0.5;
        intensity.Description = "Drag across it to scrub; Escape gives the scrub up";
        Add(outInfos, "range", PropertyKind.Float, "Light", "Range").Step = 0.25;
        PropertyInfo flicker = Add(outInfos, "flicker", PropertyKind.Curve, "Light", "Flicker");
        flicker.HasRange = true;
        flicker.Min = 0.0;
        flicker.Max = 1.5;
        flicker.MaxCount = 8;
        flicker.Description = "Its brightness over a second: click for the curve";
        PropertyInfo cone = Add(outInfos, "cone", PropertyKind.Group, "Light", "Cone");
        cone.Hint = "Float2";
        cone.Visible = AllSpots;
        cone.Description = "Only a spot has one: its inner and outer angles";
        PropertyInfo shadows = Add(outInfos, "shadows", PropertyKind.Flags, "Light", "Shadows");
        shadows.AddChoice("Cast", 1);
        shadows.AddChoice("Receive", 2);
        shadows.AddChoice("Static", 4);
        Add(outInfos, "position", PropertyKind.Group, "Transform", "Position").Hint = "Float3";
        PropertyInfo rotation = Add(
            outInfos, "rotation", PropertyKind.Group, "Transform", "Rotation");
        rotation.Hint = "Float3";
        rotation.Description = "Euler degrees over the lamp's Quaternion";
        PropertyInfo tags = Add(outInfos, "tags", PropertyKind.List, "Lists", "Tags");
        tags.ListOps = (byte)(Toolkit.PropertyListAdd | Toolkit.PropertyListRemove
            | Toolkit.PropertyListMove);
        tags.MaxCount = MostTags;
        tags.Description = "At most four";
        PropertyInfo effects = Add(outInfos, "effects", PropertyKind.List, "Lists", "Effects");
        effects.ListOps = (byte)(Toolkit.PropertyListAdd | Toolkit.PropertyListRemove
            | Toolkit.PropertyListMove);
        effects.ElementTypes.Add("Flicker");
        effects.ElementTypes.Add("Pulse");
        Add(outInfos, "bounces", PropertyKind.Integer, "Advanced", "Bounces").Description =
            "An integer: no range, snapped to whole numbers";
        PropertyInfo falloff = Add(outInfos, "falloff", PropertyKind.Group, "Advanced", "Falloff");

        // A hint no editor takes: the row says so.
        falloff.Hint = "falloff";
        falloff.Description = "A hint no editor takes";
    }

    public override Variant GetValue(ReadOnlySpan<char> path, int objectIndex) =>
        (objectIndex < m_selection.Count)
            ? ValueOf(m_lamps[m_selection[objectIndex]], path.ToString())
            : default;

    public override void BeginEdit(ReadOnlySpan<char> path)
    {
        Original original = new Original
        {
            Path = path.ToString(),
        };

        foreach (int lamp in m_selection)
        {
            original.Values.Add(Read(m_lamps[lamp], original.Path));
        }

        m_originals.Add(original);
    }

    public override void PreviewEdit(ReadOnlySpan<char> path, PropertyWrite write)
    {
        string at = path.ToString();
        foreach (int lamp in m_selection)
        {
            Write(
                m_lamps[lamp],
                at,
                Toolkit.ApplyPropertyWrite(Read(m_lamps[lamp], at), write));
        }

        Changed(at);
    }

    public override void CommitEdit(ReadOnlySpan<char> path, PropertyWrite write)
    {
        string at = path.ToString();
        Original? original = FindOriginal(at);
        if (original != null)
        {
            // The originals back first.
            for (int i = 0; (i < m_selection.Count) && (i < original.Values.Count); i++)
            {
                Write(m_lamps[m_selection[i]], at, original.Values[i]);
            }
        }

        DropOriginal(at);
        Change(
            string.Create(CultureInfo.InvariantCulture, $"Set {at}"),
            at,
            (lamp, index) => Write(lamp, at, Toolkit.ApplyPropertyWrite(Read(lamp, at), write)));
    }

    public override void CancelEdit(ReadOnlySpan<char> path)
    {
        string at = path.ToString();
        Original? original = FindOriginal(at);
        if (original != null)
        {
            for (int i = 0; (i < m_selection.Count) && (i < original.Values.Count); i++)
            {
                Write(m_lamps[m_selection[i]], at, original.Values[i]);
            }
        }

        DropOriginal(at);
        Changed(at);
    }

    public override bool EditList(ReadOnlySpan<char> path, ListEdit edit)
    {
        ArgumentNullException.ThrowIfNull(edit);

        string at = path.ToString();
        bool tags = at == "tags";
        if (!tags && (at != "effects"))
        {
            return false;
        }

        bool changed = false;
        string words = edit.Kind switch
        {
            ListEdit.ListOp.Insert => string.Create(
                CultureInfo.InvariantCulture, $"Added to {at}"),
            ListEdit.ListOp.Remove => string.Create(
                CultureInfo.InvariantCulture, $"Removed from {at}"),
            _ => string.Create(CultureInfo.InvariantCulture, $"Moved in {at}"),
        };

        // The rows change: read again.
        Change(words, "type", (lamp, index) =>
        {
            changed = tags
                ? EditTags(lamp.Tags, edit) || changed
                : EditEffects(lamp.Effects, edit) || changed;
        });

        if (!changed)
        {
            DropLast();
        }

        return changed;
    }

    public override Variant GetDefault(ReadOnlySpan<char> path, int objectIndex)
    {
        // The scene's id is no default.
        if ((objectIndex >= m_selection.Count) || path.SequenceEqual("id"))
        {
            return default;
        }

        return ValueOf(m_defaults[m_selection[objectIndex]], path.ToString());
    }

    public override bool Revert(ReadOnlySpan<char> path)
    {
        string at = path.ToString();
        bool changed = false;
        Change(
            string.Create(CultureInfo.InvariantCulture, $"Reverted {at}"),
            "type",
            (lamp, index) =>
            {
                Lamp before = new Lamp();
                before.Set(lamp);
                PutUnder(lamp, m_defaults[index], at);
                changed = changed || !Same(before, lamp);
            });

        if (!changed)
        {
            DropLast();
        }

        return changed;
    }

    public override string GetRevertText(ReadOnlySpan<char> path) => "Revert to how it started";

    /// `path` and what is under it, the first lamp's, written with the engine's XmlSerializer: its
    /// shape, a list's count and its effects' types, then each value under its path from here.
    public override string CopyValue(ReadOnlySpan<char> path)
    {
        string at = path.ToString();
        if ((m_selection.Count == 0) || (at == "falloff"))
        {
            return string.Empty;
        }

        // Written from a copy: writing reads it alone, and the floats' helper takes one to write
        // to.
        Lamp lamp = new Lamp();
        lamp.Set(Lead);
        XmlSerializer ar = new XmlSerializer();
        string shape = ShapeOf(at);
        Serializing.Serialize(ar, "shape", ref shape);
        if ((at == "tags") || (at == "effects"))
        {
            long count = (at == "tags") ? lamp.Tags.Count : lamp.Effects.Count;
            Serializing.SerializeValue(ar, "count", ref count);
            if (at == "effects")
            {
                for (int i = 0; i < (int)count; i++)
                {
                    long type = lamp.Effects[i].Type;
                    Serializing.SerializeValue(
                        ar,
                        string.Create(CultureInfo.InvariantCulture, $"{i}.type"),
                        ref type);
                }
            }
        }

        List<string> leaves = [];
        LeavesOf(lamp, at, leaves);
        if ((shape == "Float2") || (shape == "Float3"))
        {
            SerializeFloats(ar, lamp, leaves, shape == "Float3");
        }
        else
        {
            foreach (string leaf in leaves)
            {
                SerializeLeaf(ar, Relative(at, leaf), lamp, leaf);
            }
        }

        return ar.IsOk ? ar.GetOutput() : string.Empty;
    }

    public override bool PasteValue(ReadOnlySpan<char> path, ReadOnlySpan<char> text,
        out string reason)
    {
        reason = string.Empty;
        string at = path.ToString();
        XmlDocument doc = new XmlDocument();
        string shape = string.Empty;
        if (doc.Parse(text.ToString()) == XmlResult.Ok)
        {
            XmlSerializer probe = new XmlSerializer(doc);
            Serializing.Serialize(probe, "shape", ref shape);
        }

        if (shape.Length == 0)
        {
            reason = "The clipboard holds no copied property";
            return false;
        }

        if (at == "id")
        {
            reason = "The id is read only";
            return false;
        }

        string expected = ShapeOf(at);
        if (shape != expected)
        {
            reason = string.Create(
                CultureInfo.InvariantCulture, $"A {shape} does not paste onto {expected}");
            return false;
        }

        // Read into a copy of the first lamp, then give every selected lamp the same.
        XmlSerializer ar = new XmlSerializer(doc);
        Serializing.Serialize(ar, "shape", ref shape);
        Lamp pasted = new Lamp();
        pasted.Set(Lead);
        if ((at == "tags") || (at == "effects"))
        {
            long count = 0;
            Serializing.SerializeValue(ar, "count", ref count);
            count = System.Math.Clamp(count, 0, (at == "tags") ? MostTags : 64);
            if (at == "tags")
            {
                pasted.Tags.Clear();
                for (int i = 0; i < (int)count; i++)
                {
                    pasted.Tags.Add(string.Empty);
                }
            }
            else
            {
                pasted.Effects.Clear();
                for (int i = 0; i < (int)count; i++)
                {
                    long type = 0;
                    Serializing.SerializeValue(
                        ar,
                        string.Create(CultureInfo.InvariantCulture, $"{i}.type"),
                        ref type);
                    pasted.Effects.Add((type == 1) ? Pulse() : Flicker());
                }
            }
        }

        List<string> leaves = [];
        LeavesOf(pasted, at, leaves);
        if ((shape == "Float2") || (shape == "Float3"))
        {
            SerializeFloats(ar, pasted, leaves, shape == "Float3");
        }
        else
        {
            foreach (string leaf in leaves)
            {
                SerializeLeaf(ar, Relative(at, leaf), pasted, leaf);
            }
        }

        if (!ar.IsOk)
        {
            reason = "The copied values do not fit";
            return false;
        }

        Change(
            string.Create(CultureInfo.InvariantCulture, $"Pasted {at}"),
            "type",
            (lamp, index) => PutUnder(lamp, pasted, at));
        return true;
    }

    // === Lamps ===

    private static Effect Flicker() => new Effect(0, 4.0, 0.25, 1.0);

    private static Effect Pulse() => new Effect(1, 1.0, 0.5, 2.0);

    private static PropertyInfo Add(List<PropertyInfo> outInfos, string name, PropertyKind kind,
        string category, string shown)
    {
        PropertyInfo info = new PropertyInfo
        {
            Name = name,
            DisplayName = shown,
            Kind = kind,
            Category = category,
        };

        outInfos.Add(info);
        return info;
    }

    // "effects.2" -> 2.
    private static bool TryEffectIndex(string path, out int index) =>
        ElementOf(path, "effects", out index, out string field) && (field.Length == 0);

    // "tags.1" -> 1; "effects.0.speed" -> 0 and "speed".
    private static bool ElementOf(string path, string list, out int index, out string field)
    {
        index = 0;
        field = string.Empty;
        if ((path.Length <= (list.Length + 1))
            || !path.AsSpan(0, list.Length).SequenceEqual(list)
            || (path[list.Length] != '.'))
        {
            return false;
        }

        string rest = path[(list.Length + 1)..];
        int dot = rest.IndexOf('.', StringComparison.Ordinal);
        if (dot >= 0)
        {
            field = rest[(dot + 1)..];
            rest = rest[..dot];
        }

        if (!long.TryParse(rest, CultureInfo.InvariantCulture, out long parsed) || (parsed < 0))
        {
            return false;
        }

        index = (int)parsed;
        return true;
    }

    // A value as the grid reads it: a list's is its count.
    private static Variant ValueOf(Lamp lamp, string path)
    {
        if (path == "tags")
        {
            return new Variant((long)lamp.Tags.Count);
        }

        if (path == "effects")
        {
            return new Variant((long)lamp.Effects.Count);
        }

        return Read(lamp, path);
    }

    private static Variant Read(Lamp lamp, string path)
    {
        switch (path)
        {
            case "name": return new Variant(lamp.Name);
            case "id": return new Variant(lamp.Id);
            case "enabled": return new Variant(lamp.Enabled);
            case "type": return new Variant(lamp.Type);
            case "intensity": return new Variant(lamp.Intensity);
            case "range": return new Variant(lamp.Range);
            case "cone.inner": return new Variant(lamp.Cone[0]);
            case "cone.outer": return new Variant(lamp.Cone[1]);
            case "shadows": return new Variant(lamp.Shadows);
            case "bounces": return new Variant(lamp.Bounces);
            case "flicker": return Variant.FromCurve([.. lamp.FlickerCurve]);
            case "position.x": return new Variant(lamp.Position[0]);
            case "position.y": return new Variant(lamp.Position[1]);
            case "position.z": return new Variant(lamp.Position[2]);
            case "rotation.pitch": return new Variant((double)EulerDegrees(lamp.Rotation).X);
            case "rotation.yaw": return new Variant((double)EulerDegrees(lamp.Rotation).Y);
            case "rotation.roll": return new Variant((double)EulerDegrees(lamp.Rotation).Z);
            default: break;
        }

        if (ElementOf(path, "tags", out int index, out string field))
        {
            return ((index < lamp.Tags.Count) && (field.Length == 0))
                ? new Variant(lamp.Tags[index])
                : default;
        }

        if (ElementOf(path, "effects", out index, out field) && (index < lamp.Effects.Count))
        {
            Effect effect = lamp.Effects[index];
            if ((field == "speed") && (effect.Type == 0))
            {
                return new Variant(effect.Speed);
            }

            if ((field == "amount") && (effect.Type == 0))
            {
                return new Variant(effect.Amount);
            }

            if ((field == "period") && (effect.Type == 1))
            {
                return new Variant(effect.Period);
            }
        }

        return default;
    }

    private static void Write(Lamp lamp, string path, Variant value)
    {
        if (value.IsEmpty)
        {
            return;
        }

        switch (path)
        {
            case "name":
                lamp.Name = value.AsString;
                return;
            case "enabled":
                lamp.Enabled = value.AsBool;
                return;
            case "type":
                lamp.Type = value.AsInt;
                return;
            case "intensity":
                lamp.Intensity = value.AsFloat;
                return;
            case "range":
                lamp.Range = value.AsFloat;
                return;
            case "cone.inner":
                lamp.Cone[0] = value.AsFloat;
                return;
            case "cone.outer":
                lamp.Cone[1] = value.AsFloat;
                return;
            case "shadows":
                lamp.Shadows = value.AsInt;
                return;
            case "bounces":
                lamp.Bounces = value.AsInt;
                return;
            case "flicker":
                if (value.Kind == VariantType.Curve)
                {
                    lamp.FlickerCurve.Clear();
                    foreach (CurveKey key in value.AsCurve)
                    {
                        lamp.FlickerCurve.Add(key);
                    }
                }

                return;
            case "position.x":
                lamp.Position[0] = value.AsFloat;
                return;
            case "position.y":
                lamp.Position[1] = value.AsFloat;
                return;
            case "position.z":
                lamp.Position[2] = value.AsFloat;
                return;
            case "rotation.pitch":
            case "rotation.yaw":
            case "rotation.roll":
            {
                // One angle set, the other two kept as they read now, as the editor's Transform
                // row does.
                Float3 euler = EulerDegrees(lamp.Rotation);
                float degrees = (float)value.AsFloat;
                if (path == "rotation.pitch")
                {
                    euler.X = degrees;
                }
                else if (path == "rotation.yaw")
                {
                    euler.Y = degrees;
                }
                else
                {
                    euler.Z = degrees;
                }

                lamp.Rotation = CoreMath.FromYawPitchRoll(
                    CoreMath.DegreesToRadians(euler.Y),
                    CoreMath.DegreesToRadians(euler.X),
                    CoreMath.DegreesToRadians(euler.Z));
                return;
            }

            default:
                break;
        }

        if (ElementOf(path, "tags", out int index, out string field))
        {
            if ((index < lamp.Tags.Count) && (field.Length == 0))
            {
                lamp.Tags[index] = value.AsString;
            }

            return;
        }

        if (ElementOf(path, "effects", out index, out field) && (index < lamp.Effects.Count))
        {
            // The Beef took the address of the element; a C# list hands back a copy, so the effect
            // is read, changed and written back.
            Effect effect = lamp.Effects[index];
            if (field == "speed")
            {
                effect.Speed = value.AsFloat;
            }
            else if (field == "amount")
            {
                effect.Amount = value.AsFloat;
            }
            else if (field == "period")
            {
                effect.Period = value.AsFloat;
            }

            lamp.Effects[index] = effect;
        }
    }

    private static Float3 EulerDegrees(Quaternion q)
    {
        CoreMath.ToYawPitchRoll(q, out float yaw, out float pitch, out float roll);
        return new Float3(
            CoreMath.RadiansToDegrees(pitch),
            CoreMath.RadiansToDegrees(yaw),
            CoreMath.RadiansToDegrees(roll));
    }

    // An insert, a removal or a move of a lamp's tags; whether it changed them.
    private static bool EditTags(List<string> list, ListEdit edit)
    {
        switch (edit.Kind)
        {
            case ListEdit.ListOp.Insert:
                if (list.Count < MostTags)
                {
                    list.Insert(System.Math.Clamp(edit.Index, 0, list.Count), "new");
                    return true;
                }

                break;
            case ListEdit.ListOp.Remove:
                if ((edit.Index >= 0) && (edit.Index < list.Count))
                {
                    list.RemoveAt(edit.Index);
                    return true;
                }

                break;
            default:
                if ((edit.Index >= 0) && (edit.Index < list.Count) && (edit.To >= 0)
                    && (edit.To < list.Count) && (edit.Index != edit.To))
                {
                    string moved = list[edit.Index];
                    list.RemoveAt(edit.Index);
                    list.Insert(edit.To, moved);
                    return true;
                }

                break;
        }

        return false;
    }

    // An insert (of the element type the edit names), a removal or a move of a lamp's effects.
    private static bool EditEffects(List<Effect> list, ListEdit edit)
    {
        switch (edit.Kind)
        {
            case ListEdit.ListOp.Insert:
                list.Insert(
                    System.Math.Clamp(edit.Index, 0, list.Count),
                    (edit.ElementType == "Pulse") ? Pulse() : Flicker());
                return true;
            case ListEdit.ListOp.Remove:
                if ((edit.Index >= 0) && (edit.Index < list.Count))
                {
                    list.RemoveAt(edit.Index);
                    return true;
                }

                break;
            default:
                if ((edit.Index >= 0) && (edit.Index < list.Count) && (edit.To >= 0)
                    && (edit.To < list.Count) && (edit.Index != edit.To))
                {
                    Effect moved = list[edit.Index];
                    list.RemoveAt(edit.Index);
                    list.Insert(edit.To, moved);
                    return true;
                }

                break;
        }

        return false;
    }

    private static bool Same(Lamp a, Lamp b)
    {
        if (!string.Equals(a.Name, b.Name, StringComparison.Ordinal) || (a.Enabled != b.Enabled)
            || (a.Type != b.Type) || (a.Intensity != b.Intensity) || (a.Range != b.Range)
            || (a.Cone[0] != b.Cone[0]) || (a.Cone[1] != b.Cone[1]) || (a.Shadows != b.Shadows)
            || (a.Bounces != b.Bounces) || (a.Tags.Count != b.Tags.Count)
            || (a.Effects.Count != b.Effects.Count)
            || (Variant.FromCurve([.. a.FlickerCurve])
                .Compare(Variant.FromCurve([.. b.FlickerCurve])) != 0))
        {
            return false;
        }

        for (int i = 0; i < 3; i++)
        {
            if (a.Position[i] != b.Position[i])
            {
                return false;
            }
        }

        if ((a.Rotation.X != b.Rotation.X) || (a.Rotation.Y != b.Rotation.Y)
            || (a.Rotation.Z != b.Rotation.Z) || (a.Rotation.W != b.Rotation.W))
        {
            return false;
        }

        for (int i = 0; i < a.Tags.Count; i++)
        {
            if (!string.Equals(a.Tags[i], b.Tags[i], StringComparison.Ordinal))
            {
                return false;
            }
        }

        for (int i = 0; i < a.Effects.Count; i++)
        {
            Effect x = a.Effects[i];
            Effect y = b.Effects[i];
            if ((x.Type != y.Type) || (x.Speed != y.Speed) || (x.Amount != y.Amount)
                || (x.Period != y.Period))
            {
                return false;
            }
        }

        return true;
    }

    // `leaf`'s path from `path` ("value" for `path` itself).
    private static string Relative(string path, string leaf) =>
        (leaf.Length == path.Length) ? "value" : leaf[(path.Length + 1)..];

    // A Float2 or a Float3 either way as Core's own value (its x, y, z), its parts taken in order,
    // so one pastes onto another whatever its parts are called (a position onto a rotation's Euler
    // degrees).
    private static void SerializeFloats(XmlSerializer ar, Lamp lamp, List<string> leaves,
        bool three)
    {
        float Part(int i) => (i < leaves.Count) ? (float)Read(lamp, leaves[i]).AsFloat : 0.0f;

        void Put(int i, float value)
        {
            if (i < leaves.Count)
            {
                Write(lamp, leaves[i], new Variant((double)value));
            }
        }

        if (three)
        {
            Float3 value = new Float3(Part(0), Part(1), Part(2));
            Serializing.SerializeValue(ar, "value", ref value);
            if (ar.Mode == SerializeMode.Read)
            {
                Put(0, value.X);
                Put(1, value.Y);
                Put(2, value.Z);
            }
        }
        else
        {
            Float2 value = new Float2(Part(0), Part(1));
            Serializing.SerializeValue(ar, "value", ref value);
            if (ar.Mode == SerializeMode.Read)
            {
                Put(0, value.X);
                Put(1, value.Y);
            }
        }
    }

    // The lamp's value at `leaf` either way under `key`, in the type it has (a read keeps the
    // value's type and writes it into the lamp).
    private static void SerializeLeaf(XmlSerializer ar, string key, Lamp lamp, string leaf)
    {
        Variant value = Read(lamp, leaf);
        bool reading = ar.Mode == SerializeMode.Read;
        switch (value.Kind)
        {
            case VariantType.Bool:
            {
                bool flag = value.AsBool;
                Serializing.SerializeValue(ar, key, ref flag);
                if (reading)
                {
                    Write(lamp, leaf, new Variant(flag));
                }

                return;
            }

            case VariantType.Int:
            {
                long integer = value.AsInt;
                Serializing.SerializeValue(ar, key, ref integer);
                if (reading)
                {
                    Write(lamp, leaf, new Variant(integer));
                }

                return;
            }

            case VariantType.Float:
            {
                double number = value.AsFloat;
                Serializing.SerializeValue(ar, key, ref number);
                if (reading)
                {
                    Write(lamp, leaf, new Variant(number));
                }

                return;
            }

            case VariantType.String:
            {
                string text = value.AsString;
                Serializing.Serialize(ar, key, ref text);
                if (reading)
                {
                    Write(lamp, leaf, new Variant(text));
                }

                return;
            }

            case VariantType.Curve:
            {
                // Its count, then each key's fields, under the key's own object.
                List<CurveKey> keys = [.. value.AsCurve];
                ar.Key(key);
                ar.BeginObject();
                long count = keys.Count;
                Serializing.SerializeValue(ar, "count", ref count);
                count = System.Math.Clamp(count, 0, 64);
                while (keys.Count < count)
                {
                    keys.Add(new CurveKey());
                }

                while (keys.Count > count)
                {
                    keys.RemoveAt(keys.Count - 1);
                }

                for (int i = 0; i < keys.Count; i++)
                {
                    ar.Key(string.Create(CultureInfo.InvariantCulture, $"k{i}"));
                    ar.BeginObject();
                    CurveKey k = keys[i];
                    Serializing.SerializeValue(ar, "time", ref k.Time);
                    Serializing.SerializeValue(ar, "value", ref k.Value);
                    Serializing.SerializeValue(ar, "tangentIn", ref k.TangentIn);
                    Serializing.SerializeValue(ar, "tangentOut", ref k.TangentOut);
                    long interpolation = (long)k.Interpolation;
                    long mode = (long)k.TangentMode;
                    Serializing.SerializeValue(ar, "interpolation", ref interpolation);
                    Serializing.SerializeValue(ar, "tangentMode", ref mode);
                    k.Interpolation = (CurveKeyInterpolation)interpolation;
                    k.TangentMode = (CurveTangentMode)mode;
                    keys[i] = k;
                    ar.EndObject();
                }

                ar.EndObject();
                if (reading)
                {
                    Write(lamp, leaf, Variant.FromCurve([.. keys]));
                }

                return;
            }

            default:
                return;
        }
    }

    // The fewest tags (or effects) any selected lamp has: the elements shown.
    private int Fewest(bool tags)
    {
        int count = int.MaxValue;
        foreach (int lamp in m_selection)
        {
            count = System.Math.Min(
                count, tags ? m_lamps[lamp].Tags.Count : m_lamps[lamp].Effects.Count);
        }

        return (m_selection.Count == 0) ? 0 : count;
    }

    // The value paths under `path` in `lamp` (itself when it is one).
    private void LeavesOf(Lamp lamp, string path, List<string> outLeaves)
    {
        if (path == "tags")
        {
            for (int i = 0; i < lamp.Tags.Count; i++)
            {
                outLeaves.Add(string.Create(CultureInfo.InvariantCulture, $"tags.{i}"));
            }

            return;
        }

        if (path == "effects")
        {
            for (int i = 0; i < lamp.Effects.Count; i++)
            {
                LeavesOf(
                    lamp, string.Create(CultureInfo.InvariantCulture, $"effects.{i}"), outLeaves);
            }

            return;
        }

        if (TryEffectIndex(path, out int index))
        {
            if (index >= lamp.Effects.Count)
            {
                return;
            }

            if (lamp.Effects[index].Type == 0)
            {
                outLeaves.Add(string.Create(CultureInfo.InvariantCulture, $"{path}.speed"));
                outLeaves.Add(string.Create(CultureInfo.InvariantCulture, $"{path}.amount"));
            }
            else
            {
                outLeaves.Add(string.Create(CultureInfo.InvariantCulture, $"{path}.period"));
            }

            return;
        }

        List<PropertyInfo> children = [];
        GetProperties(path, children);
        if (children.Count == 0)
        {
            outLeaves.Add(path);
            return;
        }

        foreach (PropertyInfo child in children)
        {
            LeavesOf(lamp, Toolkit.JoinPropertyPath(path, child.Name), outLeaves);
        }
    }

    // `from`'s values put into `lamp` at `path` and under it; a list whole.
    private void PutUnder(Lamp lamp, Lamp from, string path)
    {
        if (path == "tags")
        {
            lamp.SetTags(from.Tags);
            return;
        }

        if (path == "effects")
        {
            lamp.Effects.Clear();
            lamp.Effects.AddRange(from.Effects);
            return;
        }

        List<string> leaves = [];
        LeavesOf(from, path, leaves);
        foreach (string leaf in leaves)
        {
            if (leaf != "id")
            {
                Write(lamp, leaf, Read(from, leaf));
            }
        }
    }

    // What a copy of `path` is, so a paste refuses another shape: a group's hint, a list's name, an
    // effect's type, else a value's kind.
    private string ShapeOf(string path)
    {
        if ((path == "position") || (path == "rotation"))
        {
            return "Float3";
        }

        if (path == "cone")
        {
            return "Float2";
        }

        if ((path == "tags") || (path == "effects"))
        {
            return string.Create(CultureInfo.InvariantCulture, $"list of {path}");
        }

        if (TryEffectIndex(path, out int index))
        {
            return ((index < Lead.Effects.Count) && (Lead.Effects[index].Type == 1))
                ? "Pulse"
                : "Flicker";
        }

        return Read(Lead, path).Kind switch
        {
            VariantType.Bool => "bool",
            VariantType.Int => "integer",
            VariantType.Float => "number",
            VariantType.String => "text",
            VariantType.Curve => "curve",
            _ => "value",
        };
    }

    // The selected lamps changed by `change` (given each lamp and its index), kept as one entry of
    // the history.
    private void Change(string words, string path, Action<Lamp, int> change)
    {
        Entry entry = new Entry
        {
            Words = words,
        };

        foreach (Lamp lamp in m_lamps)
        {
            entry.Before.Add(lamp.Clone());
        }

        foreach (int lamp in m_selection)
        {
            change(m_lamps[lamp], lamp);
        }

        foreach (Lamp lamp in m_lamps)
        {
            entry.After.Add(lamp.Clone());
        }

        m_undo.Add(entry);
        m_redo.Clear();
        Changed(path);
        m_onHistory?.Invoke(words);
    }

    // The last entry changed nothing: it goes.
    private void DropLast()
    {
        if (m_undo.Count != 0)
        {
            m_undo.RemoveAt(m_undo.Count - 1);
        }

        m_onHistory?.Invoke("Nothing changed");
    }

    // A type's change shows or hides the cone, and a list's change its rows: the properties
    // changed, not only values.
    private void Changed(string path)
    {
        if (path == "type")
        {
            NotifyPropertiesChanged();
        }
        else
        {
            NotifyValuesChanged();
        }
    }

    private Original? FindOriginal(string path)
    {
        foreach (Original original in m_originals)
        {
            if (original.Path == path)
            {
                return original;
            }
        }

        return null;
    }

    private void DropOriginal(string path)
    {
        for (int i = 0; i < m_originals.Count; i++)
        {
            if (m_originals[i].Path == path)
            {
                m_originals.RemoveAt(i);
                return;
            }
        }
    }

    private void Step(List<Entry> from, List<Entry> to, bool undo)
    {
        if (from.Count == 0)
        {
            return;
        }

        Entry entry = from[^1];
        from.RemoveAt(from.Count - 1);
        List<Lamp> state = undo ? entry.Before : entry.After;
        for (int i = 0; (i < Lamps) && (i < state.Count); i++)
        {
            m_lamps[i].Set(state[i]);
        }

        string words = undo
            ? string.Create(CultureInfo.InvariantCulture, $"Undid: {entry.Words}")
            : string.Create(CultureInfo.InvariantCulture, $"Redid: {entry.Words}");
        to.Add(entry);
        NotifyPropertiesChanged();
        m_onHistory?.Invoke(words);
    }

    private struct Effect
    {
        // 0 Flicker, 1 Pulse.
        public long Type;
        public double Speed;
        public double Amount;
        public double Period;

        public Effect(long type, double speed, double amount, double period)
        {
            Type = type;
            Speed = speed;
            Amount = amount;
            Period = period;
        }
    }

    /// One lamp. A class: it owns its name and its lists; Set copies another into it.
    private sealed class Lamp
    {
        public string Name { get; set; } = string.Empty;

        public long Id { get; set; }

        public bool Enabled { get; set; } = true;

        public long Type { get; set; }

        public double Intensity { get; set; } = 5.0;

        public double Range { get; set; } = 10.0;

        /// The Beef's fixed `double[2]`, which an assignment copied; here it is an array the
        /// copies walk.
        public double[] Cone { get; } = [20.0, 35.0];

        public long Shadows { get; set; } = 0b001;

        public double[] Position { get; } = [0.0, 0.0, 0.0];

        public Quaternion Rotation { get; set; } = Quaternion.Identity;

        public List<string> Tags { get; } = [];

        public List<Effect> Effects { get; } = [];

        public long Bounces { get; set; } = 2;

        public List<CurveKey> FlickerCurve { get; } = [];

        public void Set(Lamp other)
        {
            if (ReferenceEquals(other, this))
            {
                return;
            }

            Name = other.Name;
            Id = other.Id;
            Enabled = other.Enabled;
            Type = other.Type;
            Intensity = other.Intensity;
            Range = other.Range;
            Array.Copy(other.Cone, Cone, Cone.Length);
            Shadows = other.Shadows;
            Array.Copy(other.Position, Position, Position.Length);
            Rotation = other.Rotation;
            SetTags(other.Tags);
            Effects.Clear();
            Effects.AddRange(other.Effects);
            Bounces = other.Bounces;
            FlickerCurve.Clear();
            FlickerCurve.AddRange(other.FlickerCurve);
        }

        public void SetTags(List<string> tags)
        {
            if (ReferenceEquals(tags, Tags))
            {
                return;
            }

            Tags.Clear();
            Tags.AddRange(tags);
        }

        public Lamp Clone()
        {
            Lamp copy = new Lamp();
            copy.Set(this);
            return copy;
        }
    }

    /// What each selected lamp held at `Path` when an edit began, for a cancel.
    private sealed class Original
    {
        public string Path { get; set; } = string.Empty;

        public List<Variant> Values { get; } = [];
    }

    /// A change: every lamp as it was before and after, and what it was, in words.
    private sealed class Entry
    {
        public string Words { get; set; } = string.Empty;

        public List<Lamp> Before { get; } = [];

        public List<Lamp> After { get; } = [];
    }
}
