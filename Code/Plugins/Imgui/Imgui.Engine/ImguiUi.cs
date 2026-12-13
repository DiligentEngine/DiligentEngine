using System;
using System.Text;
using CImGui;
using Diligent.Core;
using static CImGui.CImGuiNative;

namespace Imgui;

/// The managed face of the handful of cimgui entry points a debug panel uses.
///
/// ADDED BY THE PORT. The binding is the C API as it stands, so every label is a NUL terminated
/// `byte*`: Beef passed a `StringView` straight to one, and C# cannot. Rather than every panel
/// (nine dev samples, and whatever a game writes) growing its own marshalling, the conversion
/// lives here once, on the stack for the short labels a panel has and on the heap only for a
/// long one.
///
/// A WRAPPER PER WIDGET THE SAMPLES CALL, and nothing else: everything the C API has stays
/// reachable through `CImGuiNative`.
public static class ImguiUi
{
    /// The stack budget for one label. A longer string takes an array instead, which is what a
    /// wall of text in a panel does.
    private const int StackLimit = 512;

    /// Where the next window opens the FIRST time it is seen: a panel's remembered place wins
    /// afterwards, which is what `FirstUseEver` means.
    public static void SetNextWindowPos(float x, float y, bool firstUseEver = true)
    {
        ImGuiCond condition = firstUseEver
            ? ImGuiCond.ImGuiCond_FirstUseEver
            : ImGuiCond.ImGuiCond_Always;
        igSetNextWindowPos(new ImVec2 { x = x, y = y }, (int)condition, default);
    }

    /// The next window's size the FIRST time it is seen; nought on an axis leaves that one to
    /// the content.
    public static void SetNextWindowSize(float width, float height, bool firstUseEver = true)
    {
        ImGuiCond condition = firstUseEver
            ? ImGuiCond.ImGuiCond_FirstUseEver
            : ImGuiCond.ImGuiCond_Always;
        igSetNextWindowSize(new ImVec2 { x = width, y = height }, (int)condition);
    }

    /// Opens a window. End closes it whether this answered true or false, as the C API asks.
    public static unsafe bool Begin(string title)
    {
        Span<byte> stack = stackalloc byte[StackLimit];
        byte[]? heap = null;
        Span<byte> utf8 = Encode(title, stack, ref heap);
        fixed (byte* p = utf8)
        {
            return igBegin(p, null, 0) != 0;
        }
    }

    public static void End() => igEnd();

    /// One line of text, UNFORMATTED: the string is the text, so a per cent sign in it is a per
    /// cent sign rather than a directive reading whatever follows it on the stack.
    public static unsafe void Text(string text)
    {
        Span<byte> stack = stackalloc byte[StackLimit];
        byte[]? heap = null;
        Span<byte> utf8 = Encode(text, stack, ref heap);
        fixed (byte* p = utf8)
        {
            igTextUnformatted(p, null);
        }
    }

    /// Dimmed text, for a detail beside a row. The string is the TEXT: `igTextDisabled` takes a
    /// format, and a per cent sign in a count or a path would otherwise read the stack.
    public static unsafe void TextDisabled(string text)
    {
        Span<byte> stack = stackalloc byte[StackLimit];
        byte[]? heap = null;
        Span<byte> utf8 = Encode(text.Replace("%", "%%", StringComparison.Ordinal), stack,
            ref heap);
        fixed (byte* p = utf8)
        {
            igTextDisabled(p);
        }
    }

    /// Coloured text, for a line that has to stand out (a prompt, a warning). The string is the
    /// TEXT, as Text's is.
    public static unsafe void TextColored(float r, float g, float b, float a, string text)
    {
        Span<byte> stack = stackalloc byte[StackLimit];
        byte[]? heap = null;
        Span<byte> utf8 = Encode(text.Replace("%", "%%", StringComparison.Ordinal), stack,
            ref heap);
        fixed (byte* p = utf8)
        {
            igTextColored(new ImVec4 { x = r, y = g, z = b, w = a }, p);
        }
    }

    public static unsafe bool Button(string label)
    {
        Span<byte> stack = stackalloc byte[StackLimit];
        byte[]? heap = null;
        Span<byte> utf8 = Encode(label, stack, ref heap);
        fixed (byte* p = utf8)
        {
            return igButton(p, default) != 0;
        }
    }

    public static void Separator() => igSeparator();

    /// A separator with a caption on it, which is how a long panel's sections are titled.
    public static unsafe void SeparatorText(string label)
    {
        Span<byte> stack = stackalloc byte[StackLimit];
        byte[]? heap = null;
        Span<byte> utf8 = Encode(label, stack, ref heap);
        fixed (byte* p = utf8)
        {
            igSeparatorText(p);
        }
    }

    /// An RGB colour swatch and its editor; true on the frames it changed, with `color`
    /// written. The ALPHA is left as it was: the three channel editor does not touch it.
    public static unsafe bool ColorEdit(string label, ref Color color)
    {
        Span<byte> stack = stackalloc byte[StackLimit];
        byte[]? heap = null;
        Span<byte> utf8 = Encode(label, stack, ref heap);
        Span<float> rgb = [color.R, color.G, color.B];
        bool changed;
        fixed (byte* p = utf8)
        fixed (float* values = rgb)
        {
            changed = igColorEdit3(p, values, 0) != 0;
        }

        if (changed)
        {
            color = new Color(rgb[0], rgb[1], rgb[2], color.A);
        }

        return changed;
    }

    /// Whether a context exists, which is what tells a host the plugin's subsystem is up.
    public static unsafe bool HasContext() => igGetCurrentContext() != null;

    /// What the interface is using this frame, so a host does not also act on it.
    public static unsafe void ReadCapture(out bool mouse, out bool keyboard)
    {
        ImGuiIO* io = igGetIO_Nil();
        mouse = io->WantCaptureMouse != 0;
        keyboard = io->WantCaptureKeyboard != 0;
    }

    public static void SameLine() => igSameLine(0.0f, -1.0f);

    /// The next widget on the same line, at a fixed offset from the line's start: what a label
    /// and its buttons line up on.
    public static void SameLineAt(float offsetFromStart) => igSameLine(offsetFromStart, -1.0f);

    /// A float slider; true on the frames the value changed, with `value` written.
    public static unsafe bool SliderFloat(string label, ref float value, float min, float max,
        string format = "%.2f")
    {
        Span<byte> labelStack = stackalloc byte[StackLimit];
        byte[]? labelHeap = null;
        Span<byte> labelUtf8 = Encode(label, labelStack, ref labelHeap);
        Span<byte> formatStack = stackalloc byte[64];
        byte[]? formatHeap = null;
        Span<byte> formatUtf8 = Encode(format, formatStack, ref formatHeap);
        fixed (byte* l = labelUtf8)
        fixed (byte* f = formatUtf8)
        fixed (float* v = &value)
        {
            return igSliderFloat(l, v, min, max, f, 0) != 0;
        }
    }

    /// An int slider; true on the frames the value changed, with `value` written.
    public static unsafe bool SliderInt(string label, ref int value, int min, int max,
        string format = "%d")
    {
        Span<byte> labelStack = stackalloc byte[StackLimit];
        byte[]? labelHeap = null;
        Span<byte> labelUtf8 = Encode(label, labelStack, ref labelHeap);
        Span<byte> formatStack = stackalloc byte[64];
        byte[]? formatHeap = null;
        Span<byte> formatUtf8 = Encode(format, formatStack, ref formatHeap);
        fixed (byte* l = labelUtf8)
        fixed (byte* f = formatUtf8)
        fixed (int* v = &value)
        {
            return igSliderInt(l, v, min, max, f, 0) != 0;
        }
    }

    /// An angle slider: the value is RADIANS and the slider is degrees, which is what the C API
    /// does with it.
    public static unsafe bool SliderAngle(string label, ref float radians, float degreesMin,
        float degreesMax, string format = "%.0f deg")
    {
        Span<byte> labelStack = stackalloc byte[StackLimit];
        byte[]? labelHeap = null;
        Span<byte> labelUtf8 = Encode(label, labelStack, ref labelHeap);
        Span<byte> formatStack = stackalloc byte[64];
        byte[]? formatHeap = null;
        Span<byte> formatUtf8 = Encode(format, formatStack, ref formatHeap);
        fixed (byte* l = labelUtf8)
        fixed (byte* f = formatUtf8)
        fixed (float* v = &radians)
        {
            return igSliderAngle(l, v, degreesMin, degreesMax, f, 0) != 0;
        }
    }

    /// A drop down over `items`; true on the frames the choice changed, with `index` written.
    ///
    /// The items are encoded into ONE buffer with a pointer each, since the C API takes an
    /// array of NUL terminated strings and nothing in the port keeps labels in that shape.
    public static unsafe bool Combo(string label, ref int index, ReadOnlySpan<string> items)
    {
        int bytes = 0;
        foreach (string item in items)
        {
            bytes += Encoding.UTF8.GetByteCount(item) + 1;
        }

        byte[] text = new byte[bytes];
        nint[] offsets = new nint[items.Length];
        int at = 0;
        for (int i = 0; i < items.Length; ++i)
        {
            offsets[i] = at;
            at += WriteUtf8(items[i], text.AsSpan(at));
        }

        Span<byte> labelStack = stackalloc byte[StackLimit];
        byte[]? labelHeap = null;
        Span<byte> labelUtf8 = Encode(label, labelStack, ref labelHeap);
        fixed (byte* start = text)
        fixed (byte* l = labelUtf8)
        fixed (int* v = &index)
        {
            byte** pointers = stackalloc byte*[items.Length];
            for (int i = 0; i < items.Length; ++i)
            {
                pointers[i] = start + offsets[i];
            }

            return igCombo_Str_arr(l, v, pointers, items.Length, -1) != 0;
        }
    }

    /// A check box; true on the frames it was clicked, with `value` written. A C bool is a BYTE
    /// through the binding, which is cimgui.Net's own divergence.
    public static unsafe bool Checkbox(string label, ref bool value)
    {
        Span<byte> stack = stackalloc byte[StackLimit];
        byte[]? heap = null;
        Span<byte> utf8 = Encode(label, stack, ref heap);
        byte state = value ? (byte)1 : (byte)0;
        bool clicked;
        fixed (byte* p = utf8)
        {
            clicked = igCheckbox(p, &state) != 0;
        }

        value = state != 0;
        return clicked;
    }

    /// `text` as NUL terminated UTF-8 bytes in `destination`, or minus one when it does not fit.
    /// The count INCLUDES the terminator, which is what the C API reads to.
    internal static int WriteUtf8(string text, Span<byte> destination)
    {
        ArgumentNullException.ThrowIfNull(text);

        int needed = Encoding.UTF8.GetByteCount(text);
        if ((needed + 1) > destination.Length)
        {
            return -1;
        }

        int written = Encoding.UTF8.GetBytes(text, destination);
        destination[written] = 0;
        return written + 1;
    }

    /// `text` as NUL terminated UTF-8, in `stack` when it fits and in a new array (handed back
    /// through `heap`, which keeps it alive while the span is in use) when it does not.
    private static Span<byte> Encode(string text, Span<byte> stack, ref byte[]? heap)
    {
        ArgumentNullException.ThrowIfNull(text);

        int written = WriteUtf8(text, stack);
        if (written > 0)
        {
            return stack[..written];
        }

        heap = new byte[Encoding.UTF8.GetByteCount(text) + 1];
        written = WriteUtf8(text, heap);
        return heap.AsSpan(0, written);
    }
}
