using System;
using System.Runtime.InteropServices;
using System.Text;
using Xunit;
using static CImGui.CImGuiNative;

namespace CImGui.Tests;

/// The cimgui binding against the real library.
///
/// WHAT A GENERATED BINDING CAN GET WRONG is a layout, and nothing else is worth testing here:
/// the 1,543 entry points are emitted from cimgui's own description of itself, so a wrong name
/// or arity fails at the link rather than quietly. A wrong STRUCTURE, though, compiles, links,
/// and then reads a field from the wrong offset forever.
///
/// So these cases run a real frame and read values back ACROSS structures: a display size
/// written into ImGuiIO is read out of ImGuiViewport, a frame's draw data is walked from
/// ImDrawData through an ImVector of ImDrawList pointers into the vertex buffer, and the style's
/// defaults are checked against the numbers ImGui's own source sets. Each of those passes only
/// if two separately generated layouts agree with the library's.
///
/// NO WINDOW AND NO DEVICE: ImGui 1.92 needs neither to run a frame. It wants a positive delta
/// time and a display size, and the font atlas bakes what the frame asks for.
[Collection("CImGui")]
public unsafe class BindingTests
{
    [Fact]
    public void TheLibraryIsTheVendoredVersion()
    {
        // The version the dist was built from, which is what every layout here was generated
        // against: a mismatch means the binding and the library have drifted apart.
        Assert.Equal("1.92.6", Utf8(igGetVersion()));
    }

    [Fact]
    public void TheValueTypesAreTheCOnesSize()
    {
        Assert.Equal(8, sizeof(ImVec2));
        Assert.Equal(16, sizeof(ImVec4));
        Assert.Equal(8, sizeof(ImVec2i));

        // A vertex is two vectors and a packed colour, which is the layout every renderer
        // backend binds as its vertex format: 20 bytes, no padding.
        Assert.Equal(20, sizeof(ImDrawVert));

        // One 31 bit word of bitfields, and nothing else.
        Assert.Equal(4, sizeof(ImFontAtlasRectEntry));

        // An ImVector is a count, a capacity and a pointer, so 16 with the padding.
        Assert.Equal(16, sizeof(ImVector_ImDrawListPtr));
    }

    /// The signed bitfield member, which is the one place the generator does something a reader
    /// would not guess: `int TargetIndex : 20` must sign extend, as C does, or -1 reads as
    /// 1048575 and the font atlas's index arithmetic goes quietly wrong.
    [Fact]
    public void ASignedBitfieldMemberSignExtends()
    {
        ImFontAtlasRectEntry entry = default;
        entry.TargetIndex = -1;
        entry.Generation = 3;
        entry.IsUsed = 1;

        Assert.Equal(-1, entry.TargetIndex);
        Assert.Equal(3u, entry.Generation);
        Assert.Equal(1u, entry.IsUsed);

        // And the members do not reach into each other.
        entry.TargetIndex = 0x7ffff;
        Assert.Equal(0x7ffff, entry.TargetIndex);
        Assert.Equal(3u, entry.Generation);
        entry.TargetIndex = -(1 << 19);
        Assert.Equal(-(1 << 19), entry.TargetIndex);
        Assert.Equal(3u, entry.Generation);
        Assert.Equal(1u, entry.IsUsed);
    }

    [Fact]
    public void TheStyleCarriesImGuiSOwnDefaults()
    {
        using Context context = new Context();

        // The numbers ImGuiStyle's constructor sets, read through this binding's layout: the
        // alpha, the window padding and the rounding, which are the first fields of three
        // different kinds.
        ImGuiStyle* style = igGetStyle();
        Assert.True(style != null);
        Assert.Equal(1.0f, style->Alpha);
        Assert.Equal(8.0f, style->WindowPadding.x);
        Assert.Equal(8.0f, style->WindowPadding.y);
        Assert.Equal(32.0f, style->WindowMinSize.x);
        Assert.Equal(32.0f, style->WindowMinSize.y);
        Assert.True(style->CurveTessellationTol > 0.0f);

        // The colour table is as long as the enum says, and every entry has a name: a short
        // table would read past the array, which is the way a wrong ImGuiStyle length shows.
        for (int i = 0; i < (int)ImGuiCol.ImGuiCol_COUNT; i++)
        {
            Assert.False(string.IsNullOrEmpty(Utf8(igGetStyleColorName(i))),
                $"colour {i} has no name");
        }

        Assert.Equal("Text", Utf8(igGetStyleColorName((int)ImGuiCol.ImGuiCol_Text)));
        Assert.Equal("WindowBg", Utf8(igGetStyleColorName((int)ImGuiCol.ImGuiCol_WindowBg)));
    }

    /// The display size is written into ImGuiIO and read out of ImGuiViewport, which ImGui
    /// fills from it: two generated layouts and the library's agreement in one assertion.
    [Fact]
    public void WhatIsWrittenToTheIoComesBackThroughTheViewport()
    {
        using Context context = new Context(1280.0f, 720.0f);

        igNewFrame();
        try
        {
            ImGuiViewport* viewport = igGetMainViewport();
            Assert.True(viewport != null);
            Assert.Equal(1280.0f, viewport->Size.x);
            Assert.Equal(720.0f, viewport->Size.y);

            // And the frame height is the font's line height plus the frame padding twice,
            // which is three more fields read from three more places.
            float fontSize = igGetFontSize();
            Assert.True(fontSize > 0.0f, $"the font size is {fontSize}");
            Assert.Equal(fontSize + (igGetStyle()->FramePadding.y * 2.0f), igGetFrameHeight(),
                0.01f);
        }
        finally
        {
            igEndFrame();
        }
    }

    [Fact]
    public void AFrameWithAWindowInItProducesDrawData()
    {
        using Context context = new Context();

        // TWO FRAMES, because ImGui hides a window on the frame it is created: it has no size
        // yet, so it skips its items and draws nothing. The second frame is the one with
        // geometry in it, and a headless test that runs one frame sees an empty draw list and
        // reads it as the binding being broken.
        for (int frame = 0; frame < 2; frame++)
        {
            igNewFrame();
            fixed (byte* title = Utf8Bytes("Probe"))
            fixed (byte* text = Utf8Bytes("Hello from the binding"))
            {
                Assert.NotEqual(0, igBegin(title, null, 0));
                igTextUnformatted(text, null);
                igEnd();
            }

            igRender();
        }

        ImDrawData* data = igGetDrawData();
        Assert.True(data != null);
        Assert.NotEqual(0, data->Valid);
        Assert.Equal(800.0f, data->DisplaySize.x);
        Assert.Equal(600.0f, data->DisplaySize.y);

        // A window with text in it draws something, and the counts and the lists agree.
        Assert.True(data->CmdListsCount >= 1, $"{data->CmdListsCount} command lists");
        Assert.Equal(data->CmdListsCount, data->CmdLists.Size);
        Assert.True(data->TotalVtxCount > 0, $"{data->TotalVtxCount} vertices");
        Assert.True(data->TotalIdxCount > 0, $"{data->TotalIdxCount} indices");

        // WALKING IT IS THE TEST: ImDrawData to an ImVector of pointers, each an ImDrawList
        // with three vectors of its own, and the sum of their vertices is the total the frame
        // reported. Every layout in that chain has to be right for the arithmetic to close.
        int vertices = 0;
        int indices = 0;
        int commands = 0;
        for (int i = 0; i < data->CmdListsCount; i++)
        {
            ImDrawList* list = data->CmdLists.Data[i];
            Assert.True(list != null);
            vertices += list->VtxBuffer.Size;
            indices += list->IdxBuffer.Size;
            commands += list->CmdBuffer.Size;

            for (int c = 0; c < list->CmdBuffer.Size; c++)
            {
                ImDrawCmd* cmd = &list->CmdBuffer.Data[c];

                // A command draws from somewhere in the buffers it belongs to.
                Assert.True(cmd->ElemCount <= (uint)list->IdxBuffer.Size,
                    $"{cmd->ElemCount} elements of {list->IdxBuffer.Size}");
                Assert.True(cmd->VtxOffset <= (uint)list->VtxBuffer.Size);

                // The clip rectangle is the viewport's at most, and the right way up.
                Assert.True(cmd->ClipRect.z >= cmd->ClipRect.x);
                Assert.True(cmd->ClipRect.w >= cmd->ClipRect.y);
            }
        }

        Assert.Equal(data->TotalVtxCount, vertices);
        Assert.Equal(data->TotalIdxCount, indices);
        Assert.True(commands >= 1);

        // The vertices are inside the display, which is the check that ImDrawVert is read at
        // the right stride: a wrong one reads coordinates out of colours.
        ImDrawList* first = data->CmdLists.Data[0];
        for (int v = 0; v < first->VtxBuffer.Size; v++)
        {
            ImDrawVert vertex = first->VtxBuffer.Data[v];
            Assert.True((vertex.pos.x > -1000.0f) && (vertex.pos.x < 2000.0f),
                $"vertex {v} at x {vertex.pos.x}");
            Assert.True((vertex.pos.y > -1000.0f) && (vertex.pos.y < 2000.0f),
                $"vertex {v} at y {vertex.pos.y}");
        }
    }

    [Fact]
    public void ATextSizeComesBackByValue()
    {
        using Context context = new Context();

        igNewFrame();
        try
        {
            // A two float struct returned BY VALUE, which is its own calling convention
            // question and the reason this case exists.
            ImVec2 narrow;
            ImVec2 wide;
            fixed (byte* text = Utf8Bytes("i"))
            {
                narrow = igCalcTextSize(text, null, 0, -1.0f);
            }

            fixed (byte* text = Utf8Bytes("mmmmmmmmmm"))
            {
                wide = igCalcTextSize(text, null, 0, -1.0f);
            }

            Assert.True(narrow.x > 0.0f, $"an i is {narrow.x} wide");
            Assert.True(wide.x > narrow.x * 5.0f, $"{wide.x} against {narrow.x}");

            // Both are one line high, which is the font's line height.
            Assert.Equal(narrow.y, wide.y);
            Assert.Equal(igGetTextLineHeight(), narrow.y, 0.01f);
        }
        finally
        {
            igEndFrame();
        }
    }

    [Fact]
    public void TheFontAtlasTakesTheDefaultFont()
    {
        using Context context = new Context();

        ImGuiIO* io = igGetIO_Nil();
        Assert.True(io != null);
        Assert.True(io->Fonts != null);

        // EMPTY until a font is added or a frame asks for one: ImGui 1.92 adds its default
        // lazily, so a context that has not run a frame has no fonts at all. The count is read
        // through the generated ImFontAtlas layout, and reading 0 rather than rubbish is the
        // first half of this case.
        int before = io->Fonts->Fonts.Size;
        Assert.Equal(0, before);

        ImFont* added = ImFontAtlas_AddFontDefault(io->Fonts, null);
        Assert.True(added != null);
        Assert.Equal(before + 1, io->Fonts->Fonts.Size);
        Assert.True(io->Fonts->Fonts.Data[io->Fonts->Fonts.Size - 1] == added,
            "the font the atlas kept is the one it handed back");
    }

    // ---- The fixture -----------------------------------------------------------------------

    /// One ImGui context, with the two things a frame needs set on it.
    ///
    /// The context is PROCESS WIDE in ImGui (it keeps a current one in a global), which is why
    /// this suite is a collection: two of these at once, in two test classes, would be two
    /// contexts fighting over that global.
    private sealed class Context : IDisposable
    {
        private ImGuiContext* m_context;

        public Context(float width = 800.0f, float height = 600.0f)
        {
            m_context = igCreateContext(null);
            if (m_context == null)
            {
                throw new InvalidOperationException("igCreateContext answered null");
            }

            ImGuiIO* io = igGetIO_Nil();
            io->DisplaySize.x = width;
            io->DisplaySize.y = height;
            io->DeltaTime = 1.0f / 60.0f;

            // THE TEXTURE FLAG IS LOAD BEARING, and finding that out is what this fixture
            // cost: without it ImGui 1.92 takes the LEGACY path, where it locks the atlas and
            // preloads every glyph range for a backend that will hand it one texture, and the
            // first frame never comes back. With it, the atlas keeps its texture list and asks
            // whoever renders to service the requests, which a headless test simply does not,
            // and the frame runs.
            io->BackendFlags |= (int)ImGuiBackendFlags.ImGuiBackendFlags_RendererHasTextures;

            // No ini file: a test that writes imgui.ini into the output directory is a test
            // leaving litter behind.
            io->IniFilename = null;
            io->LogFilename = null;
        }

        public void Dispose()
        {
            if (m_context != null)
            {
                igDestroyContext(m_context);
                m_context = null;
            }
        }
    }

    /// A UTF-8 string with its terminator, which is what every ImGui string is.
    private static byte[] Utf8Bytes(string text)
    {
        byte[] bytes = new byte[Encoding.UTF8.GetByteCount(text) + 1];
        _ = Encoding.UTF8.GetBytes(text, bytes);
        return bytes;
    }

    private static string Utf8(byte* text) =>
        (text == null) ? string.Empty : Marshal.PtrToStringUTF8((IntPtr)text) ?? string.Empty;
}
