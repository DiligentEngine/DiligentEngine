using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.RenderGraph;
using Diligent.RHI;

namespace Diligent.Render;

/// GPU picking: which entity is under a pixel, or inside a rect, of a view, answered by the GPU.
///
/// A pick is an ON REQUEST pass. The requesting view's draw list is re-emitted through each
/// renderer's ResolvePickIds, the depth only caster path with an id writing fragment, into a tiny
/// RG32Uint target the size of the requested rect: the camera projection is CROPPED so the rect
/// fills the whole target, and a click renders a one texel target, vertex work only. Its own depth
/// keeps the nearest surface per texel. x is the entity index plus one, nought being nothing, and y
/// the generation, so a hit resolves to an exact EntityHandle. The target is copied into a GpuToCpu
/// buffer by a graph copy pass and mapped once the device ring has LEFT and RETURNED to the
/// submitting slot, the same retire rule the thumbnail stage uses: never a WaitIdle, never a stall.
///
/// Keyed by the opaque viewport key a RenderScene call carries, so a request binds to the view of
/// one viewport: a split screen, a camera preview inset or a thumbnail never answers it. The key is
/// an OBJECT where the Beef took `void*`, as every other opaque key in this port is: a C# viewport
/// has no address to hand out, and what is wanted of it is an identity.
public sealed class PickSystem : IDisposable
{
    public const uint InvalidRequest = 0;
    public const TextureFormat IdFormat = TextureFormat.RG32Uint;
    public const uint TexelBytes = 8;

    /// Texture to buffer copies: the row pitch WebGPU and D3D12 require.
    public const uint RowAlignment = 256;

    /// A request that no view renders within this many frames completes as not rendered, so a
    /// hidden viewport never leaves its requester polling forever.
    public const uint ExpireFrames = 32;

    private readonly IDevice m_device;
    private readonly List<Slot> m_slots = [];
    private uint m_nextId = 1;

    public PickSystem(IDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);
        m_device = device;
    }

    /// Clamps a rect to the viewport; false when nothing is left, the rect being fully outside or
    /// empty.
    public static bool ClampRect(ref PickRect rect, uint viewportWidth, uint viewportHeight)
    {
        if ((viewportWidth == 0) || (viewportHeight == 0) || (rect.Width == 0)
            || (rect.Height == 0))
        {
            return false;
        }

        long x0 = System.Math.Max((long)rect.X, 0);
        long y0 = System.Math.Max((long)rect.Y, 0);
        long x1 = System.Math.Min(rect.X + (long)rect.Width, viewportWidth);
        long y1 = System.Math.Min(rect.Y + (long)rect.Height, viewportHeight);
        if ((x1 <= x0) || (y1 <= y0))
        {
            return false;
        }

        rect.X = (int)x0;
        rect.Y = (int)y0;
        rect.Width = (uint)(x1 - x0);
        rect.Height = (uint)(y1 - y0);
        return true;
    }

    /// A projection whose clip space is the pixel rect of a viewportWidth by viewportHeight view:
    /// the rect's centre maps to NDC nought and its edges to plus and minus one, so rendering with
    /// it into a rect sized target reproduces exactly those pixels of the full view. Depth is
    /// untouched, same near and far, same convention. Row vectors: clip is p * view * result.
    public static Float4x4 CropProjectionToRect(Float4x4 projection, PickRect rect,
        uint viewportWidth, uint viewportHeight)
    {
        if ((viewportWidth == 0) || (viewportHeight == 0) || (rect.Width == 0)
            || (rect.Height == 0))
        {
            return projection;
        }

        float fullW = viewportWidth;
        float fullH = viewportHeight;

        // The rect's centre in pixels, then in NDC: x right, y UP, pixel row nought the top.
        float cx = rect.X + (rect.Width * 0.5f);
        float cy = rect.Y + (rect.Height * 0.5f);
        float ndcCx = (2.0f * cx / fullW) - 1.0f;
        float ndcCy = 1.0f - (2.0f * cy / fullH);
        float sx = fullW / rect.Width;
        float sy = fullH / rect.Height;

        // clip' = clip * crop: x' = sx * x - sx * ndcCx * w, y likewise, z and w untouched.
        // Scaling x and y and adding multiples of w commutes with the perspective divide, so the
        // divided result is exactly the NDC remap (ndc - centre) * scale.
        Float4x4 crop = Float4x4.Identity();
        crop.M[0][0] = sx;
        crop.M[1][1] = sy;
        crop.M[3][0] = -sx * ndcCx;
        crop.M[3][1] = -sy * ndcCy;
        return projection * crop;
    }

    public static uint RowStride(uint width)
    {
        uint tight = width * TexelBytes;
        return (tight + (RowAlignment - 1)) & ~(RowAlignment - 1);
    }

    /// Decodes `height` rows of `width` RG32Uint texels, the rows `rowStrideBytes` apart, into
    /// unique hits, skipping the background, whose x is nought.
    ///
    /// Takes a span where the Beef took a `uint8*`: the length is then the caller's to state, and
    /// the Beef's null check becomes an empty check.
    public static void DecodeTexels(ReadOnlySpan<byte> rows, uint width, uint height,
        uint rowStrideBytes, List<PickHit> outHits)
    {
        ArgumentNullException.ThrowIfNull(outHits);

        outHits.Clear();
        if (rows.IsEmpty || (width == 0) || (height == 0))
        {
            return;
        }

        for (uint y = 0; y < height; y++)
        {
            ReadOnlySpan<byte> row = rows[(int)(y * rowStrideBytes)..];
            for (uint x = 0; x < width; x++)
            {
                ReadOnlySpan<byte> texel = row[(int)(x * TexelBytes)..];
                uint indexPlusOne = System.Runtime.InteropServices.MemoryMarshal.Read<uint>(texel);
                if (indexPlusOne == 0)
                {
                    // The clear: nothing.
                    continue;
                }

                uint generation =
                    System.Runtime.InteropServices.MemoryMarshal.Read<uint>(texel[4..]);
                PickHit hit = new PickHit(indexPlusOne - 1, generation);
                bool seen = false;
                foreach (PickHit h in outHits)
                {
                    if ((h.EntityIndex == hit.EntityIndex) && (h.Generation == hit.Generation))
                    {
                        seen = true;
                        break;
                    }
                }

                if (!seen)
                {
                    outHits.Add(hit);
                }
            }
        }
    }

    /// Asks for the ids inside `rect` of the view that renders with `viewportKey`. The rect is
    /// clamped when the view declares; one that clamps to nothing completes with no hits.
    public uint Request(object? viewportKey, PickRect rect)
    {
        Slot slot = Acquire();
        slot.State = SlotState.Requested;
        slot.Id = m_nextId++;
        if (m_nextId == InvalidRequest)
        {
            // Wrapped: nought stays the invalid id.
            m_nextId = 1;
        }

        slot.ViewportKey = viewportKey;
        slot.Rect = rect;
        slot.SubmittedIndex = 0;
        slot.SawOtherIndex = false;
        slot.Rendered = false;
        slot.Age = 0;
        slot.Hits.Clear();
        return slot.Id;
    }

    /// Polls a request: true once, the hits moving into `outResult`, after which the id is
    /// forgotten.
    public bool TryTakeResult(uint id, PickResult outResult)
    {
        ArgumentNullException.ThrowIfNull(outResult);

        Slot? slot = Find(id);
        if ((slot == null) || (slot.State != SlotState.Ready))
        {
            return false;
        }

        outResult.Id = id;
        outResult.Rendered = slot.Rendered;
        outResult.Hits.Clear();
        outResult.Hits.AddRange(slot.Hits);
        slot.Hits.Clear();
        slot.State = SlotState.Free;
        slot.Id = InvalidRequest;
        slot.ViewportKey = null;
        return true;
    }

    public bool IsPending(uint id)
    {
        Slot? slot = Find(id);
        return (slot != null) && (slot.State != SlotState.Ready);
    }

    /// The requests on `viewportKey` still waiting for a render: the passes the next frame
    /// declares.
    public uint PendingCount(object? viewportKey)
    {
        uint n = 0;
        foreach (Slot slot in m_slots)
        {
            if ((slot.State == SlotState.Requested)
                && ReferenceEquals(slot.ViewportKey, viewportKey))
            {
                n++;
            }
        }

        return n;
    }

    /// The requests declared this frame across every view, for the renderers' ring sizing.
    public uint PendingTotal()
    {
        uint n = 0;
        foreach (Slot slot in m_slots)
        {
            if (slot.State == SlotState.Requested)
            {
                n++;
            }
        }

        return n;
    }

    /// Drops every request on `viewportKey`, a viewport closing. An in flight readback still
    /// retires, its result discarded.
    public void Cancel(object? viewportKey)
    {
        foreach (Slot slot in m_slots)
        {
            if (!ReferenceEquals(slot.ViewportKey, viewportKey)
                || (slot.State == SlotState.Free))
            {
                continue;
            }

            if (slot.State == SlotState.AwaitReadback)
            {
                // The copy is in flight: the slot and its buffer stay until it retires, and the
                // decoded result is thrown away then.
                slot.Id = InvalidRequest;
                continue;
            }

            slot.State = SlotState.Free;
            slot.Id = InvalidRequest;
            slot.ViewportKey = null;
            slot.Hits.Clear();
        }
    }

    /// Retires the readbacks whose submission provably completed, the ring having left and returned
    /// to its slot, and decodes them; ages the waiting requests toward expiry.
    public unsafe void BeginFrame(uint frameIndex)
    {
        foreach (Slot slot in m_slots)
        {
            switch (slot.State)
            {
                case SlotState.AwaitReadback:
                    if (frameIndex != slot.SubmittedIndex)
                    {
                        slot.SawOtherIndex = true;
                        break;
                    }

                    if (!slot.SawOtherIndex)
                    {
                        break;
                    }

                    slot.Hits.Clear();
                    if (slot.Buffer.IsValid)
                    {
                        byte* mapped = (byte*)m_device.Map(slot.Buffer);
                        if (mapped != null)
                        {
                            uint stride = RowStride(slot.Rect.Width);
                            DecodeTexels(
                                new ReadOnlySpan<byte>(mapped, (int)(stride * slot.Rect.Height)),
                                slot.Rect.Width, slot.Rect.Height, stride, slot.Hits);
                            m_device.Unmap(slot.Buffer);
                        }
                    }

                    slot.Rendered = true;
                    if (slot.Id == InvalidRequest)
                    {
                        // Cancelled while in flight.
                        slot.State = SlotState.Free;
                        slot.ViewportKey = null;
                        slot.Hits.Clear();
                    }
                    else
                    {
                        slot.State = SlotState.Ready;
                    }

                    break;

                case SlotState.Requested:
                    slot.Age++;
                    if (slot.Age > ExpireFrames)
                    {
                        slot.Rendered = false;
                        slot.Hits.Clear();
                        slot.State = SlotState.Ready;
                    }

                    break;

                case SlotState.Free:
                case SlotState.Ready:
                default:
                    break;
            }
        }
    }

    /// Declares one pick pass and one readback copy per request pending on `viewportKey`, for the
    /// view whose camera is (`view`, `projection`) over a viewportWidth by viewportHeight viewport.
    /// `record` runs inside each pass with `viewContext` handed back to it. Answers how many were
    /// declared.
    public uint DeclarePasses(Diligent.RenderGraph.RenderGraph graph, object? viewportKey,
        Float4x4 view, Float4x4 projection, uint viewportWidth, uint viewportHeight,
        TextureFormat depthFormat, uint frameIndex, PickRecordDelegate? record,
        object? viewContext)
    {
        ArgumentNullException.ThrowIfNull(graph);

        if (record == null)
        {
            return 0;
        }

        uint declared = 0;
        foreach (Slot slot in m_slots)
        {
            if ((slot.State != SlotState.Requested)
                || !ReferenceEquals(slot.ViewportKey, viewportKey))
            {
                continue;
            }

            PickRect rect = slot.Rect;
            if (!ClampRect(ref rect, viewportWidth, viewportHeight))
            {
                // Nothing of the rect is inside the view: answered without a pass.
                slot.Rect = rect;
                slot.Hits.Clear();
                slot.Rendered = true;
                slot.State = SlotState.Ready;
                continue;
            }

            uint rowStride = RowStride(rect.Width);
            ulong bytes = (ulong)rowStride * rect.Height;
            if (!EnsureBuffer(slot, bytes))
            {
                slot.Hits.Clear();
                slot.Rendered = false;
                slot.State = SlotState.Ready;
                continue;
            }

            slot.Rect = rect;

            Float4x4 cropped =
                CropProjectionToRect(projection, rect, viewportWidth, viewportHeight);
            Float4x4 viewProj = view * cropped;

            RGTextureDesc idDesc = new RGTextureDesc(IdFormat, rect.Width, rect.Height)
            {
                Usage = TextureUsage.RenderTarget | TextureUsage.CopySrc,
            };
            RGHandle ids = graph.CreateTransient("pick.ids", idDesc);
            RGTextureDesc depthDesc = new RGTextureDesc(depthFormat, rect.Width, rect.Height)
            {
                Usage = TextureUsage.DepthStencil,
            };
            RGHandle depth = graph.CreateTransient("pick.depth", depthDesc);
            RGHandle readback = graph.ImportBuffer("pick.readback", slot.Buffer);

            uint width = rect.Width;
            uint height = rect.Height;
            _ = graph.AddRenderPass("pick.ids", builder =>
            {
                // A uint target: the clear's float zeros are the integer nought, no entity.
                _ = builder.SetColorTarget(0, ids, LoadOp.Clear, StoreOp.Store,
                    new ClearColor(0, 0, 0, 0));
                _ = builder.SetDepthTarget(depth, LoadOp.Clear, StoreOp.DontCare);
                _ = builder.SetViewport(0, 0, width, height);
                _ = builder.NeverCull();
                _ = builder.SetExecute(pass => record(pass, viewProj, rect, viewContext));
            });

            BufferHandle buffer = slot.Buffer;
            _ = graph.AddCopyPass("pick.readback", builder =>
            {
                _ = builder.CopySrc(ids);
                _ = builder.CopyDst(readback);
                _ = builder.NeverCull();
                _ = builder.SetCopyExecute(encoder =>
                {
                    TextureHandle src = graph.GetTexture(ids);
                    if (!src.IsValid || !buffer.IsValid)
                    {
                        return;
                    }

                    BufferTextureCopyRegion region = new BufferTextureCopyRegion
                    {
                        BytesPerRow = rowStride,
                        RowsPerImage = height,
                        TextureExtent = new Extent3D(width, height, 1),
                    };
                    encoder.CopyTextureToBuffer(src, buffer, region);
                });
            });

            slot.State = SlotState.AwaitReadback;
            slot.SubmittedIndex = frameIndex;
            slot.SawOtherIndex = false;
            declared++;
        }

        return declared;
    }

    /// DISPOSABLE where the Beef had a destructor: this is a teardown, the owner having waited the
    /// device idle, so the buffers are freed directly.
    public void Dispose()
    {
        foreach (Slot slot in m_slots)
        {
            if (slot.Buffer.IsValid)
            {
                BufferHandle buffer = slot.Buffer;
                m_device.DestroyBuffer(ref buffer);
                slot.Buffer = buffer;
            }
        }
    }

    private Slot? Find(uint id)
    {
        if (id == InvalidRequest)
        {
            return null;
        }

        foreach (Slot slot in m_slots)
        {
            if ((slot.State != SlotState.Free) && (slot.Id == id))
            {
                return slot;
            }
        }

        return null;
    }

    private Slot Acquire()
    {
        foreach (Slot slot in m_slots)
        {
            if (slot.State == SlotState.Free)
            {
                return slot;
            }
        }

        Slot fresh = new Slot();
        m_slots.Add(fresh);
        return fresh;
    }

    private bool EnsureBuffer(Slot slot, ulong bytes)
    {
        if (slot.Buffer.IsValid && (slot.Capacity >= bytes))
        {
            return true;
        }

        ReleaseBuffer(slot);
        BufferDesc desc = new BufferDesc
        {
            Size = bytes,
            Usage = BufferUsage.CopyDst,
            Memory = MemoryLocation.GpuToCpu,
            Label = "pick.readback",
        };

        if (!m_device.CreateBuffer(desc).TryGetValue(out BufferHandle buffer))
        {
            slot.Buffer = BufferHandle.Invalid;
            slot.Capacity = 0;
            return false;
        }

        slot.Buffer = buffer;
        slot.Capacity = bytes;
        return true;
    }

    private void ReleaseBuffer(Slot slot)
    {
        if (!slot.Buffer.IsValid)
        {
            return;
        }

        BufferHandle buffer = slot.Buffer;
        m_device.DestroyBuffer(ref buffer);
        slot.Buffer = buffer;
        slot.Capacity = 0;
    }

    private enum SlotState : byte
    {
        Free,

        /// Waiting for its view to render.
        Requested,

        /// The copy was submitted on SubmittedIndex.
        AwaitReadback,

        /// Decoded, waiting for TryTakeResult.
        Ready,
    }

    private sealed class Slot
    {
        public SlotState State = SlotState.Free;
        public uint Id = InvalidRequest;
        public object? ViewportKey;
        public PickRect Rect = new PickRect();
        public BufferHandle Buffer = BufferHandle.Invalid;
        public ulong Capacity;
        public uint SubmittedIndex;
        public bool SawOtherIndex;
        public bool Rendered;
        public uint Age;

        public List<PickHit> Hits { get; } = [];
    }
}
