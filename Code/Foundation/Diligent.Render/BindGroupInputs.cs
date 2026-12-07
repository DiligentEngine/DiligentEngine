using System;
using System.Runtime.CompilerServices;
using Diligent.RHI;

namespace Diligent.Render;

/// What a bind group was built from: each view it binds that can change between frames, with its
/// texture's generation, and the one buffer it binds that can (a scene's sky lighting, with its
/// context's generation; none by default).
///
/// A group is only still right while EVERY view it binds is the same view of the same texture: the
/// render graph's pool hands transients out per frame, and a pooled view can come back over another
/// texture (its generation tells). A destroyed view's handle never names another, so the handle
/// alone tells a new view from an old one. A cache that checked only some of its inputs kept
/// another frame's bound: TAA kept frame 0's motion vectors behind one of its two history
/// textures, and the player's edges flickered every other frame.
///
/// THE SLOT COUNT IS A VALUE, not a type parameter. The Beef made it a const generic
/// (`BindGroupInputs&lt;3&gt;`), which C# has no equivalent of: a type parameter cannot size an
/// inline array. So the storage is the largest count the engine asks for and the count is carried
/// beside it, which costs a comparison in Matches and gives up the compile time separation the
/// Beef had between a three slot cache and a five slot one. Nothing is read past the count, and a
/// count mismatch simply misses, so the loss is a type error the compiler would have caught
/// becoming a cache miss.
public struct BindGroupInputs : IEquatable<BindGroupInputs>
{
    /// The largest count the engine instantiates: SSGI's composite. Every Beef instantiation
    /// across the tree was 1, 3 or 5.
    public const int MaxSlots = 5;

    private ViewSlotArray m_views;
    private GenerationArray m_generations;
    private readonly int m_count;

    public BindGroupInputs(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(count, MaxSlots);

        m_count = count;
        Buffer = BufferHandle.Invalid;
        BufferGeneration = 0;
    }

    public BufferHandle Buffer = BufferHandle.Invalid;

    public ulong BufferGeneration = 0;

    /// How many slots this one carries, which the Beef said in its type.
    public int Count => m_count;

    /// No group can be built while an input is missing.
    public bool Complete
    {
        get
        {
            for (int i = 0; i < m_count; i++)
            {
                if (!m_views[i].IsValid)
                {
                    return false;
                }
            }

            return true;
        }
    }

    public static bool operator ==(BindGroupInputs left, BindGroupInputs right) =>
        left.Equals(right);

    public static bool operator !=(BindGroupInputs left, BindGroupInputs right) =>
        !left.Equals(right);

    public void Set(int slot, TextureViewHandle view, ulong generation)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(slot);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(slot, m_count);

        m_views[slot] = view;
        m_generations[slot] = generation;
    }

    public TextureViewHandle View(int slot) => m_views[slot];

    public ulong Generation(int slot) => m_generations[slot];

    /// The buffer a group binds that can change between frames. Two views of different scenes take
    /// turns on one history texture, so a group built with another scene's sky must miss.
    public void SetBuffer(BufferHandle buffer, ulong generation)
    {
        Buffer = buffer;
        BufferGeneration = generation;
    }

    public bool Matches(BindGroupInputs other)
    {
        if (m_count != other.m_count)
        {
            return false;
        }

        if ((Buffer != other.Buffer) || (BufferGeneration != other.BufferGeneration))
        {
            return false;
        }

        for (int i = 0; i < m_count; i++)
        {
            if ((m_views[i] != other.m_views[i]) || (m_generations[i] != other.m_generations[i]))
            {
                return false;
            }
        }

        return true;
    }

    public bool Equals(BindGroupInputs other) => Matches(other);

    public override bool Equals(object? obj) => (obj is BindGroupInputs other) && Matches(other);

    public override int GetHashCode()
    {
        HashCode hash = default;
        hash.Add(m_count);
        hash.Add(Buffer);
        hash.Add(BufferGeneration);
        for (int i = 0; i < m_count; i++)
        {
            hash.Add(m_views[i]);
            hash.Add(m_generations[i]);
        }

        return hash.ToHashCode();
    }

    [InlineArray(MaxSlots)]
    private struct ViewSlotArray
    {
        private TextureViewHandle m_element;
    }

    [InlineArray(MaxSlots)]
    private struct GenerationArray
    {
        private ulong m_element;
    }
}
