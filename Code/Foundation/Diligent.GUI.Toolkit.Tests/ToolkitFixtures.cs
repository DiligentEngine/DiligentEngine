// The namespace is ToolkitTests, not Toolkit.Tests: the module's own static class is Toolkit, and a
// namespace of that name would shadow it here.

namespace Diligent.GUI.ToolkitTests;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Fonts;
using Xunit;
using CoreIO = Diligent.Core.IO;

/// A font of 6px advance per character, 12px line height (ascent 10, descent 2), no file and no
/// shaper.
public sealed class SixFont : IFont
{
    public string FamilyName => "six";

    public Span<byte> SourceData => default;

    public FontMetrics Metrics => new FontMetrics(10.0f, -2.0f, 0.0f, 10.0f, 1.0f);

    public float PixelHeight => 10.0f;

    public GlyphInfo GetGlyphInfo(int codepoint) => new GlyphInfo
    {
        Codepoint = codepoint,
        AdvanceWidth = 6.0f,
    };

    public float GetKerning(int firstCodepoint, int secondCodepoint) => 0.0f;

    public bool HasGlyph(int codepoint) => true;

    public float MeasureString(ReadOnlySpan<char> text) => text.Length * 6.0f;

    public float MeasureString(ReadOnlySpan<char> text, List<GlyphPosition> outPositions) =>
        text.Length * 6.0f;
}

/// A clipboard in memory.
public sealed class MemoryClipboard : IClipboard
{
    public string Text { get; set; } = string.Empty;

    public bool HasText => Text.Length != 0;

    public void GetText(StringBuilder outText)
    {
        ArgumentNullException.ThrowIfNull(outText);

        _ = outText.Append(Text);
    }

    public void SetText(ReadOnlySpan<char> text) => Text = new string(text);
}

/// A format of its own for the tests: Core's binary serializer, its bytes held as the text (each
/// byte one char, as the Beef held them in a String).
public sealed class BlobFormat : IPropertyTextFormat
{
    public string Write(System.Action<ISerializer> write)
    {
        ArgumentNullException.ThrowIfNull(write);

        CoreIO.MemoryStream stream = new CoreIO.MemoryStream();
        BinarySerializer ar = new BinarySerializer(stream, SerializeMode.Write);
        write(ar);
        return ar.IsOk ? Encoding.Latin1.GetString(stream.Bytes) : string.Empty;
    }

    public bool Read(ReadOnlySpan<char> text, System.Action<ISerializer> read)
    {
        ArgumentNullException.ThrowIfNull(read);

        CoreIO.MemoryStream stream = new CoreIO.MemoryStream();
        stream.Write(Encoding.Latin1.GetBytes(new string(text)));
        _ = stream.Seek(0, System.IO.SeekOrigin.Begin);
        BinarySerializer ar = new BinarySerializer(stream, SerializeMode.Read);
        read(ar);
        return ar.IsOk;
    }
}

/// What the toolkit's tests share.
public static class ToolkitFixtures
{
    /// A root of a GUI of its own, `width` by `height`.
    public static SceneRoot NewRoot(float width, float height) =>
        new SceneRoot(new GUIContext())
        {
            Size = new Float2(width, height),
        };

    /// One step of the GUI's clock (`seconds`, by ticks), then a layout.
    public static void Frame(SceneRoot root, float seconds = 0.016f)
    {
        ArgumentNullException.ThrowIfNull(root);

        root.Context.Update(Seconds(seconds));
        root.UpdateLayout();
    }

    public static TimeSpan Seconds(double s) =>
        TimeSpan.FromTicks((long)(s * TimeSpan.TicksPerSecond));

    /// doctest's Approx: within a relative epsilon (scaled by 1 plus the larger magnitude).
    public static bool Near(double a, double b, double epsilon = 1.2e-5) =>
        System.Math.Abs(a - b)
            < epsilon * (1.0 + System.Math.Max(System.Math.Abs(a), System.Math.Abs(b)));

    /// The world point at `node`'s middle.
    public static Float2 Middle(Node node)
    {
        ArgumentNullException.ThrowIfNull(node);

        return node.ConvertToWorldSpace(
            new Float2(node.Size.X * 0.5f, node.Size.Y * 0.5f));
    }

    /// A move there, a press and its release.
    public static void Click(EventDispatcher d, Float2 at, uint modifiers = 0)
    {
        ArgumentNullException.ThrowIfNull(d);

        _ = d.InjectMouseMove(at, modifiers);
        _ = d.InjectMouseDown(at, MouseButton.Left, modifiers);
        _ = d.InjectMouseUp(at, MouseButton.Left, modifiers);
    }

    /// Every `T` under `node` (itself among them), in tree order, into `outFound`.
    public static void Collect<T>(Node node, List<T> outFound)
        where T : Node
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(outFound);

        if (node is T found)
        {
            outFound.Add(found);
        }

        for (int i = 0; i < node.ChildCount; i++)
        {
            Node? child = node.GetChildAt(i);
            if (child != null)
            {
                Collect(child, outFound);
            }
        }
    }

    /// `markup` made with every registered element (the GUI's and the toolkit's); null when it does
    /// not load.
    public static Node? Load(ReadOnlySpan<char> markup)
    {
        ElementTypes.RegisterGuiElements();
        Toolkit.RegisterToolkitElements();
        ElementSet elements = ElementSet.All();
        MarkupLoader loader = new MarkupLoader(elements);
        return loader.LoadFromString(markup);
    }

    /// Object `objectIndex`'s value at `path` as a number.
    public static double FloatOf(IPropertySource source, ReadOnlySpan<char> path,
        int objectIndex)
    {
        ArgumentNullException.ThrowIfNull(source);

        return source.GetValue(path, objectIndex).AsFloat;
    }

    public static long IntOf(IPropertySource source, ReadOnlySpan<char> path, int objectIndex)
    {
        ArgumentNullException.ThrowIfNull(source);

        return source.GetValue(path, objectIndex).AsInt;
    }

    /// Whether object `objectIndex`'s value at `path` is the text `expected`.
    public static bool TextIs(IPropertySource source, ReadOnlySpan<char> path, int objectIndex,
        ReadOnlySpan<char> expected)
    {
        ArgumentNullException.ThrowIfNull(source);

        Variant value = source.GetValue(path, objectIndex);
        return (value.Kind == VariantType.String)
            && expected.Equals(value.AsString, StringComparison.Ordinal);
    }

    /// Object `objectIndex`'s default at `path` as a number.
    public static double DefaultFloatOf(IPropertySource source, ReadOnlySpan<char> path,
        int objectIndex)
    {
        ArgumentNullException.ThrowIfNull(source);

        return source.GetDefault(path, objectIndex).AsFloat;
    }

    /// Whether object `objectIndex` has no default at `path`.
    public static bool HasNoDefault(IPropertySource source, ReadOnlySpan<char> path,
        int objectIndex)
    {
        ArgumentNullException.ThrowIfNull(source);

        return source.GetDefault(path, objectIndex).IsEmpty;
    }

    /// Whether `path` reads as mixed over the source's objects.
    public static bool IsMixed(IPropertySource source, string path, PropertyKind kind) =>
        Toolkit.ReadPropertyValue(source, path, kind).Mixed;

    /// The info named `name` among `infos`, or null.
    public static PropertyInfo? Find(List<PropertyInfo> infos, ReadOnlySpan<char> name)
    {
        ArgumentNullException.ThrowIfNull(infos);

        foreach (PropertyInfo info in infos)
        {
            if (name.Equals(info.Name, StringComparison.Ordinal))
            {
                return info;
            }
        }

        return null;
    }

    /// Asserts `a` is near `b`, saying both when it is not.
    public static void CheckNear(double a, double b, double epsilon = 1.2e-5) =>
        Assert.True(
            Near(a, b, epsilon),
            string.Create(CultureInfo.InvariantCulture, $"{a} is not near {b}"));
}
