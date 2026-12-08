using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.RenderGraph;
using Diligent.RHI;
using Diligent.Shaders;

namespace Diligent.Render;

/// The GPU side of the debug drawing.
///
/// It owns the font atlas, the per view and frame vertex buffers, and the pipelines, and
/// declares two passes PER VIEW: the world space geometry, and the screen space text and
/// rectangles. Each merges a GLOBAL accumulator, the SCENE's own, and the VIEW's private one,
/// and projects through that view's matrix into its own sub rectangle of the target, which is
/// what keeps two scenes side by side from bleeding into each other.
///
/// The geometry has a depth tested bucket and an overlay one; the screen work is always drawn
/// on top.
///
/// DISPOSABLE where the Beef had a destructor: it owns device resources.
public sealed class DebugDrawPass : IDisposable
{
    private const int MaxGeomFormats = 4;

    private readonly IDevice m_device;
    private readonly ShaderSystem m_shaders;
    private readonly uint m_framesInFlight;

    /// Per (view, frame in flight), however many views a frame has.
    private readonly ViewSlots<Slot> m_slots = new ViewSlots<Slot>();

    /// The staging the declares build into, reused rather than allocated per view.
    private readonly List<DebugVertex> m_geomScratch = [];
    private readonly List<DebugTextVertex> m_screenScratch = [];

    private PipelineLayoutHandle m_geomLayout = PipelineLayoutHandle.Invalid;

    /// The shader grid's push block, read by both stages.
    private PipelineLayoutHandle m_gridLayout = PipelineLayoutHandle.Invalid;
    private PipelineLayoutHandle m_screenLayout = PipelineLayoutHandle.Invalid;
    private BindGroupLayoutHandle m_screenBindGroupLayout = BindGroupLayoutHandle.Invalid;
    private SamplerHandle m_sampler = SamplerHandle.Invalid;

    private TextureHandle m_fontTexture = TextureHandle.Invalid;
    private TextureViewHandle m_fontView = TextureViewHandle.Invalid;
    private BindGroupHandle m_fontBindGroup = BindGroupHandle.Invalid;

    private GeomPipelineArray m_geomPipelines;
    private RenderPipelineHandle m_screenPipeline = RenderPipelineHandle.Invalid;
    private TextureFormat m_screenFormat = TextureFormat.Undefined;
    private ulong m_screenShaderVersion;

    public DebugDrawPass(IDevice device, ShaderSystem shaders, uint framesInFlight)
    {
        ArgumentNullException.ThrowIfNull(device);

        m_device = device;
        m_shaders = shaders;
        m_framesInFlight = (framesInFlight < 1) ? 1 : framesInFlight;
        m_slots.SetFramesInFlight(m_framesInFlight);
    }

    public unsafe Result Initialize()
    {
        // The geometry takes only the view matrix as a push, and no groups at all.
        PushConstantRange[] geomPushes =
        [
            new PushConstantRange
            {
                Stages = RHI.ShaderStage.Vertex,
                Offset = 0,
                Size = (uint)sizeof(DebugGeomPush),

                // With no groups the push block sits at the FIRST space, not the second every
                // other shader uses, so a backend that emulates pushes with a uniform must put
                // it there too.
                BindGroupIndex = 0,
            },
        ];

        PipelineLayoutDesc geomLayoutDesc = new PipelineLayoutDesc
        {
            PushConstantRanges = geomPushes,
        };

        if (!m_device.CreatePipelineLayout(geomLayoutDesc).TryGetValue(out m_geomLayout))
        {
            return ErrorCode.Unknown;
        }

        // The shader grid: the view matrix and its parameters (debug_grid.*.hlsl, GridPush),
        // read by both stages, at the first space like the geometry's.
        PushConstantRange[] gridPushes =
        [
            new PushConstantRange
            {
                Stages = RHI.ShaderStage.Vertex | RHI.ShaderStage.Fragment,
                Offset = 0,
                Size = (uint)sizeof(GridPush),
                BindGroupIndex = 0,
            },
        ];

        PipelineLayoutDesc gridLayoutDesc = new PipelineLayoutDesc
        {
            PushConstantRanges = gridPushes,
        };

        if (!m_device.CreatePipelineLayout(gridLayoutDesc).TryGetValue(out m_gridLayout))
        {
            return ErrorCode.Unknown;
        }

        // The screen work takes the font atlas and its sampler, and the inverse of the
        // viewport's size as a push.
        BindGroupLayoutEntry[] screenEntries =
        [
            BindGroupLayoutEntry.SampledTexture(0, RHI.ShaderStage.Fragment),
            BindGroupLayoutEntry.Sampler(0, RHI.ShaderStage.Fragment),
        ];

        BindGroupLayoutDesc screenBindGroupDesc = new BindGroupLayoutDesc
        {
            Entries = screenEntries,
        };

        if (!m_device.CreateBindGroupLayout(screenBindGroupDesc)
            .TryGetValue(out m_screenBindGroupLayout))
        {
            return ErrorCode.Unknown;
        }

        BindGroupLayoutHandle[] screenLayouts = [m_screenBindGroupLayout];
        PushConstantRange[] screenPushes =
        [
            new PushConstantRange
            {
                Stages = RHI.ShaderStage.Vertex,
                Offset = 0,
                Size = (uint)sizeof(DebugScreenPush),
            },
        ];

        PipelineLayoutDesc screenLayoutDesc = new PipelineLayoutDesc
        {
            BindGroupLayouts = screenLayouts,
            PushConstantRanges = screenPushes,
        };

        if (!m_device.CreatePipelineLayout(screenLayoutDesc).TryGetValue(out m_screenLayout))
        {
            return ErrorCode.Unknown;
        }

        SamplerDesc samplerDesc = new SamplerDesc
        {
            MinFilter = FilterMode.Nearest,
            MagFilter = FilterMode.Nearest,
            AddressU = AddressMode.ClampToEdge,
            AddressV = AddressMode.ClampToEdge,
            AddressW = AddressMode.ClampToEdge,
            Label = "debug.fontSampler",
        };

        if (!m_device.CreateSampler(samplerDesc).TryGetValue(out m_sampler))
        {
            return ErrorCode.Unknown;
        }

        return CreateFontAtlas();
    }

    /// Declares one view's world space geometry: the three accumulators' lines and triangles,
    /// depth tested and overlaid, drawn through the view's matrix into its sub rectangle.
    public unsafe void DeclareGeometry(Diligent.RenderGraph.RenderGraph graph, RGHandle color,
        RGHandle depth, Float4x4 viewProj, DebugDraw? global, DebugDraw? scene,
        DebugDraw? view, TextureFormat colorFormat, TextureFormat depthFormat, int viewportX,
        int viewportY, uint viewportWidth, uint viewportHeight, uint frameIndex, uint viewIndex)
    {
        ArgumentNullException.ThrowIfNull(graph);

        // The four streams pack into ONE buffer, each drawn as its own range.
        m_geomScratch.Clear();

        AppendVertices(m_geomScratch, (global != null) ? global.LineVertices : default,
            (scene != null) ? scene.LineVertices : default,
            (view != null) ? view.LineVertices : default);
        uint overlayLineStart = (uint)m_geomScratch.Count;

        AppendVertices(m_geomScratch,
            (global != null) ? global.OverlayLineVertices : default,
            (scene != null) ? scene.OverlayLineVertices : default,
            (view != null) ? view.OverlayLineVertices : default);
        uint triangleStart = (uint)m_geomScratch.Count;

        AppendVertices(m_geomScratch, (global != null) ? global.TriangleVertices : default,
            (scene != null) ? scene.TriangleVertices : default,
            (view != null) ? view.TriangleVertices : default);
        uint overlayTriangleStart = (uint)m_geomScratch.Count;

        AppendVertices(m_geomScratch,
            (global != null) ? global.OverlayTriangleVertices : default,
            (scene != null) ? scene.OverlayTriangleVertices : default,
            (view != null) ? view.OverlayTriangleVertices : default);
        uint total = (uint)m_geomScratch.Count;

        // The shader grid: the view's own list wins (editor chrome), then the scene's, then the
        // global one.
        GridPlaneDesc? gridDesc = null;
        DebugDraw?[] lists = [view, scene, global];
        foreach (DebugDraw? list in lists)
        {
            if (!gridDesc.HasValue && (list != null))
            {
                gridDesc = list.GridPlane;
            }
        }

        if ((total == 0) && !gridDesc.HasValue)
        {
            return;
        }

        BufferHandle buffer = (total > 0)
            ? UploadGeometry(viewIndex, frameIndex, m_geomScratch) : BufferHandle.Invalid;
        if ((total > 0) && !buffer.IsValid)
        {
            return;
        }

        int pipelines = EnsurePipelines(colorFormat, depthFormat);
        if (pipelines < 0)
        {
            return;
        }

        uint lineCount = overlayLineStart;
        uint overlayLineCount = triangleStart - overlayLineStart;
        uint triangleCount = overlayTriangleStart - triangleStart;
        uint overlayTriangleCount = total - overlayTriangleStart;
        DebugGeomPipelines entry = m_geomPipelines[pipelines];
        bool drawGrid = gridDesc.HasValue && entry.Grid.IsValid;
        GridPush gridPush = new GridPush();
        if (drawGrid)
        {
            GridPlaneDesc g = gridDesc!.Value;
            gridPush.ViewProj = viewProj;
            gridPush.OriginExtent = new Float4(g.Origin.X, g.Origin.Y, g.Origin.Z, g.Extent);
            gridPush.AxisUSpacing = new Float4(g.AxisU.X, g.AxisU.Y, g.AxisU.Z, g.Spacing);
            gridPush.AxisVBlend = new Float4(g.AxisV.X, g.AxisV.Y, g.AxisV.Z, g.Blend);
            gridPush.CameraFade = new Float4(g.CameraPosition.X, g.CameraPosition.Y,
                g.CameraPosition.Z, g.FadeDistance);
        }

        _ = graph.AddRenderPass("debug.geom", builder =>
        {
            _ = builder.SetColorTarget(0, color, LoadOp.Load, StoreOp.Store, ClearColor.Black);

            // Depth TESTED, never sampled, so it is not read as a texture: doing both
            // would put the attachment in two layouts at once.
            _ = builder.SetReadOnlyDepthTarget(depth);
            _ = builder.SetViewport(viewportX, viewportY, viewportWidth, viewportHeight);
            _ = builder.NeverCull();

            _ = builder.SetExecute(encoder =>
            {
                // The grid first, so lines and gizmos draw over it: six vertices, the
                // quad made in the vertex shader from the push block (no vertex buffer).
                if (drawGrid)
                {
                    GridPush push = gridPush;
                    encoder.SetPipeline(entry.Grid);
                    encoder.SetPushConstants(
                        RHI.ShaderStage.Vertex | RHI.ShaderStage.Fragment, 0,
                        (uint)sizeof(GridPush), &push);
                    encoder.Draw(6, 1, 0, 0);
                }

                if (!buffer.IsValid)
                {
                    return;
                }

                encoder.SetVertexBuffer(0, buffer, 0);

                // The pipeline is bound before the push, a push needing a bound layout.
                // All four share the one layout, so pushing the matrix again per
                // stream costs nothing.
                void Draw(RenderPipelineHandle pipeline, uint count, uint first)
                {
                    DebugGeomPush geom = new DebugGeomPush
                    {
                        ViewProj = viewProj,
                    };

                    encoder.SetPipeline(pipeline);
                    encoder.SetPushConstants(RHI.ShaderStage.Vertex, 0,
                        (uint)sizeof(DebugGeomPush), &geom);
                    encoder.Draw(count, 1, first, 0);
                }

                if (lineCount > 0)
                {
                    Draw(entry.LineDepth, lineCount, 0);
                }

                if (overlayLineCount > 0)
                {
                    Draw(entry.LineOverlay, overlayLineCount, overlayLineStart);
                }

                if (triangleCount > 0)
                {
                    Draw(entry.TriangleDepth, triangleCount, triangleStart);
                }

                if (overlayTriangleCount > 0)
                {
                    Draw(entry.TriangleOverlay, overlayTriangleCount, overlayTriangleStart);
                }
            });
        });
    }

    /// Declares one view's screen space text and rectangles, built into pixel space quads and
    /// drawn over everything.
    public unsafe void DeclareScreen(Diligent.RenderGraph.RenderGraph graph, RGHandle color,
        Float4x4 viewProj, DebugDraw? global, DebugDraw? scene, DebugDraw? view,
        TextureFormat colorFormat, int viewportX, int viewportY, uint viewportWidth,
        uint viewportHeight, uint frameIndex, uint viewIndex)
    {
        ArgumentNullException.ThrowIfNull(graph);

        m_screenScratch.Clear();
        BuildScreenQuads(m_screenScratch, global, viewProj, viewportWidth, viewportHeight);
        BuildScreenQuads(m_screenScratch, scene, viewProj, viewportWidth, viewportHeight);
        BuildScreenQuads(m_screenScratch, view, viewProj, viewportWidth, viewportHeight);

        if (m_screenScratch.Count == 0)
        {
            return;
        }

        BufferHandle buffer = UploadScreen(viewIndex, frameIndex, m_screenScratch);
        if (!buffer.IsValid)
        {
            return;
        }

        RenderPipelineHandle pipeline = EnsureScreenPipeline(colorFormat);
        if (!pipeline.IsValid)
        {
            return;
        }

        uint count = (uint)m_screenScratch.Count;
        DebugScreenPush push = new DebugScreenPush
        {
            InvSize = new Float2(1.0f / viewportWidth, 1.0f / viewportHeight),
        };

        BindGroupHandle bindGroup = m_fontBindGroup;

        _ = graph.AddRenderPass("debug.screen", builder =>
        {
            _ = builder.SetColorTarget(0, color, LoadOp.Load, StoreOp.Store, ClearColor.Black);
            _ = builder.SetViewport(viewportX, viewportY, viewportWidth, viewportHeight);
            _ = builder.NeverCull();

            _ = builder.SetExecute(encoder =>
            {
                encoder.SetPipeline(pipeline);
                encoder.SetBindGroup(0, bindGroup);
                encoder.SetVertexBuffer(0, buffer, 0);

                DebugScreenPush constants = push;
                encoder.SetPushConstants(RHI.ShaderStage.Vertex, 0,
                    (uint)sizeof(DebugScreenPush), &constants);
                encoder.Draw(count, 1, 0, 0);
            });
        });
    }

    public void Dispose() => Shutdown();

    private static void AppendVertices(List<DebugVertex> destination,
        ReadOnlySpan<DebugVertex> a, ReadOnlySpan<DebugVertex> b, ReadOnlySpan<DebugVertex> c)
    {
        foreach (DebugVertex vertex in a)
        {
            destination.Add(vertex);
        }

        foreach (DebugVertex vertex in b)
        {
            destination.Add(vertex);
        }

        foreach (DebugVertex vertex in c)
        {
            destination.Add(vertex);
        }
    }

    /// Two triangles, wound the same way as everything else the pass emits. The coordinates
    /// arrive as an origin and an opposite corner.
    private static void EmitQuad(List<DebugTextVertex> outVertices, float x, float y,
        float width, float height, Float4 uv, uint color)
    {
        DebugTextVertex topLeft = new DebugTextVertex(new Float3(x, y, 0),
            new Float2(uv.X, uv.Y), color);
        DebugTextVertex topRight = new DebugTextVertex(new Float3(x + width, y, 0),
            new Float2(uv.Z, uv.Y), color);
        DebugTextVertex bottomRight = new DebugTextVertex(new Float3(x + width, y + height, 0),
            new Float2(uv.Z, uv.W), color);
        DebugTextVertex bottomLeft = new DebugTextVertex(new Float3(x, y + height, 0),
            new Float2(uv.X, uv.W), color);

        outVertices.Add(topLeft);
        outVertices.Add(topRight);
        outVertices.Add(bottomRight);
        outVertices.Add(topLeft);
        outVertices.Add(bottomRight);
        outVertices.Add(bottomLeft);
    }

    /// Emits pixel space quads for one accumulator's two dimensional commands and its world
    /// anchored text.
    private static void BuildScreenQuads(List<DebugTextVertex> outVertices, DebugDraw? draw,
        Float4x4 viewProj, uint viewportWidth, uint viewportHeight)
    {
        if (draw == null)
        {
            return;
        }

        ReadOnlySpan<byte> chars = draw.TextChars;

        // Taken ONCE, outside the loop, where the Beef declared it inside: a C# stackalloc in a
        // loop body allocates again each turn rather than reusing the slot.
        Span<Float2> corners = stackalloc Float2[4];

        foreach (Debug2DCommand command in draw.Commands2D)
        {
            uint packed = DebugDraw.PackColor(command.Color);

            if (command.Kind == Debug2DKind.Rectangle)
            {
                Float4 blockUv = DebugFont.SolidBlockUV;
                EmitQuad(outVertices, command.Position.X, command.Position.Y, command.Size.X,
                    command.Size.Y, blockUv, packed);
                continue;
            }

            if (command.Kind == Debug2DKind.Line)
            {
                // Two triangles over the widened segment, sampling inside the solid block.
                Float4 block = DebugFont.SolidBlockUV;
                Float2 uv = new Float2(0.5f * (block.X + block.Z),
                    0.5f * (block.Y + block.W));
                DebugDraw.ScreenLineQuad(command.Position, command.Size, command.Scale,
                    corners);
                ReadOnlySpan<int> order = [0, 1, 2, 0, 2, 3];
                foreach (int i in order)
                {
                    outVertices.Add(new DebugTextVertex(
                        new Float3(corners[i].X, corners[i].Y, 0), uv, packed));
                }

                continue;
            }

            float glyphWidth = DebugFont.CharWidth * command.Scale;
            float glyphHeight = DebugFont.CharHeight * command.Scale;

            // A NEGATIVE x is DrawScreenTextRight's margin encoding: the pass drew those at
            // the raw negative x, which put right-aligned text off the LEFT edge.
            float x = DebugDraw.ResolveScreenTextX(command.Position.X, command.TextLength,
                glyphWidth, viewportWidth);
            float y = command.Position.Y;

            for (int i = 0; i < command.TextLength; i++)
            {
                if (DebugFont.TryGetCharUV((char)chars[command.TextStart + i],
                    out Float4 uv))
                {
                    EmitQuad(outVertices, x, y, glyphWidth, glyphHeight, uv, packed);
                }

                x += glyphWidth;
            }
        }

        // The world anchored text: projected to pixels, then emitted as glyph quads.
        foreach (Debug3DTextCommand command in draw.TextCommands3D)
        {
            Float3 world = command.WorldPosition;
            float clipX = (world.X * viewProj.M[0][0]) + (world.Y * viewProj.M[1][0])
                + (world.Z * viewProj.M[2][0]) + viewProj.M[3][0];
            float clipY = (world.X * viewProj.M[0][1]) + (world.Y * viewProj.M[1][1])
                + (world.Z * viewProj.M[2][1]) + viewProj.M[3][1];
            float clipW = (world.X * viewProj.M[0][3]) + (world.Y * viewProj.M[1][3])
                + (world.Z * viewProj.M[2][3]) + viewProj.M[3][3];

            // Behind the camera.
            if (clipW <= 0.0f)
            {
                continue;
            }

            float ndcX = clipX / clipW;
            float ndcY = clipY / clipW;
            float x = ((ndcX * 0.5f) + 0.5f) * viewportWidth;
            float y = (1.0f - ((ndcY * 0.5f) + 0.5f)) * viewportHeight;

            uint packed = DebugDraw.PackColor(command.Color);
            float glyphWidth = DebugFont.CharWidth;
            float glyphHeight = DebugFont.CharHeight;

            for (int i = 0; i < command.TextLength; i++)
            {
                if (DebugFont.TryGetCharUV((char)chars[command.TextStart + i],
                    out Float4 uv))
                {
                    EmitQuad(outVertices, x, y, glyphWidth, glyphHeight, uv, packed);
                }

                x += glyphWidth;
            }
        }
    }

    private unsafe BufferHandle UploadGeometry(uint viewIndex, uint frameIndex,
        List<DebugVertex> vertices)
    {
        ref Slot slot = ref m_slots.At(viewIndex, frameIndex);
        ulong bytes = (ulong)vertices.Count * (ulong)sizeof(DebugVertex);
        if (!EnsureBuffer(ref slot.Geom, ref slot.GeomCapacity, bytes))
        {
            return BufferHandle.Invalid;
        }

        void* mapped = m_device.Map(slot.Geom);
        if (mapped != null)
        {
            CollectionsMarshal.AsSpan(vertices)
                .CopyTo(new Span<DebugVertex>(mapped, vertices.Count));
            m_device.Unmap(slot.Geom);
        }

        return slot.Geom;
    }

    private unsafe BufferHandle UploadScreen(uint viewIndex, uint frameIndex,
        List<DebugTextVertex> vertices)
    {
        ref Slot slot = ref m_slots.At(viewIndex, frameIndex);
        ulong bytes = (ulong)vertices.Count * (ulong)sizeof(DebugTextVertex);
        if (!EnsureBuffer(ref slot.Screen, ref slot.ScreenCapacity, bytes))
        {
            return BufferHandle.Invalid;
        }

        void* mapped = m_device.Map(slot.Screen);
        if (mapped != null)
        {
            CollectionsMarshal.AsSpan(vertices)
                .CopyTo(new Span<DebugTextVertex>(mapped, vertices.Count));
            m_device.Unmap(slot.Screen);
        }

        return slot.Screen;
    }

    /// Grows a slot's buffer by doubling, so a frame that draws steadily stops reallocating.
    private bool EnsureBuffer(ref BufferHandle buffer, ref ulong capacity, ulong bytes)
    {
        if (buffer.IsValid && (capacity >= bytes))
        {
            return true;
        }

        if (buffer.IsValid)
        {
            m_device.DestroyBuffer(ref buffer);
            capacity = 0;
        }

        ulong newCapacity = (capacity > 0) ? capacity : 4096;
        while (newCapacity < bytes)
        {
            newCapacity *= 2;
        }

        BufferDesc desc = new BufferDesc
        {
            Size = newCapacity,
            Usage = BufferUsage.Vertex,
            Memory = MemoryLocation.CpuToGpu,
            Label = "debug.vtx",
        };

        if (!m_device.CreateBuffer(desc).TryGetValue(out BufferHandle created))
        {
            capacity = 0;
            return false;
        }

        buffer = created;
        capacity = newCapacity;
        return true;
    }

    /// The index of the entry for a pair of formats, or negative when it cannot be built.
    private int EnsurePipelines(TextureFormat colorFormat, TextureFormat depthFormat)
    {
        // Hot reload rebuilds: either shader's change does.
        ulong shaderVersion = m_shaders.Version("debug_geom")
            + m_shaders.Version("debug_grid");

        int index = -1;
        for (int i = 0; i < MaxGeomFormats; i++)
        {
            if (m_geomPipelines[i].LineDepth.IsValid
                && (m_geomPipelines[i].ColorFormat == colorFormat)
                && (m_geomPipelines[i].DepthFormat == depthFormat))
            {
                index = i;
                break;
            }
        }

        if ((index >= 0) && (m_geomPipelines[index].ShaderVersion == shaderVersion))
        {
            return index;
        }

        if (index < 0)
        {
            for (int i = 0; i < MaxGeomFormats; i++)
            {
                if (!m_geomPipelines[i].LineDepth.IsValid)
                {
                    index = i;
                    break;
                }
            }
        }

        // More format pairs than the cache holds: the first is the one to evict.
        if (index < 0)
        {
            index = 0;
        }

        DestroyGeomPipelines(ref m_geomPipelines[index]);

        m_geomPipelines[index].LineDepth = MakeGeomPipeline(colorFormat, depthFormat,
            PrimitiveTopology.LineList, Depth.NearerOrEqual);
        m_geomPipelines[index].LineOverlay = MakeGeomPipeline(colorFormat, depthFormat,
            PrimitiveTopology.LineList, CompareFunction.Always);
        m_geomPipelines[index].TriangleDepth = MakeGeomPipeline(colorFormat, depthFormat,
            PrimitiveTopology.TriangleList, Depth.NearerOrEqual);
        m_geomPipelines[index].TriangleOverlay = MakeGeomPipeline(colorFormat, depthFormat,
            PrimitiveTopology.TriangleList, CompareFunction.Always);

        if (!m_geomPipelines[index].LineDepth.IsValid
            || !m_geomPipelines[index].LineOverlay.IsValid
            || !m_geomPipelines[index].TriangleDepth.IsValid
            || !m_geomPipelines[index].TriangleOverlay.IsValid)
        {
            DestroyGeomPipelines(ref m_geomPipelines[index]);
            return -1;
        }

        // Optional: when it does not build (its shader missing from a pack), the lines still
        // draw and the grid is skipped.
        m_geomPipelines[index].Grid = MakeGridPipeline(colorFormat, depthFormat);

        m_geomPipelines[index].ColorFormat = colorFormat;
        m_geomPipelines[index].DepthFormat = depthFormat;
        m_geomPipelines[index].ShaderVersion = shaderVersion;
        return index;
    }

    /// The shader grid's pipeline: no vertex buffer, both faces, blended, depth tested but not
    /// written, so the scene hides it as it does the lines.
    private RenderPipelineHandle MakeGridPipeline(TextureFormat colorFormat,
        TextureFormat depthFormat)
    {
        ShaderModuleHandle vertex = m_shaders.GetVariant("debug_grid",
            Shaders.ShaderStage.Vertex, ShaderFlags.None);
        ShaderModuleHandle fragment = m_shaders.GetVariant("debug_grid",
            Shaders.ShaderStage.Fragment, ShaderFlags.None);
        if (!vertex.IsValid || !fragment.IsValid || !m_gridLayout.IsValid)
        {
            return RenderPipelineHandle.Invalid;
        }

        ColorTargetState[] targets =
        [
            new ColorTargetState
            {
                Format = colorFormat,
                Blend = BlendState.AlphaBlend,
            },
        ];

        DepthStencilState depthStencil = new DepthStencilState
        {
            Format = depthFormat,
            DepthWriteEnabled = false,
            DepthCompare = Depth.NearerOrEqual,
        };

        RenderPipelineDesc desc = new RenderPipelineDesc
        {
            Layout = m_gridLayout,
            Fragment = new FragmentState
            {
                Shader = new ProgrammableStage(fragment, RHI.ShaderStage.Fragment),
                Targets = targets,
            },
            DepthStencil = depthStencil,
            Label = "debug.grid",
        };

        desc.Vertex.Shader = new ProgrammableStage(vertex, RHI.ShaderStage.Vertex);
        desc.Primitive.Topology = PrimitiveTopology.TriangleList;

        // Seen from above or below.
        desc.Primitive.CullMode = CullMode.None;

        if (!m_device.CreateRenderPipeline(desc).TryGetValue(out RenderPipelineHandle pipeline))
        {
            return RenderPipelineHandle.Invalid;
        }

        return pipeline;
    }

    private unsafe RenderPipelineHandle MakeGeomPipeline(TextureFormat colorFormat,
        TextureFormat depthFormat, PrimitiveTopology topology, CompareFunction compare)
    {
        ShaderModuleHandle vertex = m_shaders.GetVariant("debug_geom",
            Shaders.ShaderStage.Vertex, ShaderFlags.None);
        ShaderModuleHandle fragment = m_shaders.GetVariant("debug_geom",
            Shaders.ShaderStage.Fragment, ShaderFlags.None);
        if (!vertex.IsValid || !fragment.IsValid)
        {
            return RenderPipelineHandle.Invalid;
        }

        VertexAttribute[] attributes =
        [
            new VertexAttribute(VertexFormat.Float32x3, 0, 0),
            new VertexAttribute(VertexFormat.Unorm8x4, 12, 1),
        ];

        VertexBufferLayout[] bufferLayouts =
        [
            new VertexBufferLayout
            {
                Stride = (uint)sizeof(DebugVertex),
                StepMode = VertexStepMode.Vertex,
                Attributes = attributes,
            },
        ];

        ColorTargetState[] targets =
        [
            new ColorTargetState
            {
                Format = colorFormat,
                Blend = BlendState.AlphaBlend,
            },
        ];

        DepthStencilState depthStencil = new DepthStencilState
        {
            Format = depthFormat,
            DepthWriteEnabled = false,
            DepthCompare = compare,
        };

        RenderPipelineDesc desc = new RenderPipelineDesc
        {
            Layout = m_geomLayout,
            Fragment = new FragmentState
            {
                Shader = new ProgrammableStage(fragment, RHI.ShaderStage.Fragment),
                Targets = targets,
            },
            DepthStencil = depthStencil,
            Label = "debug.geom",
        };

        desc.Vertex.Shader = new ProgrammableStage(vertex, RHI.ShaderStage.Vertex);
        desc.Vertex.Buffers = bufferLayouts;
        desc.Primitive.Topology = topology;
        desc.Primitive.CullMode = CullMode.None;

        if (!m_device.CreateRenderPipeline(desc).TryGetValue(out RenderPipelineHandle pipeline))
        {
            return RenderPipelineHandle.Invalid;
        }

        return pipeline;
    }

    private unsafe RenderPipelineHandle EnsureScreenPipeline(TextureFormat colorFormat)
    {
        ulong shaderVersion = m_shaders.Version("debug_screen");
        if (m_screenPipeline.IsValid && (m_screenFormat == colorFormat)
            && (m_screenShaderVersion == shaderVersion))
        {
            return m_screenPipeline;
        }

        if (m_screenPipeline.IsValid)
        {
            m_device.DestroyRenderPipeline(ref m_screenPipeline);
        }

        ShaderModuleHandle vertex = m_shaders.GetVariant("debug_screen",
            Shaders.ShaderStage.Vertex, ShaderFlags.None);
        ShaderModuleHandle fragment = m_shaders.GetVariant("debug_screen",
            Shaders.ShaderStage.Fragment, ShaderFlags.None);
        if (!vertex.IsValid || !fragment.IsValid)
        {
            return RenderPipelineHandle.Invalid;
        }

        VertexAttribute[] attributes =
        [
            new VertexAttribute(VertexFormat.Float32x3, 0, 0),
            new VertexAttribute(VertexFormat.Float32x2, 12, 1),
            new VertexAttribute(VertexFormat.Unorm8x4, 20, 2),
        ];

        VertexBufferLayout[] bufferLayouts =
        [
            new VertexBufferLayout
            {
                Stride = (uint)sizeof(DebugTextVertex),
                StepMode = VertexStepMode.Vertex,
                Attributes = attributes,
            },
        ];

        ColorTargetState[] targets =
        [
            new ColorTargetState
            {
                Format = colorFormat,
                Blend = BlendState.AlphaBlend,
            },
        ];

        RenderPipelineDesc desc = new RenderPipelineDesc
        {
            Layout = m_screenLayout,
            Fragment = new FragmentState
            {
                Shader = new ProgrammableStage(fragment, RHI.ShaderStage.Fragment),
                Targets = targets,
            },
            Label = "debug.screen",
        };

        desc.Vertex.Shader = new ProgrammableStage(vertex, RHI.ShaderStage.Vertex);
        desc.Vertex.Buffers = bufferLayouts;
        desc.Primitive.Topology = PrimitiveTopology.TriangleList;
        desc.Primitive.CullMode = CullMode.None;

        if (!m_device.CreateRenderPipeline(desc).TryGetValue(out RenderPipelineHandle pipeline))
        {
            return RenderPipelineHandle.Invalid;
        }

        m_screenPipeline = pipeline;
        m_screenFormat = colorFormat;
        m_screenShaderVersion = shaderVersion;
        return m_screenPipeline;
    }

    private Result CreateFontAtlas()
    {
        List<byte> pixels = [];
        DebugFont.GenerateTextureData(pixels);

        uint width = DebugFont.TextureWidth;
        uint height = DebugFont.TextureHeight;

        TextureDesc textureDesc = new TextureDesc
        {
            Dimension = TextureDimension.Texture2D,
            Format = TextureFormat.R8Unorm,
            Width = width,
            Height = height,
            Depth = 1,
            ArrayLayerCount = 1,
            MipLevelCount = 1,
            Usage = TextureUsage.Sampled | TextureUsage.CopyDst,
            Label = "debug.font",
        };

        if (!m_device.CreateTexture(textureDesc).TryGetValue(out m_fontTexture))
        {
            return ErrorCode.Unknown;
        }

        TextureViewDesc viewDesc = new TextureViewDesc
        {
            Format = TextureFormat.R8Unorm,
            Dimension = TextureViewDimension.Texture2D,
            MipLevelCount = 1,
            ArrayLayerCount = 1,
        };

        if (!m_device.CreateTextureView(m_fontTexture, viewDesc).TryGetValue(out m_fontView))
        {
            return ErrorCode.Unknown;
        }

        IQueue queue = m_device.GetQueue(QueueType.Graphics, 0);
        if (queue != null)
        {
            if (queue.CreateTransferBatch().TryGetValue(out ITransferBatch? batch))
            {
                TextureDataLayout layout = new TextureDataLayout
                {
                    BytesPerRow = width,
                    RowsPerImage = height,
                };

                batch.WriteTexture(m_fontTexture, CollectionsMarshal.AsSpan(pixels), layout,
                    new Extent3D(width, height, 1));
                _ = batch.Submit();
                queue.DestroyTransferBatch(ref batch);
            }
        }

        BindGroupEntry[] entries =
        [
            BindGroupEntry.TextureEntry(m_fontView),
            BindGroupEntry.SamplerEntry(m_sampler),
        ];

        BindGroupDesc bindGroupDesc = new BindGroupDesc
        {
            Layout = m_screenBindGroupLayout,
            Entries = entries,
        };

        if (!m_device.CreateBindGroup(bindGroupDesc).TryGetValue(out m_fontBindGroup))
        {
            return ErrorCode.Unknown;
        }

        return Result.Ok;
    }

    private void DestroyGeomPipelines(ref DebugGeomPipelines entry)
    {
        if (entry.LineDepth.IsValid)
        {
            m_device.DestroyRenderPipeline(ref entry.LineDepth);
        }

        if (entry.LineOverlay.IsValid)
        {
            m_device.DestroyRenderPipeline(ref entry.LineOverlay);
        }

        if (entry.TriangleDepth.IsValid)
        {
            m_device.DestroyRenderPipeline(ref entry.TriangleDepth);
        }

        if (entry.TriangleOverlay.IsValid)
        {
            m_device.DestroyRenderPipeline(ref entry.TriangleOverlay);
        }

        if (entry.Grid.IsValid)
        {
            m_device.DestroyRenderPipeline(ref entry.Grid);
        }

        entry.ColorFormat = TextureFormat.Undefined;
        entry.DepthFormat = TextureFormat.Undefined;
    }

    private void Shutdown()
    {
        Span<Slot> slots = m_slots.All;
        for (int i = 0; i < slots.Length; i++)
        {
            if (slots[i].Geom.IsValid)
            {
                m_device.DestroyBuffer(ref slots[i].Geom);
            }

            if (slots[i].Screen.IsValid)
            {
                m_device.DestroyBuffer(ref slots[i].Screen);
            }
        }

        for (int i = 0; i < MaxGeomFormats; i++)
        {
            DestroyGeomPipelines(ref m_geomPipelines[i]);
        }

        if (m_screenPipeline.IsValid)
        {
            m_device.DestroyRenderPipeline(ref m_screenPipeline);
        }

        if (m_fontBindGroup.IsValid)
        {
            m_device.DestroyBindGroup(ref m_fontBindGroup);
        }

        if (m_fontView.IsValid)
        {
            m_device.DestroyTextureView(ref m_fontView);
        }

        if (m_fontTexture.IsValid)
        {
            m_device.DestroyTexture(ref m_fontTexture);
        }

        if (m_sampler.IsValid)
        {
            m_device.DestroySampler(ref m_sampler);
        }

        if (m_geomLayout.IsValid)
        {
            m_device.DestroyPipelineLayout(ref m_geomLayout);
        }

        if (m_gridLayout.IsValid)
        {
            m_device.DestroyPipelineLayout(ref m_gridLayout);
        }

        if (m_screenLayout.IsValid)
        {
            m_device.DestroyPipelineLayout(ref m_screenLayout);
        }

        if (m_screenBindGroupLayout.IsValid)
        {
            m_device.DestroyBindGroupLayout(ref m_screenBindGroupLayout);
        }
    }

    /// A view's vertex buffers for one frame in flight, each with its capacity.
    private struct Slot
    {
        public BufferHandle Geom;
        public ulong GeomCapacity;
        public BufferHandle Screen;
        public ulong ScreenCapacity;
    }

    [InlineArray(MaxGeomFormats)]
    private struct GeomPipelineArray
    {
        private DebugGeomPipelines m_element;
    }
}
