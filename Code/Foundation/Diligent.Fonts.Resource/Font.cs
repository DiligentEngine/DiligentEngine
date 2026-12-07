using System;
using System.Collections.Generic;

namespace Diligent.Fonts.Resource;

/// The runtime product: one family, and every size it was baked at.
///
/// A packaged game loads THIS and never links a rasterizer. Nothing here can produce a glyph that
/// was not baked, which is the point: the tables came off disk.
public sealed class Font
{
    private readonly List<FontEntry> m_entries = [];

    public string Family { get; private set; } = string.Empty;

    /// The font file (empty when the cook did not keep it), for a shaper that reads its tables.
    public byte[] SourceData { get; private set; } = [];

    public int EntryCount => m_entries.Count;

    public IReadOnlyList<FontEntry> Entries => m_entries;

    public void SetFamily(string family) => Family = family;

    /// TAKES the font file's bytes. Set before the entries: their fonts borrow them.
    public void SetSourceData(byte[] takenBytes) => SourceData = takenBytes;

    /// Takes the entry, which this product then owns.
    public void AddEntry(FontEntry entry) => m_entries.Add(entry);

    public FontEntry EntryAt(int index) => m_entries[index];

    /// The entry baked NEAREST to `pixelHeight`, or null when there are none.
    ///
    /// Nearest rather than exact because a font is baked at a handful of sizes and asked for at
    /// any: the service maps a request through this and then, for a distance field, scales the
    /// result the rest of the way.
    public FontEntry? ClosestEntry(float pixelHeight)
    {
        FontEntry? best = null;
        float bestDistance = 0;
        foreach (FontEntry entry in m_entries)
        {
            float distance = Math.Abs(entry.PixelHeight - pixelHeight);
            if ((best is null) || (distance < bestDistance))
            {
                best = entry;
                bestDistance = distance;
            }
        }

        return best;
    }
}
