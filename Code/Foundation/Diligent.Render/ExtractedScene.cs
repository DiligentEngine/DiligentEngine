using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Diligent.Core;

using static Diligent.Core.Math;

namespace Diligent.Render;

/// The per scene, once per frame, IMMUTABLE snapshot pushed to the renderer.
///
/// Every view of a scene shares it read only, so a scene seen through four cameras is extracted
/// once rather than four times. It carries the renderables, the lights and the environment, all in
/// world space.
public sealed class ExtractedScene : IDisposable
{
    private readonly FrameArena m_arena = new FrameArena();
    private readonly List<RenderData?> m_items = [];

    // The items' index (EnsureIndexed), built on first use after the items last changed.
    private readonly List<Float4> m_itemBounds = [];
    private readonly List<ItemSortInput> m_itemSortInputs = [];
    private readonly List<uint> m_skinnedMeshItems = [];
    private readonly List<uint> m_multiMeshItems = [];
    private readonly List<GpuLight> m_lights = [];
    private readonly List<LocalShadowCaster> m_localCasters = [];
    private readonly List<DecalInstance> m_decals = [];
    private readonly List<ReflectionProbe> m_probes = [];

    private bool m_indexed;

    // The lights as one ARRAY, which LightsMemory hands out; rebuilt whenever they change.
    private GpuLight[] m_lightsArray = [];
    private bool m_lightsArrayValid;
    private Float3 m_ambient = new Float3(0.03f, 0.03f, 0.03f);

    /// The world position of the FIRST view that renders this snapshot, set by the render subsystem
    /// before the scene's providers extract: a producer that thins by distance, the vegetation fade
    /// prefix, reads it. One snapshot serves every view of the scene, so a second view sees the
    /// first view's thinning; a per view prefix is a follow on.
    private Float3 m_viewOrigin = new Float3(0, 0, 0);

    /// False for a headless extraction, where nothing is thinned.
    private bool m_hasViewOrigin;
    private float m_timeSeconds;
    private float m_prevTimeSeconds;
    private bool m_hasTime;
    private SkySnapshot m_sky = new SkySnapshot();
    private DirectionalShadow m_shadow = new DirectionalShadow();
    private SceneShadowSettings m_shadowSettings = new SceneShadowSettings();

    public Float3 ViewOrigin => m_viewOrigin;

    public bool HasViewOrigin => m_hasViewOrigin;

    /// The scene this snapshot was extracted from (Scene.Serial; nought, none stamped: a probe).
    /// Snapshots are pooled and reused across scenes, so this rather than the snapshot's identity
    /// tells a view's history passes that the scene changed under them.
    public ulong SceneSerial { get; private set; }

    public float TimeSeconds => m_timeSeconds;

    public float PrevTimeSeconds => m_prevTimeSeconds;

    public bool HasTime => m_hasTime;

    public Float3 Ambient => m_ambient;

    public SkySnapshot Sky => m_sky;

    public DirectionalShadow DirectionalShadowData => m_shadow;

    /// The scene's cascade reach (its environment settings), so two scenes in one frame keep their
    /// own.
    public SceneShadowSettings ShadowSettings => m_shadowSettings;

    public ReadOnlySpan<RenderData?> Items => CollectionsMarshal.AsSpan(m_items);

    /// xyz the world centre, w the world radius, per item.
    public ReadOnlySpan<Float4> ItemBounds
    {
        get
        {
            EnsureIndexed();
            return CollectionsMarshal.AsSpan(m_itemBounds);
        }
    }

    public ReadOnlySpan<ItemSortInput> ItemSortInputs
    {
        get
        {
            EnsureIndexed();
            return CollectionsMarshal.AsSpan(m_itemSortInputs);
        }
    }

    /// Indices of the mesh items with a skinning palette (not instanced sets).
    public ReadOnlySpan<uint> SkinnedMeshItems
    {
        get
        {
            EnsureIndexed();
            return CollectionsMarshal.AsSpan(m_skinnedMeshItems);
        }
    }

    /// Indices of the instanced sets (MultiMeshRenderData).
    public ReadOnlySpan<uint> MultiMeshItems
    {
        get
        {
            EnsureIndexed();
            return CollectionsMarshal.AsSpan(m_multiMeshItems);
        }
    }

    public ReadOnlySpan<GpuLight> Lights => CollectionsMarshal.AsSpan(m_lights);

    /// The same lights shaped as MEMORY, which is what a per frame cache keys on by IDENTITY
    /// (the mesh renderer uploads a scene's lights once a frame and finds them again by this).
    /// The Beef keyed on the list's backing pointer; C# cannot make a Memory over a List, so
    /// the scene keeps an array it refills whenever the lights change. Each scene owns its own,
    /// which is what tells two scenes' lights apart within a frame.
    public ReadOnlyMemory<GpuLight> LightsMemory
    {
        get
        {
            if (!m_lightsArrayValid || (m_lightsArray.Length < m_lights.Count))
            {
                if (m_lightsArray.Length < m_lights.Count)
                {
                    m_lightsArray = new GpuLight[m_lights.Count];
                }

                CollectionsMarshal.AsSpan(m_lights).CopyTo(m_lightsArray);
                m_lightsArrayValid = true;
            }

            return new ReadOnlyMemory<GpuLight>(m_lightsArray, 0, m_lights.Count);
        }
    }

    public ReadOnlySpan<LocalShadowCaster> LocalShadowCasters =>
        CollectionsMarshal.AsSpan(m_localCasters);

    public ReadOnlySpan<DecalInstance> Decals => CollectionsMarshal.AsSpan(m_decals);

    public ReadOnlySpan<ReflectionProbe> ReflectionProbes => CollectionsMarshal.AsSpan(m_probes);

    public int Size => m_items.Count;

    public bool IsEmpty => m_items.Count == 0;

    /// Makes a render data type and registers it in the snapshot.
    ///
    /// The Beef made it IN THE ARENA (`new:mArena T()`), so it lived until the reset and was never
    /// freed individually. C# cannot place an object anywhere but the managed heap, so this is an
    /// ordinary `new` and the snapshot's own list is what keeps it alive for the frame. Nothing is
    /// freed individually either way, which is the property the arena was there for.
    public T Add<T>()
        where T : RenderData, new()
    {
        T item = new T();
        m_items.Add(item);
        m_indexed = false;
        return item;
    }

    /// Copies an array INTO the arena and hands back the frame owned view of it.
    ///
    /// For render data that has to be SELF CONTAINED. The snapshot is read at record time, after
    /// arbitrary scene mutations have had their chance, so a view into a producer's own storage is a
    /// use after free waiting for the next rebuild. An empty or failed copy answers an empty span,
    /// which a producer treats as an item to skip.
    ///
    /// The Beef measured the copy by `strideof(T)` rather than `sizeof(T)`, because its `sizeof`
    /// left a struct's tail padding out and a copy measured by it dropped the last element's final
    /// bytes. C# has only the one size, `Unsafe.SizeOf&lt;T&gt;()`, and it IS the stride, so that trap
    /// does not exist here; MemoryMarshal.AsBytes measures the same way.
    public unsafe Span<T> AddArray<T>(ReadOnlySpan<T> source)
        where T : unmanaged
    {
        if (source.IsEmpty)
        {
            return default;
        }

        int bytes = source.Length * Unsafe.SizeOf<T>();

        // Sixteen, where the Beef asked for `alignof(T)`. C# has no alignof, and sixteen is the
        // widest any of these structs wants (a four by four matrix); over-aligning costs a few
        // bytes of a chunk and nothing else.
        void* memory = m_arena.Allocate(bytes, 16);
        if (memory == null)
        {
            return default;
        }

        Span<byte> destination = new Span<byte>(memory, bytes);
        MemoryMarshal.AsBytes(source).CopyTo(destination);
        return new Span<T>(memory, source.Length);
    }

    /// Adopts render data allocated ELSEWHERE, which must outlive this snapshot's use.
    ///
    /// What parallel extraction merges with: each worker fills its own arena, and the merge adopts
    /// the items here on one thread.
    public void AddExternal(RenderData? data)
    {
        if (data != null)
        {
            m_items.Add(data);
            m_indexed = false;
        }
    }

    public void AddLight(GpuLight light)
    {
        m_lights.Add(light);
        m_lightsArrayValid = false;
    }

    /// With more lights than a view shades (RenderLimits.MaxLightsPerView), orders them by what
    /// each brings to the view, so the cut drops the least: directional lights first, then the rest
    /// by intensity over distance from the view origin, measured against the light's reach. Stable,
    /// and called once the lights are extracted; the order is otherwise extraction order. Each
    /// light carries its own ShadowIndex, so nothing else refers to its place in the list.
    public void RankLights()
    {
        m_lightsArrayValid = false;
        if (m_lights.Count <= (int)RenderLimits.MaxLightsPerView)
        {
            // Every light is shaded: keep extraction order.
            return;
        }

        List<(float Contribution, int Index)> ranked = new(m_lights.Count);
        for (int i = 0; i < m_lights.Count; i++)
        {
            ranked.Add((Contribution(m_lights[i]), i));
        }

        // The extraction index breaks ties, which is what keeps the order stable.
        ranked.Sort((a, b) =>
        {
            if (a.Contribution != b.Contribution)
            {
                return (a.Contribution > b.Contribution) ? -1 : 1;
            }

            return a.Index.CompareTo(b.Index);
        });

        List<GpuLight> original = new(m_lights);
        for (int i = 0; i < ranked.Count; i++)
        {
            m_lights[i] = original[ranked[i].Index];
        }
    }

    /// Registers a spot or point light as a shadow caster. The shadow system builds its atlas tile
    /// and matrix at frame time and patches the light's own shadow index once the slot is known.
    public void AddLocalShadowCaster(LocalShadowCaster caster) => m_localCasters.Add(caster);

    public void AddDecal(DecalInstance decal) => m_decals.Add(decal);

    public void AddReflectionProbe(ReflectionProbe probe) => m_probes.Add(probe);

    /// The flat indirect term, premultiplied by its intensity, applied as a multiple of the albedo
    /// in the forward shading.
    public void SetAmbient(Float3 ambient) => m_ambient = ambient;

    public void SetViewOrigin(Float3 origin)
    {
        m_viewOrigin = origin;
        m_hasViewOrigin = true;
    }

    public void SetSceneSerial(ulong serial) => SceneSerial = serial;

    /// The SCENE's clock, this frame's seconds and last frame's, stamped by the environment
    /// extraction from a clock that accumulates the scene's OWN delta, so the context, group and
    /// scene time scales, and a pause, all reach it: a paused world's grass stands still, and the
    /// editor's Simulate ticks the editing scene, so it sways there.
    ///
    /// This is the WIND sway's phase. A snapshot no scene stamped, a probe, has none, and the
    /// frame's own clock stands in.
    public void SetTime(float seconds, float prevSeconds)
    {
        m_timeSeconds = seconds;
        m_prevTimeSeconds = prevSeconds;
        m_hasTime = true;
    }

    public void SetSky(SkySnapshot sky) => m_sky = sky;

    public void SetDirectionalShadow(DirectionalShadow shadow) => m_shadow = shadow;

    public void SetShadowSettings(SceneShadowSettings settings) => m_shadowSettings = settings;

    /// Draws no shadows this frame (a quality level whose shadows are off): no sun cascades, no
    /// spot or point tiles, and no light reads a shadow. After the lights are extracted.
    public void DisableShadows()
    {
        m_shadow.Valid = false;
        m_localCasters.Clear();
        Span<GpuLight> lights = CollectionsMarshal.AsSpan(m_lights);
        for (int i = 0; i < lights.Length; i++)
        {
            lights[i].ShadowIndex = -1.0f;
        }
    }

    /// The items' arrays, in the order of Items, built once on first use after the items last
    /// changed: the views cull over the bounds and sort over the sort inputs without following a
    /// reference per item, and the mesh uploads visit their own kinds of item only. Built on the
    /// first ask, after every producer has filled its items, so whoever made the snapshot (the
    /// render subsystem, a thumbnail, a probe capture, a test) need not call anything; asked on the
    /// main thread only.
    public void EnsureIndexed()
    {
        if (m_indexed)
        {
            return;
        }

        int count = m_items.Count;
        CollectionsMarshal.SetCount(m_itemBounds, count);
        CollectionsMarshal.SetCount(m_itemSortInputs, count);
        m_skinnedMeshItems.Clear();
        m_multiMeshItems.Clear();

        Span<Float4> bounds = CollectionsMarshal.AsSpan(m_itemBounds);
        Span<ItemSortInput> inputs = CollectionsMarshal.AsSpan(m_itemSortInputs);
        for (int i = 0; i < count; i++)
        {
            RenderData? data = m_items[i];
            if (data == null)
            {
                // No item: never visible.
                bounds[i] = new Float4(0.0f, 0.0f, 0.0f, -1.0f);
                inputs[i] = default;
                continue;
            }

            bounds[i] = new Float4(data.WorldCenter.X, data.WorldCenter.Y, data.WorldCenter.Z,
                data.WorldRadius);
            inputs[i] = new ItemSortInput(data.Category, data.SortBatchKey);
            if (data.Kind == RenderDataKind.Mesh)
            {
                MeshRenderData mesh = (MeshRenderData)data;
                if (mesh.MultiMesh)
                {
                    m_multiMeshItems.Add((uint)i);
                }
                else if (mesh.BoneCount > 0)
                {
                    m_skinnedMeshItems.Add((uint)i);
                }
            }
        }

        m_indexed = true;
    }

    /// Drops the lists and REWINDS the arena, which keeps its chunks for the next frame.
    public void Reset()
    {
        SceneSerial = 0;
        m_items.Clear();
        m_indexed = false;
        m_lightsArrayValid = false;
        m_lights.Clear();
        m_localCasters.Clear();
        m_decals.Clear();
        m_probes.Clear();
        m_arena.Reset();

        m_ambient = new Float3(0.03f, 0.03f, 0.03f);
        m_viewOrigin = new Float3(0, 0, 0);
        m_hasViewOrigin = false;
        m_timeSeconds = 0.0f;
        m_prevTimeSeconds = 0.0f;
        m_hasTime = false;
        m_sky = new SkySnapshot();
        m_shadow = new DirectionalShadow();
        m_shadowSettings = new SceneShadowSettings();
    }

    /// DISPOSABLE where the Beef had a destructor: the arena's chunks are unmanaged.
    public void Dispose() => m_arena.Dispose();

    /// What a light brings to the view: its strongest channel times its intensity, over the
    /// distance to the view against its reach (a light whose reach covers the view counts in full,
    /// one far off falls with the square of its distance).
    private float Contribution(GpuLight light)
    {
        if (light.Type == 0.0f)
        {
            // Directional: lights everything.
            return float.MaxValue;
        }

        float strength = Max(light.Intensity, 0.0f)
            * Max(Max(light.Color.X, light.Color.Y), light.Color.Z);
        float reach = Max(light.Range, 1.0e-3f);
        if (!m_hasViewOrigin)
        {
            return strength * reach * reach;
        }

        Float3 offset = light.PositionWS - m_viewOrigin;
        return strength * reach * reach / ((reach * reach) + Dot(offset, offset));
    }

    /// What a view sorts an item by, read from a flat array in place of the item.
    public struct ItemSortInput
    {
        public ushort Category = 0;
        public uint BatchKey = 0;

        public ItemSortInput()
        {
        }

        public ItemSortInput(ushort category, uint batchKey)
        {
            Category = category;
            BatchKey = batchKey;
        }
    }
}
