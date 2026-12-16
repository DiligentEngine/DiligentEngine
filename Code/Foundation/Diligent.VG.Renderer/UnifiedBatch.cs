using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using static Diligent.Core.Math;

namespace Diligent.VG.Renderer;

/// A batch rebuilt for the unified pipeline: the runs of commands that pipeline can draw together
/// joined into one draw each.
///
/// The batch's vertices are used as they are, and everything a command's pipeline, texture, clip or
/// box said is moved beside them: a key per vertex, and records for what a key only points to. The
/// order of drawing never changes, so two commands join only when nothing lies between them.
///
/// Built when its batch changes and kept while the batch is drawn.
internal sealed class UnifiedBatch
{
    /// The records one analytic box takes, as vg_unified.ps reads them.
    private const int BoxRecords = 7;

    // What it was built from. Appending to a batch changes its counts and not its revision.
    private ulong m_revision;
    private int m_vertexCount;
    private int m_indexCount;
    private int m_boxVertexCount;
    private int m_commandCount;
    private uint m_width;
    private uint m_height;

    private Float4 m_clip;
    private uint m_clipRecord;
    private Color m_authored;
    private Float4 m_decoded;

    public UnifiedBatch(VGBatch source)
    {
        Source = source;
    }

    public VGBatch Source { get; }

    /// The Prepare that last used it.
    public ulong LastUsed { get; set; }

    /// Vertices after the batch's own: the boxes' corners, and a copy of any vertex shared by two
    /// commands that are shaded differently.
    public List<VGVertex> ExtraVertices { get; } = [];

    /// One per vertex, the batch's own and then the extra ones.
    public List<UnifiedVertexKey> Keys { get; } = [];

    public List<uint> Indices { get; } = [];

    /// What the keys point to. The first stands for no clip.
    public List<Float4> Records { get; } = [];

    public List<UnifiedDraw> Draws { get; } = [];

    /// The commands left out because their clip leaves nothing of the target.
    public int ClippedOut { get; private set; }

    /// Whether the unified pipeline can draw `command`: an ordinary fill whose texture is its own
    /// (a layer's composite samples a target made while rendering), clamped as images are.
    public static bool CanDraw(VGCommand command, int textureCount)
    {
        // Neither samples a texture.
        if ((command.DrawMode == VGDrawMode.Box) || (command.DrawMode == VGDrawMode.BoxShadow))
        {
            return true;
        }

        if ((command.FillPhase != VGFillPhase.Direct)
            || (command.GradientSpread != VGGradientSpread.Pad)
            || (command.TextureIndex >= textureCount))
        {
            return false;
        }

        return (command.DrawMode == VGDrawMode.Default)
            || (command.DrawMode == VGDrawMode.DistanceField)
            || ((command.DrawMode == VGDrawMode.Layer) && (command.CompositeLayer < 0));
    }

    /// Rebuilds it when its batch has changed, or is drawn at another size. `encoded` is a canvas
    /// that blends encoded values, whose colours stay as authored.
    public void Update(uint width, uint height, bool encoded)
    {
        VGBatch batch = Source;
        if ((m_revision == batch.Revision) && (m_vertexCount == batch.Vertices.Count)
            && (m_indexCount == batch.Indices.Count)
            && (m_boxVertexCount == batch.BoxVertices.Count)
            && (m_commandCount == batch.Commands.Count) && (m_width == width)
            && (m_height == height))
        {
            return;
        }

        m_revision = batch.Revision;
        m_vertexCount = batch.Vertices.Count;
        m_indexCount = batch.Indices.Count;
        m_boxVertexCount = batch.BoxVertices.Count;
        m_commandCount = batch.Commands.Count;
        m_width = width;
        m_height = height;

        ExtraVertices.Clear();
        Indices.Clear();
        Records.Clear();
        Draws.Clear();
        ClippedOut = 0;
        m_clip = default;
        m_clipRecord = 0;

        // Never read: a key that names the first record is not clipped.
        Records.Add(m_clip);
        m_authored = default;
        m_decoded = default;

        CollectionsMarshal.SetCount(Keys, batch.Vertices.Count);
        CollectionsMarshal.AsSpan(Keys).Fill(UnifiedVertexKey.None);

        foreach (VGCommand command in batch.Commands)
        {
            if (command.IndexCount == 0)
            {
                continue;
            }

            if (CanDraw(command, batch.Textures.Count))
            {
                Append(command, encoded);
            }
            else
            {
                AppendSeparate(command);
            }
        }
    }

    private void AppendSeparate(VGCommand command)
    {
        int start = Indices.Count;
        Indices.AddRange(CollectionsMarshal.AsSpan(Source.Indices)
            .Slice(command.StartIndex, command.IndexCount));
        command.StartIndex = start;
        Draws.Add(new UnifiedDraw { Command = command, Textures = new UnifiedTextures() });
    }

    private void Append(VGCommand command, bool encoded)
    {
        if (!TryGetClipRecord(command, out uint clip, out Rectangle bounds))
        {
            ClippedOut++;
            return;
        }

        uint mode = command.DrawMode switch
        {
            VGDrawMode.DistanceField => UnifiedVertexKey.DistanceField,
            VGDrawMode.Layer => UnifiedVertexKey.Premultiplied,
            VGDrawMode.BoxShadow => UnifiedVertexKey.Shadow,
            VGDrawMode.Box => UnifiedVertexKey.AnalyticBox,
            _ => UnifiedVertexKey.Texture,
        };

        // A box or a shadow names whatever texture was current, which neither samples; index zero
        // is white by the batch's convention.
        bool sampled = (mode != UnifiedVertexKey.AnalyticBox) && (mode != UnifiedVertexKey.Shadow)
            && (command.TextureIndex > 0);
        ref UnifiedDraw draw = ref DrawFor(command, bounds, sampled ? command.TextureIndex : -1,
            out uint slot);

        int start = Indices.Count;
        if (mode == UnifiedVertexKey.AnalyticBox)
        {
            AppendBoxes(command, clip, bounds, encoded);
        }
        else
        {
            // Geometry that lies inside its clip needs none: most does, and the test is per pixel.
            uint needed = ((clip == 0) || Inside(command, bounds)) ? 0 : clip;
            AppendIndexed(command, UnifiedVertexKey.For(mode, slot, needed, 0));
        }

        draw.Command.IndexCount += Indices.Count - start;
    }

    /// The last draw when `command` can join it, or a new one. `slot` is where `texture` is (-1
    /// samples none). The draw's scissor holds `bounds`, the command's clip, and every other's: the
    /// shader clips each to its own, and the scissor spares it the pixels outside them all.
    private ref UnifiedDraw DrawFor(VGCommand command, Rectangle bounds, int texture,
        out uint slot)
    {
        slot = UnifiedVertexKey.NoTexture;
        bool stencil = command.ClipMode == VGClipMode.Stencil;
        if (Draws.Count > 0)
        {
            ref UnifiedDraw last = ref CollectionsMarshal.AsSpan(Draws)[^1];
            if (last.IsUnified && (last.Command.Layer == command.Layer)
                && (last.Command.BlendMode == command.BlendMode)
                && ((last.Command.ClipMode == VGClipMode.Stencil) == stencil)
                && ((texture < 0) || last.Textures.TryAdd(texture, out slot)))
            {
                last.Command.ClipRect = Union(last.Command.ClipRect, bounds);
                return ref last;
            }
        }

        UnifiedDraw draw = new UnifiedDraw
        {
            Command = new VGCommand
            {
                ClipRect = bounds,
                Scissored = true,
                StartIndex = Indices.Count,
                Layer = command.Layer,
                BlendMode = command.BlendMode,
                ClipMode = stencil ? VGClipMode.Stencil : VGClipMode.Scissor,
            },
            Textures = new UnifiedTextures(),
            IsUnified = true,
        };

        slot = UnifiedVertexKey.NoTexture;
        if (texture >= 0)
        {
            _ = draw.Textures.TryAdd(texture, out slot);
        }

        Draws.Add(draw);
        return ref CollectionsMarshal.AsSpan(Draws)[^1];
    }

    private bool Inside(VGCommand command, Rectangle bounds)
    {
        ReadOnlySpan<uint> indices = CollectionsMarshal.AsSpan(Source.Indices)
            .Slice(command.StartIndex, command.IndexCount);
        ReadOnlySpan<VGVertex> vertices = CollectionsMarshal.AsSpan(Source.Vertices);
        float right = bounds.X + bounds.Width;
        float bottom = bounds.Y + bounds.Height;
        foreach (uint index in indices)
        {
            Float2 at = vertices[(int)index].Position;
            if ((at.X < bounds.X) || (at.Y < bounds.Y) || (at.X > right) || (at.Y > bottom))
            {
                return false;
            }
        }

        return true;
    }

    private void AppendIndexed(VGCommand command, UnifiedVertexKey key)
    {
        ReadOnlySpan<uint> source = CollectionsMarshal.AsSpan(Source.Indices)
            .Slice(command.StartIndex, command.IndexCount);
        int start = Indices.Count;
        CollectionsMarshal.SetCount(Indices, start + source.Length);
        Span<uint> indices = CollectionsMarshal.AsSpan(Indices)[start..];
        Span<UnifiedVertexKey> keys = CollectionsMarshal.AsSpan(Keys);
        for (int i = 0; i < source.Length; i++)
        {
            uint index = source[i];
            ref UnifiedVertexKey held = ref keys[(int)index];
            if (held == UnifiedVertexKey.None)
            {
                held = key;
            }
            else if (held != key)
            {
                // Another command's already: this one draws a copy of its own.
                ExtraVertices.Add(Source.Vertices[(int)index]);
                index = (uint)Keys.Count;
                Keys.Add(key);
                keys = CollectionsMarshal.AsSpan(Keys);
            }

            indices[i] = index;
        }
    }

    /// Boxes, which the batch holds as six whole vertices each: four corners, two triangles and one
    /// set of records instead. An upright box is cut to its clip here, so the shader need not test
    /// each pixel of it; a turned one is left to the shader.
    private void AppendBoxes(VGCommand command, uint clip, Rectangle bounds, bool encoded)
    {
        Span<VGVertex> corners = stackalloc VGVertex[4];
        ReadOnlySpan<VGBoxVertex> boxes = CollectionsMarshal.AsSpan(Source.BoxVertices)
            .Slice(command.StartIndex, command.IndexCount);
        for (int i = 0; i + 6 <= boxes.Length; i += 6)
        {
            // The two triangles are corners 0, 1, 2 and 0, 2, 3.
            ref readonly VGBoxVertex box = ref boxes[i];
            corners[0] = Corner(boxes[i]);
            corners[1] = Corner(boxes[i + 1]);
            corners[2] = Corner(boxes[i + 2]);
            corners[3] = Corner(boxes[i + 5]);
            bool upright = (corners[0].Position.Y == corners[1].Position.Y)
                && (corners[1].Position.X == corners[2].Position.X)
                && (corners[2].Position.Y == corners[3].Position.Y)
                && (corners[3].Position.X == corners[0].Position.X);
            if ((clip != 0) && upright && !TryCut(corners, bounds))
            {
                continue;
            }

            UnifiedVertexKey key = UnifiedVertexKey.For(UnifiedVertexKey.AnalyticBox,
                UnifiedVertexKey.NoTexture, upright ? 0 : clip, (uint)Records.Count);
            CollectionsMarshal.SetCount(Records, Records.Count + BoxRecords);
            Span<Float4> records = CollectionsMarshal.AsSpan(Records)[^BoxRecords..];
            records[0] = new Float4(box.HalfSize.X, box.HalfSize.Y, 0.0f, 0.0f);
            records[1] = box.Radii;
            records[2] = box.Borders;
            records[3] = Decoded(box.BorderTop, encoded);
            records[4] = Decoded(box.BorderRight, encoded);
            records[5] = Decoded(box.BorderBottom, encoded);
            records[6] = Decoded(box.BorderLeft, encoded);

            uint first = (uint)Keys.Count;
            ExtraVertices.AddRange((ReadOnlySpan<VGVertex>)corners);
            Keys.Add(key);
            Keys.Add(key);
            Keys.Add(key);
            Keys.Add(key);
            Indices.AddRange(
                (ReadOnlySpan<uint>)[first, first + 1, first + 2, first, first + 2, first + 3]);
        }
    }

    private static float Largest(Float4 v) => Max(Max(v.X, v.Y), Max(v.Z, v.W));

    /// A box's corner as vg_unified.ps reads it: the box-local point, the fill, and in Effect how
    /// far from the centre there is only fill.
    private static VGVertex Corner(in VGBoxVertex box)
    {
        float edge = Max(Largest(box.Radii), Largest(box.Borders));
        return new VGVertex
        {
            Position = box.Position,
            TexCoord = box.Local,
            Color = box.Fill,
            Effect = new Float2(box.HalfSize.X - edge, box.HalfSize.Y - edge),
        };
    }

    /// Cuts an upright box's quad to `bounds`, its box-local points with it; false when nothing is
    /// left.
    private static bool TryCut(Span<VGVertex> corners, Rectangle bounds)
    {
        Float2 from = corners[0].Position;
        Float2 to = corners[2].Position;
        Float2 localFrom = corners[0].TexCoord;
        Float2 localTo = corners[2].TexCoord;
        Float2 size = new Float2(to.X - from.X, to.Y - from.Y);
        if ((size.X == 0.0f) || (size.Y == 0.0f))
        {
            return false;
        }

        // A mirrored box's corners run the other way, which clamping each one allows for.
        float x0 = Clamp(from.X, bounds.X, bounds.X + bounds.Width);
        float x1 = Clamp(to.X, bounds.X, bounds.X + bounds.Width);
        float y0 = Clamp(from.Y, bounds.Y, bounds.Y + bounds.Height);
        float y1 = Clamp(to.Y, bounds.Y, bounds.Y + bounds.Height);
        if ((x0 == x1) || (y0 == y1))
        {
            return false;
        }

        float perX = (localTo.X - localFrom.X) / size.X;
        float perY = (localTo.Y - localFrom.Y) / size.Y;
        float u0 = localFrom.X + ((x0 - from.X) * perX);
        float u1 = localFrom.X + ((x1 - from.X) * perX);
        float v0 = localFrom.Y + ((y0 - from.Y) * perY);
        float v1 = localFrom.Y + ((y1 - from.Y) * perY);

        corners[0] = corners[0] with
        {
            Position = new Float2(x0, y0),
            TexCoord = new Float2(u0, v0),
        };

        corners[1] = corners[1] with
        {
            Position = new Float2(x1, y0),
            TexCoord = new Float2(u1, v0),
        };

        corners[2] = corners[2] with
        {
            Position = new Float2(x1, y1),
            TexCoord = new Float2(u1, v1),
        };

        corners[3] = corners[3] with
        {
            Position = new Float2(x0, y1),
            TexCoord = new Float2(u0, v1),
        };

        return true;
    }

    /// A colour as the target blends it. Remembers the last one, as a box's sides mostly share one.
    private Float4 Decoded(Color color, bool encoded)
    {
        if (encoded)
        {
            return new Float4(color.R, color.G, color.B, color.A);
        }

        if (color != m_authored)
        {
            Color linear = ToLinear(color);
            m_authored = color;
            m_decoded = new Float4(linear.R, linear.G, linear.B, linear.A);
        }

        return m_decoded;
    }

    private static Rectangle Union(Rectangle a, Rectangle b)
    {
        float x = Min(a.X, b.X);
        float y = Min(a.Y, b.Y);
        return new Rectangle(x, y, Max(a.X + a.Width, b.X + b.Width) - x,
            Max(a.Y + a.Height, b.Y + b.Height) - y);
    }

    /// The record of `command`'s rectangle clip and the part of the canvas it leaves; false when
    /// that is nothing. On whole pixels as VGRenderer.ComputeScissor has it, in canvas coordinates:
    /// a layer's origin is on a whole pixel too, so the pixels are the same inside one.
    private bool TryGetClipRecord(VGCommand command, out uint record, out Rectangle bounds)
    {
        record = 0;
        bounds = new Rectangle(0.0f, 0.0f, m_width, m_height);
        bool clipped = (command.ClipMode == VGClipMode.Scissor)
            || ((command.ClipMode == VGClipMode.Stencil) && command.Scissored);
        if (!clipped)
        {
            return true;
        }

        Rectangle rect = command.ClipRect;
        Float4 clip = new Float4(Ceil(rect.X), Ceil(rect.Y), Floor(rect.X + rect.Width),
            Floor(rect.Y + rect.Height));
        if ((clip.Z <= clip.X) || (clip.W <= clip.Y) || (clip.Z <= 0.0f) || (clip.W <= 0.0f)
            || (clip.X >= m_width) || (clip.Y >= m_height))
        {
            return false;
        }

        // One that holds the canvas clips nothing the target's edges do not.
        if ((clip.X <= 0.0f) && (clip.Y <= 0.0f) && (clip.Z >= m_width) && (clip.W >= m_height))
        {
            return true;
        }

        float left = Max(clip.X, 0.0f);
        float top = Max(clip.Y, 0.0f);
        bounds = new Rectangle(left, top, Min(clip.Z, m_width) - left,
            Min(clip.W, m_height) - top);
        if (!clip.Equals(m_clip))
        {
            m_clip = clip;
            m_clipRecord = (uint)Records.Count;
            Records.Add(clip);
        }

        record = m_clipRecord;
        return true;
    }
}
