using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace CImGui;

/*
 * The types cimgui's JSON does NOT describe, written by hand.
 *
 * Translated from ../cimgui-Beef/src/imgui.manual.bf, which found them in the first place.
 * Three kinds of thing end up here, and none of them is an oversight by cimgui's generator:
 *
 * - C++ TEMPLATE INSTANTIATIONS. ImPool<ImGuiTable>, ImChunkStream<ImGuiWindowSettings>,
 *   ImStableVector<ImFontBaked, 32> and ImBitArray<155, -512> are template types, so cimgui
 *   describes the templates and not the instantiations. A struct that holds one by value has
 *   to know its layout, so each is written out at the size and shape the template produces.
 * - STB INTERNALS. STB_TexteditState and stbrp_node come from the vendored stb headers rather
 *   than from ImGui, and the text edit state's array lengths are the IMSTB_TEXTEDIT_*
 *   constants ImGui compiles with.
 * - IMGUI INTERNALS DEFINED IN A .cpp. ImGuiDockRequest, ImGuiDockNodeSettings, ImFontLoader,
 *   ImFontAtlasBuilder and ImFontAtlasPostProcessData are declared inside imgui.cpp or
 *   imgui_draw.cpp rather than in a header, so nothing describes them either.
 *
 * EVERY LAYOUT HERE IS LOAD BEARING AND UNCHECKED BY ANY GENERATOR. A field of the wrong width
 * moves every field after it, and the structure it sits in is one ImGui reads and writes, so
 * the symptom is corruption rather than a compile error. The sizes the suite pins are the only
 * thing standing between this file and that.
 */

/// What an error callback is: the context, the caller's data, and a UTF-8 message.
public unsafe delegate void ImGuiErrorCallbackDelegate(ImGuiContext* ctx, void* user_data,
    byte* msg);

// ---- STB internals ---------------------------------------------------------------------

/// One undo record of the text editor: where the edit was and what it replaced.
[StructLayout(LayoutKind.Sequential)]
public struct StbUndoRecord
{
    /// `where` is a C# keyword in no position, but the Beef had to escape it, so the name is
    /// kept escaped for the reader comparing the two.
    public int @where;

    public int insert_length;
    public int delete_length;
    public int char_storage;
}

/// IMSTB_TEXTEDIT_UNDOSTATECOUNT records, inline.
[InlineArray(99)]
public struct StbUndoRecord99
{
    private StbUndoRecord m_element;
}

/// IMSTB_TEXTEDIT_UNDOCHARCOUNT characters, inline. CHARTYPE is int for ImGui's build.
[InlineArray(999)]
public struct StbUndoChar999
{
    private int m_element;
}

/// The editor's undo ring, which is most of STB_TexteditState's size.
[StructLayout(LayoutKind.Sequential)]
public struct StbUndoState
{
    public StbUndoRecord99 undo_rec;
    public StbUndoChar999 undo_char;
    public short undo_point;
    public short redo_point;
    public int undo_char_point;
    public int redo_char_point;
}

/// The text editor's whole state, which an ImGuiInputTextState holds by value.
[StructLayout(LayoutKind.Sequential)]
public struct STB_TexteditState
{
    public int cursor;
    public int select_start;
    public int select_end;

    /// A C bool, as every one of them is in this binding: 0 or 1.
    public byte insert_mode;

    public int row_count_per_page;
    public byte cursor_at_end_of_line;
    public byte initialized;
    public byte has_preferred_x;
    public byte single_line;
    public byte padding1;
    public byte padding2;
    public byte padding3;
    public float preferred_x;
    public StbUndoState undostate;
}

/// One node of the rectangle packer's skyline. stbrp_coord is int in ImGui's build.
[StructLayout(LayoutKind.Sequential)]
public unsafe struct stbrp_node
{
    public int x;
    public int y;
    public stbrp_node* next;
}

// ---- Template instantiations -----------------------------------------------------------

/// ImBitArray&lt;155, -512&gt; (ImBitArrayForNamedKeys): (155 + 31) >> 5 words.
[InlineArray(5)]
public struct ImBitArrayForNamedKeysStorage
{
    private uint m_element;
}

/// The named keys' bit array, as ImGuiContext and the key owner tables hold it.
[StructLayout(LayoutKind.Sequential)]
public struct ImBitArrayForNamedKeys
{
    public ImBitArrayForNamedKeysStorage Data;
}

/// ImVector&lt;void*&gt;, which ImStableVector's block list is.
[StructLayout(LayoutKind.Sequential)]
public unsafe struct ImVector_void
{
    public int Size;
    public int Capacity;
    public void** Data;
}

/// ImVector&lt;ImGuiTable&gt;, for the pool below.
[StructLayout(LayoutKind.Sequential)]
public unsafe struct ImVector_ImGuiTable
{
    public int Size;
    public int Capacity;
    public ImGuiTable* Data;
}

/// ImVector&lt;ImGuiTabBar&gt;, for the pool below.
[StructLayout(LayoutKind.Sequential)]
public unsafe struct ImVector_ImGuiTabBar
{
    public int Size;
    public int Capacity;
    public ImGuiTabBar* Data;
}

/// ImVector&lt;ImGuiMultiSelectState&gt;, for the pool below.
[StructLayout(LayoutKind.Sequential)]
public unsafe struct ImVector_ImGuiMultiSelectState
{
    public int Size;
    public int Capacity;
    public ImGuiMultiSelectState* Data;
}

/// ImPool&lt;T&gt;: the storage, the id map, the free index and the live count.
[StructLayout(LayoutKind.Sequential)]
public struct ImPool_ImGuiTable
{
    public ImVector_ImGuiTable Buf;
    public ImGuiStorage Map;
    public int FreeIdx;
    public int AliveCount;
}

[StructLayout(LayoutKind.Sequential)]
public struct ImPool_ImGuiTabBar
{
    public ImVector_ImGuiTabBar Buf;
    public ImGuiStorage Map;
    public int FreeIdx;
    public int AliveCount;
}

[StructLayout(LayoutKind.Sequential)]
public struct ImPool_ImGuiMultiSelectState
{
    public ImVector_ImGuiMultiSelectState Buf;
    public ImGuiStorage Map;
    public int FreeIdx;
    public int AliveCount;
}

/// ImChunkStream&lt;T&gt;: one buffer of bytes with the records packed in it.
[StructLayout(LayoutKind.Sequential)]
public struct ImChunkStream_ImGuiWindowSettings
{
    public ImVector_char Buf;
}

[StructLayout(LayoutKind.Sequential)]
public struct ImChunkStream_ImGuiTableSettings
{
    public ImVector_char Buf;
}

/// ImStableVector&lt;ImFontBaked, 32&gt;: a count, a capacity and the blocks, whose addresses
/// never move, which is the point of it.
[StructLayout(LayoutKind.Sequential)]
public struct ImStableVector_ImFontBaked__32
{
    public int Size;
    public int Capacity;
    public ImVector_void Blocks;
}

// ---- Docking internals -----------------------------------------------------------------

/// What a docking request is asking for.
public enum ImGuiDockRequestType : int
{
    ImGuiDockRequestType_None = 0,
    ImGuiDockRequestType_Dock,
    ImGuiDockRequestType_Undock,
    ImGuiDockRequestType_Split,
}

/// One queued docking operation, as the context holds them between frames.
[StructLayout(LayoutKind.Sequential)]
public unsafe struct ImGuiDockRequest
{
    /// An ImGuiDockRequestType.
    public int Type;

    public ImGuiWindow* DockTargetWindow;
    public ImGuiDockNode* DockTargetNode;
    public ImGuiWindow* DockPayload;

    /// An ImGuiDir.
    public int DockSplitDir;

    public float DockSplitRatio;

    /// A C bool.
    public byte DockSplitOuter;

    public ImGuiWindow* UndockTargetWindow;
    public ImGuiDockNode* UndockTargetNode;
}

/// One dock node as the ini file stores it.
[StructLayout(LayoutKind.Sequential)]
public struct ImGuiDockNodeSettings
{
    public uint ID;
    public uint ParentNodeId;
    public uint ParentWindowId;
    public uint SelectedTabId;

    /// A signed char upstream.
    public sbyte SplitAxis;

    /// A char upstream, which is a byte here as every ImGui char is.
    public byte Depth;

    /// ImGuiDockNodeFlags.
    public int Flags;

    public ImVec2ih Pos;
    public ImVec2ih Size;
    public ImVec2ih SizeRef;
}

// ---- Font system internals -------------------------------------------------------------

/// A font backend: the nine entry points a loader implements, and the size of the per source
/// data it wants kept beside each baked font.
[StructLayout(LayoutKind.Sequential)]
public unsafe struct ImFontLoader
{
    public byte* Name;
    public delegate* unmanaged[Cdecl]<ImFontAtlas*, byte> LoaderInit;
    public delegate* unmanaged[Cdecl]<ImFontAtlas*, void> LoaderShutdown;
    public delegate* unmanaged[Cdecl]<ImFontAtlas*, ImFontConfig*, byte> FontSrcInit;
    public delegate* unmanaged[Cdecl]<ImFontAtlas*, ImFontConfig*, void> FontSrcDestroy;
    public delegate* unmanaged[Cdecl]<ImFontAtlas*, ImFontConfig*, ushort, byte>
        FontSrcContainsGlyph;
    public delegate* unmanaged[Cdecl]<ImFontAtlas*, ImFontConfig*, ImFontBaked*, void*, byte>
        FontBakedInit;
    public delegate* unmanaged[Cdecl]<ImFontAtlas*, ImFontConfig*, ImFontBaked*, void*, void>
        FontBakedDestroy;
    public delegate* unmanaged[Cdecl]<ImFontAtlas*, ImFontConfig*, ImFontBaked*, void*, ushort,
        ImFontGlyph*, float*, byte> FontBakedLoadGlyph;
    public nuint FontBakedSrcLoaderDataSize;
}

/// What a post process step is handed: the atlas, the font, the glyph and the pixels to write.
[StructLayout(LayoutKind.Sequential)]
public unsafe struct ImFontAtlasPostProcessData
{
    public ImFontAtlas* FontAtlas;
    public ImFont* Font;
    public ImFontConfig* FontSrc;
    public ImFontBaked* FontBaked;
    public ImFontGlyph* Glyph;
    public void* Pixels;

    /// An ImTextureFormat.
    public int Format;

    public int Pitch;
    public int Width;
    public int Height;
}

/// ImVector&lt;stbrp_node&gt;, the packer's own node array.
[StructLayout(LayoutKind.Sequential)]
public unsafe struct ImVector_stbrp_node_im
{
    public int Size;
    public int Capacity;
    public stbrp_node* Data;
}

/// ImVector&lt;ImFontAtlasRectEntry&gt;.
[StructLayout(LayoutKind.Sequential)]
public unsafe struct ImVector_ImFontAtlasRectEntry
{
    public int Size;
    public int Capacity;
    public ImFontAtlasRectEntry* Data;
}

/// ImVector&lt;unsigned char&gt;, the atlas builder's scratch buffer.
[StructLayout(LayoutKind.Sequential)]
public unsafe struct ImVector_uint8
{
    public int Size;
    public int Capacity;
    public byte* Data;
}

/// The atlas builder, which is the font atlas's whole working state: the packer, the rectangles
/// it has placed, the baked fonts and what has been discarded.
[StructLayout(LayoutKind.Sequential)]
public struct ImFontAtlasBuilder
{
    public stbrp_context_opaque PackContext;
    public ImVector_stbrp_node_im PackNodes;
    public ImVector_ImTextureRect Rects;
    public ImVector_ImFontAtlasRectEntry RectsIndex;
    public ImVector_uint8 TempBuffer;
    public int RectsIndexFreeListStart;
    public int RectsPackedCount;
    public int RectsPackedSurface;
    public int RectsDiscardedCount;
    public int RectsDiscardedSurface;
    public int FrameCount;
    public ImVec2i MaxRectSize;
    public ImVec2i MaxRectBounds;

    /// A C bool.
    public byte LockDisableResize;

    /// A C bool.
    public byte PreloadedAllGlyphsRanges;

    public ImStableVector_ImFontBaked__32 BakedPool;
    public ImGuiStorage BakedMap;
    public int BakedDiscardedCount;

    /// An ImFontAtlasRectId.
    public int PackIdMouseCursors;

    /// An ImFontAtlasRectId.
    public int PackIdLinesTexData;
}
