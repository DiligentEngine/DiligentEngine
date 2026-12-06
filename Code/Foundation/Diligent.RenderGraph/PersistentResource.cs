using System.Collections.Generic;
using Diligent.RHI;

namespace Diligent.RenderGraph;

/// A resource that survives from one frame to the next, with its state tracked across them.
///
/// EXTERNALLY OWNED: the graph never creates or destroys these, only reads and writes them. The
/// ping pong variant carries two slots, this frame's and last frame's, which is what a temporal
/// effect reads its history out of.
public sealed class PersistentResource
{
    /// The current slot and one previous.
    public const int SlotCount = 2;

    private readonly TextureHandle[] m_textures = new TextureHandle[SlotCount];
    private readonly TextureViewHandle[] m_views = new TextureViewHandle[SlotCount];
    private readonly bool m_isPingPong;
    private int m_currentIndex;

    public PersistentResource(TextureHandle texture, TextureViewHandle view)
    {
        m_textures[0] = texture;
        m_textures[1] = TextureHandle.Invalid;
        m_views[0] = view;
        m_views[1] = TextureViewHandle.Invalid;
    }

    /// The ping pong, or double buffered, variant.
    public PersistentResource(TextureHandle first, TextureHandle second,
        TextureViewHandle firstView, TextureViewHandle secondView)
    {
        m_isPingPong = true;
        m_textures[0] = first;
        m_textures[1] = second;
        m_views[0] = firstView;
        m_views[1] = secondView;
    }

    /// Cross frame tracking the graph reads and writes. It survives a reset, which is the point of
    /// the resource.
    public bool FirstFrame { get; set; } = true;

    public ResourceState LastKnownState { get; set; } = ResourceState.Undefined;

    /// Non empty when the resource ended a frame in a NON UNIFORM state, meaning its subresources
    /// disagree. Otherwise the single state above is the whole answer.
    public List<ResourceState> SubresourceStates { get; } = [];

    public TextureHandle CurrentTexture => m_textures[m_currentIndex];

    public TextureViewHandle CurrentView => m_views[m_currentIndex];

    /// Last frame's slot, or this frame's when there is only one: a single buffered history reads
    /// what it is about to overwrite, which is the caller's business rather than a reason to
    /// answer null.
    public TextureHandle PreviousTexture => m_isPingPong
        ? m_textures[(m_currentIndex + SlotCount - 1) % SlotCount]
        : m_textures[m_currentIndex];

    public TextureViewHandle PreviousView => m_isPingPong
        ? m_views[(m_currentIndex + SlotCount - 1) % SlotCount]
        : m_views[m_currentIndex];

    public bool IsPingPong => m_isPingPong;

    public void Swap()
    {
        if (m_isPingPong)
        {
            m_currentIndex = (m_currentIndex + 1) % SlotCount;
        }
    }

    /// Re-points the active slot, which is what a resize does after the external texture is
    /// recreated.
    public void UpdateTexture(TextureHandle texture, TextureViewHandle view)
    {
        m_textures[m_currentIndex] = texture;
        m_views[m_currentIndex] = view;
    }
}
