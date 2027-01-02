namespace Particles;

using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Engine.Render;
using Diligent.Materials;
using Diligent.Render;
using Diligent.Resource;
using Diligent.RHI;
using Diligent.Scenes;
using static Diligent.Core.Math;
using static Diligent.Profiling.GlobalProfiler;

/// The pool of particle effects, which is both a scene system and a render data provider.
///
/// It advances every instance in the animation phase, before extraction, and then packs what
/// is alive into render data when its scene's turn to extract comes.
public sealed class ParticleEffectComponentManager
    : ResourceBindingComponentManager<ParticleEffectComponent>, IRenderDataProvider,
    IScenePlayback
{
    /// The most point lights ONE light mode system contributes in a frame.
    ///
    /// Kept well above a light system's usual alive count so the stride stays one and every
    /// particle gets a light. A smaller cap strides across the set, and because the pool swaps
    /// its last particle into a hole each frame, the chosen ones would shuffle and the lights
    /// would pop in and out. Still far under what the clustered forward pass budgets.
    private const int LightParticleCap = 200;

    /// Cloning an effect is a serialization round trip, so the manager carries the factory.
    private readonly SerializerFactory m_serializers =
        (stream, mode) => new BinarySerializerContext(stream, mode);

    private readonly List<int> m_sortOrder = [];
    private readonly List<float> m_sortDistance = [];

    // The per batch scratch pools. A render data borrows ONE of these for the frame, so
    // growing the POOL must never move a live buffer: the inner arrays are their own objects,
    // so appending to the outer list leaves every existing buffer exactly where it was.
    private readonly List<ParticleBillboardInstance[]> m_scratch = [];
    private readonly List<Float4x4[]> m_xformScratch = [];
    private readonly List<Color[]> m_tintScratch = [];
    private readonly List<List<TrailVertex>> m_trailScratch = [];

    /// BORROWED: the scene outlives its systems.
    private Scene? m_scene;

    /// PlayAt's pool: the entities playing an effect it started, and per effect those that have
    /// played out and wait, inactive, to play it again.
    private readonly List<Pooled> m_pooledPlaying = [];
    private readonly Dictionary<Guid, List<EntityHandle>> m_pooledIdle = [];

    /// The particle renderer's dispatch id, set by the subsystem once it has registered it.
    private ushort m_billboardRendererId;

    /// Set by the subsystem from the render subsystem: the instanced mesh sets route here.
    private ushort m_meshRendererId;

    /// The current component's emitter frame, which is what re bases a locally simulated
    /// system at extract.
    private Float4x4 m_emitterWorld = Float4x4.Identity();

    /// The current component's SizeScale, taken with its emitter frame: every size the extract
    /// packs for it is multiplied by it.
    private float m_sizeScale = 1.0f;

    /// The scene's primary camera, taken each simulated tick: the alpha sort and the trail
    /// ribbons work from it (the origin until a camera is found).
    private Float3 m_cameraPos = new Float3(0, 0, 0);

    private int m_scratchUsed;
    private int m_xformUsed;
    private int m_tintUsed;
    private int m_trailUsed;

    /// Bumped per mesh batch, so the instanced mesh path re uploads what changed this frame.
    private uint m_meshVersion;

    /// The point the alpha sort and the trail ribbons work from: the scene's primary camera,
    /// as of the last simulated tick; the origin until a camera is found.
    public Float3 CameraPosition => m_cameraPos;

    /// Particles run in an editor as well as in a player, so this is NOT simulation gated.
    public override bool IsSimulationOnly => false;

    public override void OnSceneCreate(Scene scene) => m_scene = scene;

    public void SetBillboardRendererId(ushort id) => m_billboardRendererId = id;

    /// The mesh renderer's registration id, for the instanced mesh sets. Never assume nought.
    public void SetMeshRendererId(ushort id) => m_meshRendererId = id;

    /// Attaches a BORROWED effect the caller owns, which is the code path a sample or a test
    /// takes.
    public void SetEffect(EntityHandle entity, ParticleEffect effect)
    {
        if (!Has(entity))
        {
            return;
        }

        ref ParticleEffectComponent component = ref Edit(entity);
        component.Effect = effect;
        component.Instance = new ParticleEffectInstance(effect);
        HoldUnlessPlaying(ref component);
    }

    /// (Re)clones a cooked effect as this component's live one.
    ///
    /// A CLONE rather than the template itself, because two entities running one effect must
    /// not share live particle state.
    public void AttachResource(ref ParticleEffectComponent component,
        ParticleEffectResource? resource)
    {
        component.AttachedResource = resource;
        component.OwnedEffect = new ParticleEffect();

        if (resource != null)
        {
            _ = ParticleEffectSerialization.CloneEffect(resource.Effect, component.OwnedEffect,
                m_serializers);
        }

        component.Effect = component.OwnedEffect;
        component.Instance = new ParticleEffectInstance(component.OwnedEffect);
        HoldUnlessPlaying(ref component);
    }

    // ---- the control surface ----
    //
    // They belong here, beside the components, and match the shape AudioSceneSystem already
    // uses for a sound source. Each is a no-op on an entity with no effect attached yet.

    /// Begins, or resumes, emission on the entity's effect. Before the effect attaches, it
    /// attaches playing.
    public void Play(EntityHandle entity) => Request(entity, ParticlePlayRequest.Play)?.Play();

    /// Stops emitting. Live particles finish out rather than vanishing. Before the effect
    /// attaches, it attaches stopped.
    public void Stop(EntityHandle entity) => Request(entity, ParticlePlayRequest.Stop)?.Stop();

    /// Resets to empty and begins emitting fresh, which is how a one shot re triggers.
    public void Restart(EntityHandle entity)
    {
        ParticleEffectInstance? instance = Request(entity, ParticlePlayRequest.Play);
        if (instance == null)
        {
            return;
        }

        instance.Reset();
        instance.Play();
    }

    /// Plays the effect asset `effect` once at `position`, turned by `rotation`, on an entity of a
    /// pool this manager keeps: one that played the effect out is used again, so a game firing the
    /// same burst many times makes its entities once. The entity goes back to the pool when the
    /// effect has played out, so a looping one plays until Stop is called on the entity returned.
    /// That entity is the pool's: move it while it plays, but do not keep it or destroy it.
    /// Invalid when the scene has no resources to load the effect from.
    public EntityHandle PlayAt(Guid effect, Float3 position, Quaternion rotation)
    {
        if ((m_scene == null) || (Resources == null) || (effect == Guid.Empty))
        {
            return EntityHandle.Invalid;
        }

        EntityHandle entity = EntityHandle.Invalid;
        if (m_pooledIdle.TryGetValue(effect, out List<EntityHandle>? idle))
        {
            while ((idle.Count > 0) && !entity.IsAssigned)
            {
                EntityHandle candidate = idle[^1];
                idle.RemoveAt(idle.Count - 1);
                if (m_scene.IsValid(candidate) && Has(candidate))
                {
                    entity = candidate;
                }
            }
        }

        bool reused = entity.IsAssigned;
        if (!reused)
        {
            entity = m_scene.CreateEntity("Particle Effect");
            ref ParticleEffectComponent component = ref Add(entity);
            component.EffectAsset = new Ref<ParticleEffectResource>(effect);
            component.EffectAsset.Bind(Resources);
        }

        m_scene.SetLocalPosition(entity, position);
        m_scene.SetLocalRotation(entity, rotation);
        if (reused)
        {
            m_scene.SetActive(entity, true);
            Restart(entity);
        }

        m_pooledPlaying.Add(new Pooled(entity, effect));
        return entity;
    }

    public EntityHandle PlayAt(Guid effect, Float3 position) =>
        PlayAt(effect, position, Quaternion.Identity);

    /// PlayAt the effect at content path `path` ("Effects/Spark"). Invalid when the path names no
    /// particle effect, which the manager says once.
    public EntityHandle PlayAt(string path, Float3 position, Quaternion rotation)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (Resources == null)
        {
            return EntityHandle.Invalid;
        }

        return Resources.Find<ParticleEffectResource>(path).IsNull
            ? EntityHandle.Invalid
            : PlayAt(Resources.IdAt(path), position, rotation);
    }

    public EntityHandle PlayAt(string path, Float3 position) =>
        PlayAt(path, position, Quaternion.Identity);

    /// How many entities PlayAt keeps waiting to play `effect` again.
    public int PooledIdleCount(Guid effect) =>
        m_pooledIdle.TryGetValue(effect, out List<EntityHandle>? idle) ? idle.Count : 0;

    /// Freezes the whole simulation for this effect, live particles included. Distinct from
    /// Stop, which lets what is already alive run out.
    public void SetPaused(EntityHandle entity, bool paused)
    {
        ParticleEffectInstance? instance = Instance(entity);
        if (instance != null)
        {
            instance.IsActive = !paused;
        }
    }

    public override IScenePlayback AsPlayback => this;

    /// True while the effect is still emitting or still has live particles, and while one set to
    /// play has not attached yet (its effect still loading), so a transient entity spawned with it
    /// is not taken for finished before it starts. An effect that failed to load has ended.
    public bool IsPlaying(EntityHandle entity)
    {
        if (!Has(entity))
        {
            return false;
        }

        ref readonly ParticleEffectComponent component = ref Get(entity);
        if (component.Instance != null)
        {
            return !component.Instance.IsFinished;
        }

        bool willPlay = (component.PlayRequest == ParticlePlayRequest.Play)
            || ((component.PlayRequest == ParticlePlayRequest.None) && component.AutoPlay);
        return willPlay && (component.EffectAsset.HasValue
            || ((component.EffectAsset.Id != Guid.Empty)
                && (component.EffectAsset.State != Diligent.Resource.ResourceState.Failed)));
    }

    /// Attaches a resource for its RENDER RESOURCES only, without re cloning the effect.
    ///
    /// An editor's preview keeps its live borrowed effect for the simulation, so a scalar edit
    /// stays live, while the resolved meshes, textures and materials still drive what draws.
    /// The caller owns the resource and rebuilds it when the effect's references change.
    public void SetRenderResources(EntityHandle entity, ParticleEffectResource? resource)
    {
        if (Has(entity))
        {
            Edit(entity).AttachedResource = resource;
        }
    }

    /// The scene drives the simulation: advance every instance before extraction runs, in
    /// PostTransform, once the transforms are final. Earlier, an effect spawned this frame
    /// (a prefab placed by a behaviour's update) would read its not yet composed world
    /// position, the origin, and a one-shot burst would go off there.
    public override void OnUpdate(ScenePhase phase, float deltaTime)
    {
        if ((phase != ScenePhase.PostTransform) || (m_scene == null))
        {
            return;
        }

        using (ProfileScope("Particles.Simulate"))
        {
            // The point the back to front sort and the camera facing ribbons work from: the
            // scene's primary camera, refreshed every tick. Without it both faced the origin.
            ViewCamera camera = new ViewCamera();
            if (RenderExtract.ExtractPrimaryCamera(m_scene, ref camera))
            {
                m_cameraPos = camera.Position;
            }

            ForEachEdit((ref ParticleEffectComponent component, EntityHandle owner) =>
                Simulate(ref component, owner, deltaTime));
            ReturnPlayedOut();
        }
    }

    /// PlayAt's entities whose effect has played out go back to the pool, inactive; one destroyed
    /// from outside is forgotten.
    private void ReturnPlayedOut()
    {
        for (int i = m_pooledPlaying.Count - 1; i >= 0; i--)
        {
            Pooled pooled = m_pooledPlaying[i];
            if (!m_scene!.IsValid(pooled.Entity) || !Has(pooled.Entity))
            {
                m_pooledPlaying.RemoveAt(i);
                continue;
            }

            if (IsPlaying(pooled.Entity))
            {
                continue;
            }

            m_scene.SetActive(pooled.Entity, false);
            if (!m_pooledIdle.TryGetValue(pooled.Effect, out List<EntityHandle>? idle))
            {
                idle = [];
                m_pooledIdle[pooled.Effect] = idle;
            }

            idle.Add(pooled.Entity);
            m_pooledPlaying.RemoveAt(i);
        }
    }

    private readonly record struct Pooled(EntityHandle Entity, Guid Effect);

    /// Packs each visible system's live particles into the snapshot. Called during this
    /// scene's extraction.
    public void ExtractRenderData(ExtractedScene snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        using (ProfileScope("Particles.Extract"))
        {
            m_scratchUsed = 0;
            m_xformUsed = 0;
            m_tintUsed = 0;
            m_trailUsed = 0;

            ForEach((in ParticleEffectComponent component, EntityHandle owner) =>
                ExtractComponent(in component, owner, snapshot));
        }
    }

    protected override void OnComponentCreated(ref ParticleEffectComponent component,
        EntityHandle entity) => component.EffectMaterialCache = [];

    protected override void OnComponentDestroyed(ref ParticleEffectComponent component,
        EntityHandle entity)
    {
        component.Instance = null;
        component.OwnedEffect = null;
        component.EffectMaterialCache = null;
        component.Effect = null;
        component.AttachedResource = null;
        ResourceHold.Drop(ref component.AttachedHold);
    }

    /// The shader's orientation mode: camera facing, camera facing about the vertical, or flat
    /// in the world plane.
    private static float OrientationMode(ParticleRenderMode mode) => mode switch
    {
        ParticleRenderMode.VerticalBillboard => 1.0f,
        ParticleRenderMode.HorizontalBillboard => 2.0f,
        _ => 0.0f,
    };

    /// The largest particle in the system, which pads the bounds so a big one near the edge is
    /// not culled by a radius measured to its centre.
    private static float LargestSize(ParticleSystem system)
    {
        CPUStream<Float2>? sizes = system.Streams.Sizes;
        if (sizes == null)
        {
            return 0.5f;
        }

        float largest = 0.0f;
        for (int i = 0; i < system.AliveCount; i++)
        {
            largest = Max(largest, Max(sizes[i].X, sizes[i].Y));
        }

        return largest;
    }

    /// A mesh particle's material blend maps onto a category the same way a regular mesh's
    /// does: opaque and masked keep their pass, a distortion material draws in the distortion
    /// pass, and everything else is transparent.
    private static ushort MeshCategoryFor(Material? material)
    {
        if (material == null)
        {
            return RenderCategories.Opaque;
        }

        return material.Pipeline.BlendMode switch
        {
            Diligent.Materials.BlendMode.Opaque => RenderCategories.Opaque,
            Diligent.Materials.BlendMode.Masked => RenderCategories.Masked,
            Diligent.Materials.BlendMode.Distortion => RenderCategories.Distortion,
            _ => RenderCategories.Transparent,
        };
    }

    /// `u` runs along the ribbon (TrailTextureMode) and `v` across it, so its edges take the
    /// texture's top and bottom.
    private static void PushTrailVertex(List<TrailVertex> vertices, Float3 position, float u,
        float v, Float4 color, ref Float3 boundsMin, ref Float3 boundsMax)
    {
        vertices.Add(new TrailVertex
        {
            Position = position,
            TexCoord = new Float2(u, v),
            Color = color,
        });

        boundsMin = new Float3(Min(boundsMin.X, position.X), Min(boundsMin.Y, position.Y),
            Min(boundsMin.Z, position.Z));
        boundsMax = new Float3(Max(boundsMax.X, position.X), Max(boundsMax.Y, position.Y),
            Max(boundsMax.Z, position.Z));
    }

    /// A system's texture: the cooked resource's own per system one, which follows a hot
    /// reload, or the raw view code set on the component.
    private static TextureViewHandle SystemTextureView(in ParticleEffectComponent component,
        int systemIndex)
    {
        ParticleEffectResource? resource = component.EffectAsset.Get;
        if (resource != null)
        {
            ParticleSystem? system = resource.Effect.GetSystem(systemIndex);
            Diligent.Textures.Resource.Texture? texture = system?.TextureRef.Get;
            if (texture != null)
            {
                return texture.View;
            }
        }

        return component.Texture;
    }

    private ParticleEffectInstance? Instance(EntityHandle entity) =>
        Has(entity) ? Get(entity).Instance : null;

    /// Records what the player asked for and hands back the instance to apply it to, null
    /// while no effect is attached.
    private ParticleEffectInstance? Request(EntityHandle entity, ParticlePlayRequest request)
    {
        if (!Has(entity))
        {
            return null;
        }

        ref ParticleEffectComponent component = ref Edit(entity);
        component.PlayRequest = request;
        return component.Instance;
    }

    /// A fresh instance emits; this stops it when the player asked it to, or when nothing has
    /// been asked and the component does not play on its own.
    private static void HoldUnlessPlaying(ref ParticleEffectComponent component)
    {
        bool play = (component.PlayRequest == ParticlePlayRequest.Play)
            || ((component.PlayRequest == ParticlePlayRequest.None) && component.AutoPlay);
        if (!play)
        {
            component.Instance?.Stop();
        }
    }

    private void Simulate(ref ParticleEffectComponent component, EntityHandle owner,
        float deltaTime)
    {
        // Frozen: no simulation and no emission, and the live particles hold where they are.
        if (!m_scene!.IsEffectivelyActive(owner))
        {
            return;
        }

        // Attach or re attach when the reference's resolved product CHANGED: a pick, a scene
        // load's resolve, or a hot reload swapping what sits behind the proxy.
        ParticleEffectResource? resource = component.EffectAsset.Get;
        if (!ReferenceEquals(resource, component.AttachedResource) && (resource != null))
        {
            AttachResource(ref component, resource);

            // Held while attached: a reference re-pointed at an effect still loading keeps
            // drawing this one until the new one attaches.
            ResourceHold.Replace(ref component.AttachedHold, component.EffectAsset.Handle);
        }

        if (component.Instance == null)
        {
            return;
        }

        component.Instance.Position = m_scene.GetWorldPosition(owner);
        component.Instance.Rotation = m_scene.GetWorldRotation(owner);
        component.Instance.Update(deltaTime, m_cameraPos);
    }

    private void ExtractComponent(in ParticleEffectComponent component, EntityHandle owner,
        ExtractedScene snapshot)
    {
        // A frozen effect does not RENDER either, which is what makes deactivation read as
        // gone rather than as paused mid frame.
        if (!component.Visible || (component.Instance == null)
            || ((m_scene != null) && !m_scene.IsEffectivelyActive(owner)))
        {
            return;
        }

        m_emitterWorld = (m_scene != null) ? m_scene.GetWorldMatrix(owner) : Float4x4.Identity();
        m_sizeScale = component.SizeScale;

        ParticleEffect? effect = component.Instance.Effect;
        if (effect == null)
        {
            return;
        }

        for (int s = 0; s < effect.SystemCount; s++)
        {
            ParticleSystem? system = effect.GetSystem(s);
            if (system == null)
            {
                continue;
            }

            if (system.RenderMode == ParticleRenderMode.Mesh)
            {
                ExtractMeshSystem(system, in component, owner, s, snapshot);
                continue;
            }

            if (system.RenderMode == ParticleRenderMode.Trail)
            {
                ExtractTrailSystem(system, in component, s, snapshot);
                continue;
            }

            int alive = system.AliveCount;
            if (alive <= 0)
            {
                continue;
            }

            // A light mode system illuminates the scene as well as drawing its billboards.
            if (system.RenderMode == ParticleRenderMode.Light)
            {
                ExtractLights(system, in component, snapshot);
            }

            ParticleBillboardInstance[] scratch = AcquireScratch(alive);

            Float3 boundsMin = new Float3(1e30f, 1e30f, 1e30f);
            Float3 boundsMax = new Float3(-1e30f, -1e30f, -1e30f);

            // Only an ALPHA blended system needs ordering: additive and multiplicative
            // compositing are order independent, so sorting them would cost for nothing.
            ReadOnlySpan<int> order =
                (system.SortParticles && (system.BlendMode == ParticleBlendMode.Alpha))
                    ? BuildBackToFrontOrder(system)
                    : default;

            PackBillboards(system, scratch, ref boundsMin, ref boundsMax, order);

            ParticleBillboardRenderData data = snapshot.Add<ParticleBillboardRenderData>();
            data.Category = CategoryOf(system, component.PostTonemap);
            data.RendererId = m_billboardRendererId;
            data.Instances = new ReadOnlyMemory<ParticleBillboardInstance>(scratch, 0, alive);
            data.Count = (uint)alive;
            data.Texture = SystemTextureView(in component, s);
            data.Blend = system.BlendMode;
            data.Distortion = DistortionOf(system);

            Float3 center = (boundsMin + boundsMax) * 0.5f;
            data.WorldCenter = center;
            data.WorldRadius = Length(boundsMax - center) + (LargestSize(system) * m_sizeScale);
        }
    }

    /// `order` remaps an output slot onto a source particle, or is empty for the identity.
    private void PackBillboards(ParticleSystem system, ParticleBillboardInstance[] output,
        ref Float3 boundsMin, ref Float3 boundsMax, ReadOnlySpan<int> order)
    {
        ParticleStreamContainer streams = system.Streams;
        CPUStream<Float3>? positions = streams.Positions;
        CPUStream<Float2>? sizes = streams.Sizes;
        CPUStream<Float4>? colors = streams.Colors;
        CPUStream<float>? rotations = streams.Rotations;
        CPUStream<Float3>? velocities = streams.Velocities;
        CPUStream<float>? ages = streams.Ages;
        CPUStream<float>? lifetimes = streams.Lifetimes;

        bool stretch = system.RenderMode == ParticleRenderMode.StretchedBillboard;
        float mode = OrientationMode(system.RenderMode);

        // Nought means no soft fade at all.
        float softDistance = system.SoftParticles ? system.SoftDistance : 0.0f;
        bool flipbook = system.Flipbook.IsActive;
        CPUStream<float>? flipbookStarts = system.Flipbook.RandomStart
            ? streams.FlipbookStarts
            : null;
        int alive = system.AliveCount;

        // A LOCALLY simulated system's particles are in the emitter's frame, so they re base
        // through it here rather than the simulation paying for it every step.
        bool localSpace = system.SimulationSpace == ParticleSpace.Local;
        Float4x4 transform = localSpace ? m_emitterWorld : Float4x4.Identity();

        for (int k = 0; k < alive; k++)
        {
            int i = order.IsEmpty ? k : order[k];

            Float3 position = (positions != null) ? positions[i] : Float3.Zero;
            if (localSpace)
            {
                position = TransformPoint(position, transform);
            }

            Float2 size = ((sizes != null) ? sizes[i] : new Float2(0.1f, 0.1f)) * m_sizeScale;

            ref ParticleBillboardInstance instance = ref output[k];
            instance.Position = position;
            instance.Width = size.X;
            instance.Height = size.Y;
            instance.Rotation = (rotations != null) ? rotations[i] : 0.0f;
            instance.Mode = mode;
            instance.SoftDistance = softDistance;
            instance.DepthBias = system.DepthBias;
            instance.Color = (colors != null)
                ? ParticleBillboardInstance.ColorToLinear(colors[i])
                : new Float4(1.0f, 1.0f, 1.0f, 1.0f);

            float lifeRatio = ((ages != null) && (lifetimes != null) && (lifetimes[i] > 0.0f))
                ? ages[i] / lifetimes[i]
                : 0.0f;
            instance.UvRect = flipbook
                ? system.Flipbook.FrameUV(lifeRatio, (ages != null) ? ages[i] : 0.0f,
                    (flipbookStarts != null) ? flipbookStarts[i] : 0.0f)
                : new Float4(0.0f, 0.0f, 1.0f, 1.0f);

            Float3 velocity = (stretch && (velocities != null)) ? velocities[i] : Float3.Zero;
            if (localSpace && stretch)
            {
                velocity = TransformDirection(velocity, transform);
            }

            instance.Velocity = velocity;
            instance.Stretch = stretch ? system.StretchScale : 0.0f;

            boundsMin = new Float3(Min(boundsMin.X, position.X), Min(boundsMin.Y, position.Y),
                Min(boundsMin.Z, position.Z));
            boundsMax = new Float3(Max(boundsMax.X, position.X), Max(boundsMax.Y, position.Y),
                Max(boundsMax.Z, position.Z));
        }
    }

    /// The alive particles ordered FARTHEST first, so an alpha blended system composites
    /// correctly where its particles overlap.
    private ReadOnlySpan<int> BuildBackToFrontOrder(ParticleSystem system)
    {
        using (ProfileScope("Particles.Sort"))
        {
            int alive = system.AliveCount;
            CPUStream<Float3>? positions = system.Streams.Positions;
            if (positions == null)
            {
                return default;
            }

            bool localSpace = system.SimulationSpace == ParticleSpace.Local;
            Resize(m_sortOrder, alive);
            Resize(m_sortDistance, alive);

            for (int i = 0; i < alive; i++)
            {
                Float3 position = positions[i];
                if (localSpace)
                {
                    position = TransformPoint(position, m_emitterWorld);
                }

                m_sortOrder[i] = i;
                m_sortDistance[i] = LengthSquared(position - m_cameraPos);
            }

            List<float> distances = m_sortDistance;
            m_sortOrder.Sort((a, b) =>
            {
                float da = distances[a];
                float db = distances[b];
                return (da > db) ? -1 : ((da < db) ? 1 : 0);
            });

            return System.Runtime.InteropServices.CollectionsMarshal.AsSpan(m_sortOrder);
        }
    }

    /// A mesh mode system rides the INSTANCED MESH path: no new renderer, the same persistent
    /// buffer machinery a scattered set uses, with a bumped version each frame because the
    /// transforms are new every frame.
    private void ExtractMeshSystem(ParticleSystem system,
        in ParticleEffectComponent component, EntityHandle owner, int systemIndex,
        ExtractedScene snapshot)
    {
        // The references come BOUND on the attached resource's systems, which is the live
        // product on the cooked path and the preview's own on the editor path. It is null on
        // the bare code path, where an application built the effect and there are no resources
        // at all.
        ParticleEffectResource? resource = component.AttachedResource;

        // The COMPONENT's mesh WINS, being the per placement override, and the system's
        // resolved one is the fallback. The scale follows whichever mesh is drawn.
        Diligent.Geometry.StaticMesh? componentMesh = component.Mesh.Get;
        ParticleSystem? bound = resource?.Effect.GetSystem(systemIndex);
        Diligent.Geometry.StaticMesh? effectMesh = bound?.MeshRef.Get;
        Diligent.Geometry.StaticMesh? mesh = componentMesh ?? effectMesh;
        float meshScale = ((componentMesh != null) ? component.MeshScale : system.MeshScale)
            * m_sizeScale;

        // The material follows the same rule. When the fallback is used, this refreshes the
        // component's cache for the system so the snapshot can borrow a stable per submesh
        // array for the frame, which mirrors what the mesh component does and for the same
        // reason: a late cook heals rather than staying null until the scene is reopened.
        List<Material?>? materialCache = null;
        if ((component.Material.Get == null) && (bound != null)
            && (component.EffectMaterialCache != null))
        {
            while (component.EffectMaterialCache.Count <= systemIndex)
            {
                component.EffectMaterialCache.Add([]);
            }

            List<Material?> cache = component.EffectMaterialCache[systemIndex];
            cache.Clear();
            foreach (Ref<Material> material in bound.MaterialRefs)
            {
                cache.Add(material.Get);
            }

            if (cache.Count != 0)
            {
                materialCache = cache;
            }
        }

        Material? chosen = component.Material.Get;
        if ((chosen == null) && (materialCache != null))
        {
            chosen = materialCache[0];
        }

        int alive = system.AliveCount;
        if ((alive <= 0) || (mesh == null))
        {
            return;
        }

        Float4x4[] transforms = AcquireXformScratch(alive);
        Color[] tints = AcquireTintScratch(alive);

        Float3 boundsMin = new Float3(1e30f, 1e30f, 1e30f);
        Float3 boundsMax = new Float3(-1e30f, -1e30f, -1e30f);
        PackMeshTransforms(system, meshScale, transforms, tints, ref boundsMin, ref boundsMax);

        MultiMeshRenderData data = snapshot.Add<MultiMeshRenderData>();
        data.MultiMesh = true;
        data.Key = ((ulong)owner.Index << 16) | ((ulong)(uint)systemIndex & 0xFFFF);
        data.Transforms = new ReadOnlyMemory<Float4x4>(transforms, 0, alive);
        data.Tints = new ReadOnlyMemory<Color>(tints, 0, alive);
        data.InstanceCount = (uint)alive;

        // Dynamic: the transforms change every frame, so the upload cannot be skipped.
        data.Version = ++m_meshVersion;
        data.Mesh = mesh;
        data.Material = chosen;

        // More than one slot means the renderer routes each submesh by its own index, falling
        // back to the whole mesh material for a null or out of range one. A single slot leaves
        // this empty and the whole mesh material covers everything.
        bool perSubmesh = (materialCache != null) && (materialCache.Count > 1);
        data.SubmeshMaterials = perSubmesh
            ? new ReadOnlyMemory<Material?>(materialCache!.ToArray())
            : default;

        // The mesh renderer, by its REAL registration id: first registered is only the usual
        // case, not a guarantee.
        data.RendererId = m_meshRendererId;
        data.Category = MeshCategoryFor(chosen);

        Float3 center = (boundsMin + boundsMax) * 0.5f;
        data.WorldCenter = center;
        data.WorldRadius = Length(boundsMax - center) + (LargestSize(system) * meshScale);
    }

    private void PackMeshTransforms(ParticleSystem system, float meshScale,
        Float4x4[] transforms, Color[] tints, ref Float3 boundsMin, ref Float3 boundsMax)
    {
        ParticleStreamContainer streams = system.Streams;
        CPUStream<Float3>? positions = streams.Positions;
        CPUStream<Float2>? sizes = streams.Sizes;
        CPUStream<Float4>? colors = streams.Colors;
        CPUStream<Float3>? axes = streams.Axes;
        CPUStream<float>? rotations = streams.Rotations;

        bool localSpace = system.SimulationSpace == ParticleSpace.Local;
        int alive = system.AliveCount;

        for (int i = 0; i < alive; i++)
        {
            Float3 position = (positions != null) ? positions[i] : Float3.Zero;
            // Its height from the size's Y and its width and depth from X, so a size authored
            // with separate axes squashes or stretches the mesh as it does a billboard.
            Float2 size = ((sizes != null) ? sizes[i] : new Float2(0.1f, 0.1f)) * meshScale;

            Transform transform = new Transform
            {
                Position = position,
                Scale = new Float3(size.X, size.Y, size.X),
            };

            if (rotations != null)
            {
                Float3 axis = (axes != null) ? axes[i] : Float3.UnitY;
                transform.Rotation = Quaternion.FromAxisAngle(
                    (LengthSquared(axis) > 1e-6f) ? Normalized(axis) : Float3.UnitY,
                    rotations[i]);
            }

            // A local particle reaches the world through its emitter.
            transforms[i] = localSpace
                ? transform.ToMatrix() * m_emitterWorld
                : transform.ToMatrix();

            Float3 worldPosition = localSpace
                ? TransformPoint(position, m_emitterWorld)
                : position;
            Float4 color = (colors != null)
                ? ParticleBillboardInstance.ColorToLinear(colors[i])
                : new Float4(1.0f, 1.0f, 1.0f, 1.0f);
            tints[i] = new Color(color.X, color.Y, color.Z, color.W);

            boundsMin = new Float3(Min(boundsMin.X, worldPosition.X),
                Min(boundsMin.Y, worldPosition.Y), Min(boundsMin.Z, worldPosition.Z));
            boundsMax = new Float3(Max(boundsMax.X, worldPosition.X),
                Max(boundsMax.Y, worldPosition.Y), Max(boundsMax.Z, worldPosition.Z));
        }
    }

    /// A point light per particle, capped and evenly strided so the set stays under the
    /// forward pass's budget, coloured by the particle and faded by its alpha.
    private void ExtractLights(ParticleSystem system, in ParticleEffectComponent component,
        ExtractedScene snapshot)
    {
        CPUStream<Float3>? positions = system.Streams.Positions;
        if (positions == null)
        {
            return;
        }

        CPUStream<Float4>? colors = system.Streams.Colors;
        int alive = system.AliveCount;
        int cap = Min(alive, LightParticleCap);
        int step = Max(1, alive / Max(cap, 1));

        int added = 0;
        int i = 0;
        while ((added < cap) && (i < alive))
        {
            Float4 color = (colors != null)
                ? ParticleBillboardInstance.ColorToLinear(colors[i])
                : new Float4(1.0f, 1.0f, 1.0f, 1.0f);

            GpuLight light = new GpuLight
            {
                PositionWS = (system.SimulationSpace == ParticleSpace.Local)
                    ? TransformPoint(positions[i], m_emitterWorld)
                    : positions[i],
                Range = component.LightRange,
                Color = new Float3(color.X, color.Y, color.Z),

                // Faded by the particle's own alpha, so a light dies with the particle.
                Intensity = component.LightIntensity * color.W,
                DirectionWS = new Float3(0.0f, -1.0f, 0.0f),

                // A point light.
                Type = 1.0f,

                // Particles cast no shadows.
                ShadowIndex = -1.0f,
            };

            snapshot.AddLight(light);

            i += step;
            added++;
        }
    }

    /// A ribbon from each live particle's recorded points: every consecutive pair becomes a
    /// quad whose side is perpendicular to BOTH the segment and the view, so the ribbon always
    /// faces the camera. The width tapers along the trail and the alpha fades with each
    /// point's age.
    private void ExtractTrailSystem(ParticleSystem system,
        in ParticleEffectComponent component, int systemIndex, ExtractedScene snapshot)
    {
        int maxPoints = system.TrailMaxPoints;
        int alive = system.AliveCount;
        if ((maxPoints < 2) || (alive <= 0))
        {
            return;
        }

        TrailSettings settings = system.Trail;
        Span<ParticleTrailState> states = system.TrailStates;
        Span<TrailPoint> points = system.TrailPoints;
        float now = system.TotalTime;
        float inverseLife = 1.0f / Max(settings.Lifetime, 1e-3f);
        bool localSpace = system.SimulationSpace == ParticleSpace.Local;
        bool stretch = settings.TextureMode == TrailTextureMode.Stretch;

        List<TrailVertex> vertices = AcquireTrailScratch();
        vertices.Clear();

        Float3 boundsMin = new Float3(1e30f, 1e30f, 1e30f);
        Float3 boundsMax = new Float3(-1e30f, -1e30f, -1e30f);

        for (int p = 0; p < alive; p++)
        {
            ParticleTrailState state = states[p];
            int count = Min(state.Count, maxPoints);
            if (count < 2)
            {
                continue;
            }

            int baseIndex = p * maxPoints;
            for (int k = 0; (k + 1) < count; k++)
            {
                // The ring runs newest to oldest, so this walks BACKWARDS from the head.
                int i0 = baseIndex + (((state.Head - k) % maxPoints + maxPoints) % maxPoints);
                int i1 = baseIndex
                    + (((state.Head - (k + 1)) % maxPoints + maxPoints) % maxPoints);
                TrailPoint p0 = points[i0];
                TrailPoint p1 = points[i1];

                Float3 pos0 = localSpace
                    ? TransformPoint(p0.Position, m_emitterWorld)
                    : p0.Position;
                Float3 pos1 = localSpace
                    ? TransformPoint(p1.Position, m_emitterWorld)
                    : p1.Position;

                Float3 segment = pos0 - pos1;
                if (LengthSquared(segment) < 1e-8f)
                {
                    continue;
                }

                Float3 mid = (pos0 + pos1) * 0.5f;
                Float3 view = Normalized(mid - m_cameraPos);
                Float3 side = Cross(Normalized(segment), view);
                if (LengthSquared(side) < 1e-8f)
                {
                    continue;
                }

                side = Normalized(side);

                // Nought at the newest end through one at the oldest.
                float f0 = (float)k / (count - 1);
                float f1 = (float)(k + 1) / (count - 1);
                float w0 = Lerp(settings.WidthStart, settings.WidthEnd, f0) * 0.5f * m_sizeScale;
                float w1 = Lerp(settings.WidthStart, settings.WidthEnd, f1) * 0.5f * m_sizeScale;

                float a0 = Clamp(1.0f - ((now - p0.RecordTime) * inverseLife), 0.0f, 1.0f);
                float a1 = Clamp(1.0f - ((now - p1.RecordTime) * inverseLife), 0.0f, 1.0f);
                Float4 linear0 = ParticleBillboardInstance.ColorToLinear(p0.Color);
                Float4 linear1 = ParticleBillboardInstance.ColorToLinear(p1.Color);
                Float4 c0 = new Float4(linear0.X, linear0.Y, linear0.Z, linear0.W * a0);
                Float4 c1 = new Float4(linear1.X, linear1.Y, linear1.Z, linear1.W * a1);

                Float3 l0 = pos0 + (side * w0);
                Float3 r0 = pos0 - (side * w0);
                Float3 l1 = pos1 + (side * w1);
                Float3 r1 = pos1 - (side * w1);

                // Along it: the centre column, or newest to oldest over the texture's width.
                float u0 = stretch ? f0 : 0.5f;
                float u1 = stretch ? f1 : 0.5f;
                PushTrailVertex(vertices, l0, u0, 0.0f, c0, ref boundsMin, ref boundsMax);
                PushTrailVertex(vertices, r0, u0, 1.0f, c0, ref boundsMin, ref boundsMax);
                PushTrailVertex(vertices, l1, u1, 0.0f, c1, ref boundsMin, ref boundsMax);
                PushTrailVertex(vertices, r0, u0, 1.0f, c0, ref boundsMin, ref boundsMax);
                PushTrailVertex(vertices, r1, u1, 1.0f, c1, ref boundsMin, ref boundsMax);
                PushTrailVertex(vertices, l1, u1, 0.0f, c1, ref boundsMin, ref boundsMax);
            }
        }

        if (vertices.Count == 0)
        {
            return;
        }

        ParticleTrailRenderData data = snapshot.Add<ParticleTrailRenderData>();
        data.Category = CategoryOf(system, component.PostTonemap);

        // The ribbons ride the same renderer id as the billboards; the kind tells them apart.
        data.RendererId = m_billboardRendererId;
        data.Vertices = new ReadOnlyMemory<TrailVertex>(vertices.ToArray());
        data.VertexCount = (uint)vertices.Count;
        data.Texture = SystemTextureView(in component, systemIndex);
        data.Blend = system.BlendMode;
        data.Distortion = DistortionOf(system);

        Float3 center = (boundsMin + boundsMax) * 0.5f;
        data.WorldCenter = center;
        data.WorldRadius = Length(boundsMax - center) + (settings.WidthStart * m_sizeScale);
    }

    /// A distorting system draws offsets, not colour, in a category of its own. Otherwise drawn
    /// after tonemap means world UI, with the sprites that keep their authored colours.
    private static ushort CategoryOf(ParticleSystem system, bool postTonemap) =>
        (system.BlendMode == ParticleBlendMode.Distortion) ? RenderCategories.Distortion
        : postTonemap ? RenderCategories.WorldUI
        : RenderCategories.Transparent;

    private static Distortion DistortionOf(ParticleSystem system) => new Distortion
    {
        Shape = system.DistortionShape,
        Strength = system.DistortionStrength,
        Scroll = system.DistortionScroll,
        Radius = system.DistortionRadius,
        Width = system.DistortionWidth,
    };

    /// A pool buffer at least `count` long, borrowed for the frame.
    ///
    /// THE BUFFERS ARE ARRAYS, where the Beef took a pointer into a pooled List: a render data
    /// borrows a ReadOnlyMemory over one, so the pool growing never moves a live buffer and
    /// nothing holds a raw pointer across the frame.
    private ParticleBillboardInstance[] AcquireScratch(int count)
    {
        if (m_scratchUsed >= m_scratch.Count)
        {
            m_scratch.Add(new ParticleBillboardInstance[Max(count, 64)]);
        }
        else if (m_scratch[m_scratchUsed].Length < count)
        {
            m_scratch[m_scratchUsed] = new ParticleBillboardInstance[count];
        }

        return m_scratch[m_scratchUsed++];
    }

    private Float4x4[] AcquireXformScratch(int count)
    {
        if (m_xformUsed >= m_xformScratch.Count)
        {
            m_xformScratch.Add(new Float4x4[Max(count, 64)]);
        }
        else if (m_xformScratch[m_xformUsed].Length < count)
        {
            m_xformScratch[m_xformUsed] = new Float4x4[count];
        }

        return m_xformScratch[m_xformUsed++];
    }

    private Color[] AcquireTintScratch(int count)
    {
        if (m_tintUsed >= m_tintScratch.Count)
        {
            m_tintScratch.Add(new Color[Max(count, 64)]);
        }
        else if (m_tintScratch[m_tintUsed].Length < count)
        {
            m_tintScratch[m_tintUsed] = new Color[count];
        }

        return m_tintScratch[m_tintUsed++];
    }

    private List<TrailVertex> AcquireTrailScratch()
    {
        if (m_trailUsed >= m_trailScratch.Count)
        {
            m_trailScratch.Add([]);
        }

        return m_trailScratch[m_trailUsed++];
    }

    /// A list grown or shrunk to `count` elements, as the Beef's List.Resize did.
    private static void Resize<T>(List<T> list, int count)
        where T : new()
    {
        while (list.Count > count)
        {
            list.RemoveAt(list.Count - 1);
        }

        while (list.Count < count)
        {
            list.Add(new T());
        }
    }
}
