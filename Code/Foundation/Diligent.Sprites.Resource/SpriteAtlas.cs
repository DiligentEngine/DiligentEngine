namespace Diligent.Sprites.Resource;

using System;
using System.Collections.Generic;
using Diligent.Resource;
using Diligent.Textures.Resource;

/// A sheet's texture with its named frames and clips, as a sprite draws and an animator plays
/// them. The texture is held through the manager, so it is whatever the sheet's current product
/// is, and null while it loads.
public sealed class SpriteAtlas : IDisposable
{
    private readonly Dictionary<string, int> m_frameIndex = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SpriteClip> m_clips = new(StringComparer.Ordinal);
    private readonly List<SpriteFrame> m_frames;
    private readonly List<SpriteClip> m_clipList;
    private readonly int m_sheetWidth;
    private readonly int m_sheetHeight;
    private Proxy<Texture> m_texture;

    /// Takes the source's lists. `texture` is retained until Dispose.
    public SpriteAtlas(SpriteAtlasSource source, Proxy<Texture> texture)
    {
        ArgumentNullException.ThrowIfNull(source);

        TextureId = source.TextureId;
        m_sheetWidth = source.SheetWidth;
        m_sheetHeight = source.SheetHeight;
        PixelsPerUnit = (source.PixelsPerUnit > 0.0f) ? source.PixelsPerUnit : 100.0f;
        m_frames = source.Frames;
        m_clipList = source.Clips;
        for (int i = 0; i < m_frames.Count; i++)
        {
            m_frameIndex.TryAdd(m_frames[i].Name, i);
        }

        foreach (SpriteClip clip in m_clipList)
        {
            m_clips.TryAdd(clip.Name, clip);
        }

        m_texture = texture;
        m_texture.Retain();
    }

    public Guid TextureId { get; }

    public float PixelsPerUnit { get; }

    /// Null until the sheet's texture has loaded.
    public Texture? Texture => m_texture.Get;

    /// As cooked, else the texture's, else nought while it loads.
    public int SheetWidth => (m_sheetWidth > 0) ? m_sheetWidth : (int)(Texture?.Width ?? 0);

    public int SheetHeight => (m_sheetHeight > 0) ? m_sheetHeight : (int)(Texture?.Height ?? 0);

    public IReadOnlyList<SpriteFrame> Frames => m_frames;

    public IReadOnlyList<SpriteClip> Clips => m_clipList;

    /// Null for a name the sheet does not have.
    public SpriteFrame? FindFrame(string name) =>
        m_frameIndex.TryGetValue(name, out int index) ? m_frames[index] : null;

    public SpriteClip? FindClip(string name) => m_clips.GetValueOrDefault(name);

    public void Dispose() => m_texture.Forget();
}
