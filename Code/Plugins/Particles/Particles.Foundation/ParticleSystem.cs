namespace Particles;

using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Reflection;
using Diligent.Geometry;
using Diligent.Materials;
using Diligent.Resource;
using Diligent.Textures.Resource;
using static Diligent.Core.Math;

/// One emitter's worth of particles: the timing, the modules, the streams and the per frame
/// loop.
///
/// The system owns its modules and its streams. Module order MATTERS in both lists, so an
/// editor reordering them changes the result.
[Reflect]
public sealed class ParticleSystem
{
    // Every authored field reflected, each row where it does something (VisibleWhen of the render
    // mode's raw value: 0 to 3 the billboards, 4 a mesh, 5 a trail, 6 a light): a texture for the
    // billboards and the trail, a flipbook for the billboards, a mesh and its materials for a
    // mesh.

    /// The cap on events reported in one frame. A bound rather than a growing list, because
    /// the events feed sub emitters and an unbounded burst of them is an unbounded burst of
    /// spawns.
    public const int MaxEventsPerFrame = 64;

    private const ulong DefaultSeed = 0x9E3779B97F4A7C15UL;

    public string Name = string.Empty;

    [DisplayName("Simulation")]
    public SimulationMode DesiredMode = SimulationMode.CPU;

    [DisplayName("Space")]
    public ParticleSpace SimulationSpace = ParticleSpace.World;

    /// Where it emits from, in its entity's frame: a flash at chest height over a ring on the
    /// ground, in one effect. It turns with the entity as the shapes do.
    [Description("Where it emits from, relative to its entity")]
    public Float3 Offset = new Float3(0, 0, 0);

    public ParticleBlendMode BlendMode = ParticleBlendMode.Alpha;
    public ParticleRenderMode RenderMode = ParticleRenderMode.Billboard;

    /// Where a distorting system's offset comes from. A trail reads its texture as an offset
    /// map whatever this says: a ribbon has no centre for a ring or a swirl.
    [VisibleWhen("BlendMode=4")]
    public DistortionShape DistortionShape = DistortionShape.Texture;

    /// How far the picture behind moves, in world units on the particle, at the shape's
    /// strongest; each particle's alpha scales it.
    [Range(-2, 2, 0.01f)]
    [VisibleWhen("BlendMode=4")]
    public float DistortionStrength = 0.1f;

    /// Texture coordinates per second the offset map slides by.
    [VisibleWhen("BlendMode=4")]
    public Float2 DistortionScroll = new Float2(0, 0);

    /// The ring's centre line, from the particle's centre (0) to its edge (1).
    [DisplayName("Ring Radius")]
    [Range(0, 1, 0.01f)]
    [VisibleWhen("BlendMode=4")]
    public float DistortionRadius = 0.5f;

    /// The ring's width either side of its centre line.
    [DisplayName("Ring Width")]
    [Range(0.01f, 1, 0.01f)]
    [VisibleWhen("BlendMode=4")]
    public float DistortionWidth = 0.25f;

    /// The billboard sheet, bound where the effect loads (its factory, the editor's preview);
    /// the cook sets it from the texture an asset names. None is untextured (the soft dot).
    [DisplayName("Texture")]
    [VisibleWhen("RenderMode=0,1,2,3,5")]
    public Ref<Texture> TextureRef = new Ref<Texture>(Guid.Empty);

    /// The per particle mesh for a mesh mode system. None leaves the component's mesh to draw.
    [DisplayName("Mesh")]
    [VisibleWhen("RenderMode=4")]
    public Ref<StaticMesh> MeshRef = new Ref<StaticMesh>(Guid.Empty);

    [VisibleWhen("RenderMode=4")]
    public float MeshScale = 1.0f;

    public bool SortParticles;

    /// Fades a billboard where it approaches the surface behind it, over SoftDistance world
    /// units. Read every frame, so it toggles live.
    public bool SoftParticles = true;

    [Range(0, 10, 0.01f)]
    [VisibleWhen("SoftParticles")]
    public float SoftDistance = 0.6f;

    /// How far toward the camera a billboard is depth tested, in world units: an impact flash at
    /// a target shows in front of the target, while a wall nearer than that still hides it. Only
    /// its depth moves; where it draws on screen and its size do not.
    [Description("How far toward the camera it is depth tested, so it shows in front of what it hits")]
    [Range(0, 10, 0.01f)]
    [VisibleWhen("RenderMode=0,1,2,3,6")]
    public float DepthBias;

    /// How much a stretched billboard lengthens with speed: its length is its size times one
    /// plus its speed times this.
    [DisplayName("Stretch")]
    [Description("Length added per unit of speed, as a share of the size")]
    [Range(0, 2, 0.01f)]
    [VisibleWhen("RenderMode=1")]
    public float StretchScale = 0.1f;

    [VisibleWhen("RenderMode=5")]
    public TrailSettings Trail = TrailSettings.Default();

    [VisibleWhen("RenderMode=0,1,2,3")]
    public FlipbookSettings Flipbook = new FlipbookSettings();

    /// Simulated once on the first update, so the effect starts already running rather than
    /// visibly filling up.
    [Description("Seconds run before it shows, so it starts full")]
    public float PrewarmTime;

    // Distance based rate falloff. Nought on both disables it.
    [DisplayName("Fewer From")]
    [Description("Its rate falls from this distance; 0 never")]
    public float LodStartDistance;

    [DisplayName("Hidden From")]
    [Description("Not drawn past this distance; 0 always drawn")]
    public float LodCullDistance;

    [DisplayName("Fewest")]
    [Description("Its rate at its farthest, as a fraction")]
    [Range(0, 1, 0.01f)]
    public float LodMinRate = 0.1f;

    // Where the emitter is, and where it was, which is what gives it a velocity.
    // Runtime state, not authored: no rows.
    [Hidden]
    public Float3 Position = new Float3(0, 0, 0);

    [Hidden]
    public Float3 PrevPosition = new Float3(0, 0, 0);

    /// Which way the emitter faces: a world-space spawn's shape and start velocity turn by it,
    /// so an effect authored once plays the same way whichever way its entity faces. Runtime
    /// state, like Position.
    [Hidden]
    public Quaternion Rotation = Quaternion.Identity;

    // The modules, an editor's lists in place (its grid adds a module by type, removes and moves
    // them; DeclareModuleStreams after).
    [InspectorField]
    [DisplayName("Initializers")]
    private readonly List<ParticleInitializer> m_initializers = [];

    [InspectorField]
    [DisplayName("Behaviors")]
    private readonly List<ParticleBehavior> m_behaviors = [];

    private readonly ParticleSimulator m_simulator = new CPUSimulator();

    // Per particle trail state, parallel to the streams, and one flat ring buffer per
    // particle at [index * TrailMaxPoints + slot].
    private readonly List<ParticleTrailState> m_trailStates = [];
    private readonly List<TrailPoint> m_trailPoints = [];

    private readonly ParticleEvent[] m_deathEvents = new ParticleEvent[MaxEventsPerFrame];
    private readonly ParticleEvent[] m_birthEvents = new ParticleEvent[MaxEventsPerFrame];

    private int m_maxParticles;
    private ParticleStreamContainer m_streams;
    private int m_trailCapacityPoints;

    private Diligent.Core.Random m_random;
    private ulong m_seed = DefaultSeed;
    private float m_totalTime;

    /// The last Step's delta time: the emitter velocity's divisor.
    private float m_stepDeltaTime;

    private float m_lodRateMultiplier = 1.0f;
    private bool m_prewarmed;

    /// False until the first step (and after a reset).
    private bool m_hasPrevPosition;

    private SimulationMode m_resolvedMode = SimulationMode.CPU;
    private int m_deathCount;
    private int m_birthCount;

    public ParticleSystem(int maxParticles, ulong seed = DefaultSeed)
    {
        m_maxParticles = maxParticles;
        m_streams = new ParticleStreamContainer(maxParticles);
        m_seed = seed;
        m_random = new Diligent.Core.Random(seed);
    }

    /// Per submesh materials for a mesh mode system, indexed by the submesh's material index.
    /// Slot nought doubles as the whole mesh material, so a single material mesh needs one
    /// entry.
    [DisplayName("Materials")]
    [VisibleWhen("RenderMode=4")]
    [Description("By the mesh's material slots; the first the whole mesh's")]
    //
    // A FIELD, not a get-only property, as every row the inspector shows must be: the editor's
    // field source walks a type's fields, so a list behind a property has no row and no add.
    public List<Ref<Material>> MaterialRefs = [];

    public ParticleEmitter Emitter = new ParticleEmitter();

    /// Sub-emitters: on this system's particles' births or deaths, each spawns into the effect's
    /// system it names (a spark that leaves smoke, a shell that bursts).
    [DisplayName("Sub-emitters")]
    public List<SubEmitterLink> SubEmitters = [];

    public ulong Seed => m_seed;

    public int MaxParticles => m_maxParticles;

    public int AliveCount => m_streams.AliveCount;

    public float TotalTime => m_totalTime;

    public float LodRateMultiplier => m_lodRateMultiplier;

    /// Culled AND drained: a system still holding particles has to keep simulating them out.
    public bool IsLodCulled => (m_lodRateMultiplier <= 0.0f) && (m_streams.AliveCount == 0);

    public ParticleStreamContainer Streams => m_streams;

    public SimulationMode ResolvedMode => m_resolvedMode;

    /// The ring length the trail points were allocated for. A point is at
    /// [particleIndex * TrailMaxPoints + slot].
    public int TrailMaxPoints => m_trailCapacityPoints;

    public Span<ParticleTrailState> TrailStates =>
        System.Runtime.InteropServices.CollectionsMarshal.AsSpan(m_trailStates)[
            ..Min(m_streams.AliveCount, m_trailStates.Count)];

    public Span<TrailPoint> TrailPoints =>
        System.Runtime.InteropServices.CollectionsMarshal.AsSpan(m_trailPoints);

    public ReadOnlySpan<ParticleEvent> DeathEvents => m_deathEvents.AsSpan(0, m_deathCount);

    public ReadOnlySpan<ParticleEvent> BirthEvents => m_birthEvents.AsSpan(0, m_birthCount);

    public int InitializerCount => m_initializers.Count;

    public int BehaviorCount => m_behaviors.Count;

    /// The emitter's own velocity, which a velocity initializer can inherit: its displacement
    /// over the last step, divided by that step's time, however long the system has run.
    private Float3 EmitterVelocity
    {
        get
        {
            // Local space stores particles relative to the emitter and re-bases them at
            // extract, so the emitter contributes nothing at spawn.
            if (SimulationSpace == ParticleSpace.Local)
            {
                return Float3.Zero;
            }

            return (Position - PrevPosition) / Max(m_stepDeltaTime, 0.001f);
        }
    }

    /// Reseeds for deterministic playback. Reset re-applies this seed, so the same seed and
    /// the same inputs give the same particles.
    public void SetSeed(ulong seed)
    {
        m_seed = seed;
        m_random = new Diligent.Core.Random(seed);
    }

    /// The budget as an inspector's row: through SetMaxParticles, which reallocates the streams.
    [InspectorProperty("MaxParticles", "SetMaxParticles")]
    [DisplayName("Max Particles")]
    [Description("The most alive at once")]
    [Range(1, 1000000, 1)]
    public int GetMaxParticles() => m_maxParticles;

    // ---- Authoring -------------------------------------------------------------------------

    /// Creates a module, declares its streams and takes ownership. The caller gets the module
    /// back to configure.
    public T AddInitializer<T>()
        where T : ParticleInitializer, new()
    {
        T module = new T();
        module.DeclareStreams(m_streams);
        m_initializers.Add(module);
        return module;
    }

    public T AddBehavior<T>()
        where T : ParticleBehavior, new()
    {
        T module = new T();
        module.DeclareStreams(m_streams);
        m_behaviors.Add(module);
        return module;
    }

    /// Takes a module built elsewhere, which is what the cooked resource factory hands over.
    public void AddInitializer(ParticleInitializer? module)
    {
        if (module == null)
        {
            return;
        }

        module.DeclareStreams(m_streams);
        m_initializers.Add(module);
    }

    public void AddBehavior(ParticleBehavior? module)
    {
        if (module == null)
        {
            return;
        }

        module.DeclareStreams(m_streams);
        m_behaviors.Add(module);
    }

    /// Every module declares its streams again (idempotent: a declared stream stays): what an
    /// editor that put a module straight into a list calls before the system runs.
    public void DeclareModuleStreams()
    {
        foreach (ParticleInitializer module in m_initializers)
        {
            module.DeclareStreams(m_streams);
        }

        foreach (ParticleBehavior module in m_behaviors)
        {
            module.DeclareStreams(m_streams);
        }
    }

    /// Drops a module. The streams it declared STAY allocated, which is harmless: a module
    /// never removes a channel another one is reading.
    public void RemoveInitializer(int index)
    {
        if ((index >= 0) && (index < InitializerCount))
        {
            m_initializers.RemoveAt(index);
        }
    }

    public void RemoveBehavior(int index)
    {
        if ((index >= 0) && (index < BehaviorCount))
        {
            m_behaviors.RemoveAt(index);
        }
    }

    /// Reorders a module. Order is the authored result: a colour initializer has to run
    /// before a colour over lifetime tint, and drag before a force is not drag after it.
    public void MoveInitializer(int from, int to) => MoveInList(m_initializers, from, to);

    public void MoveBehavior(int from, int to) => MoveInList(m_behaviors, from, to);

    /// Changes the particle budget, which RESTARTS the effect: the streams are rebuilt at the
    /// new capacity and every module re-declares into them. The trail buffers heal themselves
    /// on the next step.
    public void SetMaxParticles(int newMax)
    {
        int capped = Max(newMax, 1);
        if (capped == m_maxParticles)
        {
            return;
        }

        m_maxParticles = capped;
        m_streams = new ParticleStreamContainer(capped);
        DeclareModuleStreams();
        m_streams.AliveCount = 0;
        m_trailStates.Clear();
        m_trailPoints.Clear();
        m_trailCapacityPoints = 0;
    }

    public ParticleInitializer? GetInitializer(int index) =>
        ((index >= 0) && (index < InitializerCount)) ? m_initializers[index] : null;

    public ParticleBehavior? GetBehavior(int index) =>
        ((index >= 0) && (index < BehaviorCount)) ? m_behaviors[index] : null;

    // ---- Simulation ------------------------------------------------------------------------

    /// Decides where this system runs. The decision is RECORDED even though everything
    /// simulates on the CPU today, so the GPU simulator has something to read when it lands.
    public void ResolveSimulationMode()
    {
        switch (DesiredMode)
        {
            case SimulationMode.CPU:
                m_resolvedMode = SimulationMode.CPU;
                break;

            case SimulationMode.GPU:
                m_resolvedMode = SimulationMode.GPU;

                // One CPU-only behaviour takes the whole system back to the CPU: the streams
                // are shared, so it cannot be split.
                foreach (ParticleBehavior behavior in m_behaviors)
                {
                    if (behavior.Support == BehaviorSupport.CPUOnly)
                    {
                        m_resolvedMode = SimulationMode.CPU;
                        break;
                    }
                }

                break;

            case SimulationMode.Auto:
            default:
            {
                bool allSupportGpu = true;
                foreach (ParticleBehavior behavior in m_behaviors)
                {
                    if (behavior.Support == BehaviorSupport.CPUOnly)
                    {
                        allSupportGpu = false;
                        break;
                    }
                }

                // Small systems stay on the CPU whatever they support: the dispatch would cost
                // more than the work.
                m_resolvedMode = (allSupportGpu && (m_maxParticles > 1024))
                    ? SimulationMode.GPU
                    : SimulationMode.CPU;
                break;
            }
        }
    }

    /// The per frame entry point. The first call runs the prewarm.
    public void Update(float deltaTime, Float3 cameraPosition = default)
    {
        if (!m_prewarmed)
        {
            m_prewarmed = true;
            if (PrewarmTime > 0.0f)
            {
                // A fixed thirtieth of a second, so a prewarm gives the same result whatever
                // the frame the effect happened to start on.
                const float step = 1.0f / 30.0f;
                float remaining = PrewarmTime;
                while (remaining > 1.0e-4f)
                {
                    float slice = Min(step, remaining);
                    Step(slice, cameraPosition);
                    remaining -= slice;
                }
            }
        }

        Step(deltaTime, cameraPosition);
    }

    /// One step, in ORDER: time, events cleared, level of detail, spawn, behaviours,
    /// integrate, record trails, collect deaths, compact.
    ///
    /// Deaths are collected BEFORE compaction, because compaction is what removes the dead
    /// particles the events describe.
    public void Step(float deltaTime, Float3 cameraPosition = default)
    {
        m_totalTime += deltaTime;
        m_stepDeltaTime = deltaTime;
        m_deathCount = 0;
        m_birthCount = 0;

        m_lodRateMultiplier = CalculateLodMultiplier(cameraPosition);
        if (!m_hasPrevPosition)
        {
            // The first step: no last position to measure motion from, so none is inherited.
            PrevPosition = Position;
            m_hasPrevPosition = true;
        }

        SpawnParticles(Emitter.CalculateSpawnCount(deltaTime, Max(m_lodRateMultiplier, 0.0f)));
        RestoreStartColors();

        ParticleUpdateContext context = new ParticleUpdateContext(ref m_random)
        {
            TotalTime = m_totalTime,
            DeltaTime = deltaTime,
            EmitterPosition = EmitterOrigin,
            EmitterVelocity = EmitterVelocity,
        };

        m_simulator.Simulate(m_streams, m_behaviors, ref context);

        if (FiresByDistance())
        {
            m_streams.EnsureStream(ParticleStreamId.Travelled, StreamElementType.Float);
        }

        IntegrateVelocityAndAge(deltaTime);

        // After integration, so a point records where the particle actually ended up.
        if (Trail.IsActive)
        {
            RecordTrailPoints();
        }

        CollectDeathEvents();

        if (Trail.IsActive)
        {
            CompactDeadWithTrails();
        }
        else
        {
            _ = m_streams.CompactDead();
        }

        PrevPosition = Position;
    }

    /// Where its particles are born from and its forces centre: the offset point, in the
    /// world for a world-space system and in the entity's own frame for a local one.
    public Float3 EmitterOrigin => (SimulationSpace == ParticleSpace.Local)
        ? Offset
        : Position + RotateVector(Rotation, Offset);

    /// Spawns through the emitter's own timing.
    public void SpawnParticles(int count) =>
        SpawnInternal(count, false, Float3.Zero, false, Float3.Zero, new Float4(1, 1, 1, 1));

    /// Spawns now, bypassing the timing. A sub emitter birth that inherits nothing.
    public void SpawnImmediate(int count) =>
        SpawnInternal(count, false, Float3.Zero, false, Float3.Zero, new Float4(1, 1, 1, 1));

    /// Spawns at a point, for a sub emitter. The inherited velocity is ADDED to whatever the
    /// initializers produced and the inherited colour MODULATES it, so both are no-ops at
    /// their defaults and the caller passes an already factored parent value.
    public void SpawnAt(int count, Float3 spawnPosition, Float3 inheritedVelocity = default,
        Float4? inheritedColor = null) =>
        SpawnInternal(count, true, spawnPosition, true, inheritedVelocity,
            inheritedColor ?? new Float4(1, 1, 1, 1));

    /// Empties the system and rewinds it to its seed.
    public void Reset()
    {
        m_streams.AliveCount = 0;
        Emitter.Reset();
        m_totalTime = 0.0f;
        m_stepDeltaTime = 0.0f;
        m_prewarmed = false;
        m_hasPrevPosition = false;
        m_random = new Diligent.Core.Random(m_seed);
    }

    // ---- Internals -------------------------------------------------------------------------

    private static void MoveInList<T>(List<T> list, int from, int to)
    {
        int count = list.Count;
        if ((from < 0) || (from >= count) || (to < 0) || (to >= count) || (from == to))
        {
            return;
        }

        // `to` is the FINAL index. After the removal the list is one shorter, and inserting
        // at `to` lands the item exactly there, which is valid because to <= count - 1.
        T item = list[from];
        list.RemoveAt(from);
        list.Insert(to, item);
    }

    private void SpawnInternal(int count, bool overridePosition, Float3 spawnPosition,
        bool inherit, Float3 inheritedVelocity, Float4 inheritedColor)
    {
        if (count <= 0)
        {
            return;
        }

        bool local = SimulationSpace == ParticleSpace.Local;

        ParticleUpdateContext context = new ParticleUpdateContext(ref m_random)
        {
            TotalTime = m_totalTime,
            EmitterPosition = EmitterOrigin,
            EmitterVelocity = EmitterVelocity,
            EmitterRotation = local ? Quaternion.Identity : Rotation,
        };

        CPUStream<Float3>? positions = m_streams.Positions;
        CPUStream<Float4>? colors = m_streams.Colors;
        CPUStream<Float4>? startColors = m_streams.StartColors;

        // Asked for here rather than by a module: the flipbook is the system's own, and its
        // random start can be switched on while the system runs.
        bool randomFrame = Flipbook.Enabled && Flipbook.RandomStart;
        if (randomFrame)
        {
            m_streams.EnsureStream(ParticleStreamId.FlipbookStart, StreamElementType.Float);
        }

        CPUStream<float>? flipbookStarts = randomFrame ? m_streams.FlipbookStarts : null;
        CPUStream<float>? travelled = m_streams.Travelled;

        for (int n = 0; n < count; n++)
        {
            // The budget is a hard cap: the rest of the burst is DROPPED rather than
            // overwriting live particles.
            if (m_streams.AliveCount >= m_maxParticles)
            {
                break;
            }

            int index = m_streams.AliveCount;
            m_streams.AliveCount++;

            // Born at the emitter unless an initializer places it: a system with no Position
            // initializer would otherwise keep the slot's leftover, the origin or a dead
            // particle's last spot.
            if (positions != null)
            {
                positions[index] = context.EmitterPosition;
            }

            // White unless an initializer colours it, rather than the slot's leftover.
            if (colors != null)
            {
                colors[index] = new Float4(1, 1, 1, 1);
            }

            foreach (ParticleInitializer module in m_initializers)
            {
                module.Initialize(m_streams, index, ref context);
            }

            if (overridePosition && (positions != null))
            {
                positions[index] = spawnPosition;
            }

            if (inherit)
            {
                CPUStream<Float3>? velocities = m_streams.Velocities;
                if (velocities != null)
                {
                    velocities[index] += inheritedVelocity;
                }

                if (colors != null)
                {
                    Float4 own = colors[index];
                    colors[index] = new Float4(own.X * inheritedColor.X,
                        own.Y * inheritedColor.Y, own.Z * inheritedColor.Z,
                        own.W * inheritedColor.W);
                }
            }

            if ((startColors != null) && (colors != null))
            {
                startColors[index] = colors[index];
            }

            if (flipbookStarts != null)
            {
                flipbookStarts[index] = m_random.NextFloat();
            }

            if (travelled != null)
            {
                travelled[index] = 0.0f;
            }

            RecordBirthEvent(index);
        }
    }

    /// Sets every particle's colour back to the one it was born with, for the lifetime curves
    /// to scale this step: each multiplies rather than replaces, without compounding.
    private void RestoreStartColors()
    {
        CPUStream<Float4>? colors = m_streams.Colors;
        CPUStream<Float4>? startColors = m_streams.StartColors;
        if ((colors == null) || (startColors == null))
        {
            return;
        }

        for (int i = 0; i < m_streams.AliveCount; i++)
        {
            colors[i] = startColors[i];
        }
    }

    /// The hardcoded finalize: position follows velocity, and everything ages. Not a
    /// behaviour, so a behaviour's write to velocity always lands before the move it causes.
    private void IntegrateVelocityAndAge(float deltaTime)
    {
        CPUStream<Float3>? positions = m_streams.Positions;
        CPUStream<Float3>? velocities = m_streams.Velocities;
        CPUStream<float>? ages = m_streams.Ages;
        CPUStream<float>? travelled = m_streams.Travelled;
        bool applyVelocity = (positions != null) && (velocities != null);

        for (int i = 0; i < m_streams.AliveCount; i++)
        {
            if (applyVelocity)
            {
                positions![i] += velocities![i] * deltaTime;
                if (travelled != null)
                {
                    travelled[i] += Length(velocities[i]) * deltaTime;
                }
            }

            if (ages != null)
            {
                ages[i] += deltaTime;
            }
        }
    }

    /// Sizes the trail buffers to the current budget and ring length. A resize CLEARS the
    /// trails, because the ring stride changes and the old points no longer mean anything.
    private void EnsureTrailStorage()
    {
        if ((m_trailCapacityPoints == Trail.MaxPoints)
            && (m_trailStates.Count == m_maxParticles))
        {
            return;
        }

        Resize(m_trailStates, m_maxParticles);
        Resize(m_trailPoints, m_maxParticles * Trail.MaxPoints);
        m_trailCapacityPoints = Trail.MaxPoints;
        for (int i = 0; i < m_trailStates.Count; i++)
        {
            ParticleTrailState state = m_trailStates[i];
            state.Clear();
            m_trailStates[i] = state;
        }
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

    /// Records each live particle's position into its ring, when enough time has passed OR it
    /// has moved far enough. The distance test is what keeps a fast particle's ribbon smooth
    /// between the timed samples.
    private void RecordTrailPoints()
    {
        EnsureTrailStorage();

        CPUStream<Float3>? positions = m_streams.Positions;
        if (positions == null)
        {
            return;
        }

        CPUStream<Float4>? colors = m_streams.Colors;
        int ringLength = Trail.MaxPoints;

        for (int i = 0; i < m_streams.AliveCount; i++)
        {
            ParticleTrailState state = m_trailStates[i];
            Float3 position = positions[i];

            bool first = state.Count == 0;
            if (!first)
            {
                bool byTime = (m_totalTime - state.LastRecordTime) >= Trail.RecordInterval;
                bool byDistance =
                    Length(position - state.LastPosition) >= Trail.MinVertexDistance;
                if (!byTime && !byDistance)
                {
                    continue;
                }

                state.Head = (state.Head + 1) % ringLength;
            }

            TrailPoint point = new TrailPoint
            {
                Position = position,
                Width = Trail.WidthStart,
                Color = (Trail.UseParticleColor && (colors != null))
                    ? colors[i]
                    : Trail.TrailColor,
                RecordTime = m_totalTime,
            };

            m_trailPoints[(i * ringLength) + state.Head] = point;

            // Saturates at the ring length: past that the buffer is full and the head is
            // overwriting the oldest point.
            if (state.Count < ringLength)
            {
                state.Count++;
            }

            state.LastRecordTime = m_totalTime;
            state.LastPosition = position;
            m_trailStates[i] = state;
        }
    }

    /// Compaction that carries the trail with the particle. The streams' own swap remove
    /// moves a particle into a dead slot, so its ring has to move with it or the ribbon would
    /// jump to whoever used to be there.
    private void CompactDeadWithTrails()
    {
        CPUStream<float>? ages = m_streams.Ages;
        CPUStream<float>? lifetimes = m_streams.Lifetimes;
        if ((ages == null) || (lifetimes == null))
        {
            return;
        }

        EnsureTrailStorage();
        int ringLength = Trail.MaxPoints;

        for (int i = m_streams.AliveCount - 1; i >= 0; i--)
        {
            if (ages[i] < lifetimes[i])
            {
                continue;
            }

            int last = m_streams.AliveCount - 1;
            if (i < last)
            {
                m_trailStates[i] = m_trailStates[last];
                for (int p = 0; p < ringLength; p++)
                {
                    m_trailPoints[(i * ringLength) + p] = m_trailPoints[(last * ringLength) + p];
                }
            }

            ParticleTrailState cleared = m_trailStates[last];
            cleared.Clear();
            m_trailStates[last] = cleared;
            m_streams.SwapRemove(i);
        }
    }

    /// The events a timed sub-emitter fires for the last step: one for each time a particle's
    /// age (Interval) or distance travelled (Distance) crossed a multiple of `link.Every` during
    /// it, placed back along its path where the crossing fell. Read from the streams rather than
    /// kept, so links can be added or changed at any time; at most `into`'s length. A particle
    /// born this step counts from its birth.
    public int CollectTimedEvents(in SubEmitterLink link, Span<ParticleEvent> into)
    {
        bool distance = link.Trigger == ParticleEventType.Distance;
        CPUStream<float>? measure = distance ? m_streams.Travelled : m_streams.Ages;
        if (!link.IsTimed || (link.Every <= 0.0f) || (measure == null))
        {
            return 0;
        }

        CPUStream<Float3>? positions = m_streams.Positions;
        CPUStream<Float3>? velocities = m_streams.Velocities;
        CPUStream<Float4>? colors = m_streams.Colors;
        int count = 0;
        for (int i = 0; i < m_streams.AliveCount; i++)
        {
            Float3 velocity = (velocities != null) ? velocities[i] : Float3.Zero;
            float speed = Length(velocity);
            float after = measure[i];
            float before = Max(after - (distance ? speed * m_stepDeltaTime : m_stepDeltaTime),
                0.0f);
            int last = (int)MathF.Floor(after / link.Every);
            for (int k = (int)MathF.Floor(before / link.Every) + 1; k <= last; k++)
            {
                if (count >= into.Length)
                {
                    return count;
                }

                // How far past the crossing the particle went, in seconds or in distance.
                float past = after - (k * link.Every);
                Float3 back = distance
                    ? ((speed > 0.0f) ? velocity * (past / speed) : Float3.Zero)
                    : velocity * past;
                ParticleEvent fired = new ParticleEvent
                {
                    Position = ((positions != null) ? positions[i] : Float3.Zero) - back,
                    Velocity = velocity,
                };

                if (colors != null)
                {
                    fired.Color = colors[i];
                }

                into[count++] = fired;
            }
        }

        return count;
    }

    private bool FiresByDistance()
    {
        foreach (SubEmitterLink link in SubEmitters)
        {
            if (link.Trigger == ParticleEventType.Distance)
            {
                return true;
            }
        }

        return false;
    }

    private void RecordBirthEvent(int index)
    {
        if (m_birthCount >= MaxEventsPerFrame)
        {
            return;
        }

        ParticleEvent born = new ParticleEvent();
        CPUStream<Float3>? positions = m_streams.Positions;
        if (positions != null)
        {
            born.Position = positions[index];
        }

        CPUStream<Float3>? velocities = m_streams.Velocities;
        if (velocities != null)
        {
            born.Velocity = velocities[index];
        }

        CPUStream<Float4>? colors = m_streams.Colors;
        if (colors != null)
        {
            born.Color = colors[index];
        }

        m_birthEvents[m_birthCount] = born;
        m_birthCount++;
    }

    private void CollectDeathEvents()
    {
        CPUStream<float>? ages = m_streams.Ages;
        CPUStream<float>? lifetimes = m_streams.Lifetimes;
        if ((ages == null) || (lifetimes == null))
        {
            return;
        }

        CPUStream<Float3>? positions = m_streams.Positions;
        CPUStream<Float3>? velocities = m_streams.Velocities;
        CPUStream<Float4>? colors = m_streams.Colors;

        for (int i = 0; i < m_streams.AliveCount; i++)
        {
            if (ages[i] < lifetimes[i])
            {
                continue;
            }

            if (m_deathCount >= MaxEventsPerFrame)
            {
                break;
            }

            ParticleEvent died = new ParticleEvent();
            if (positions != null)
            {
                died.Position = positions[i];
            }

            if (velocities != null)
            {
                died.Velocity = velocities[i];
            }

            if (colors != null)
            {
                died.Color = colors[i];
            }

            m_deathEvents[m_deathCount] = died;
            m_deathCount++;
        }
    }

    /// One at full rate, nought culled, and a linear falloff to LodMinRate between the two
    /// distances.
    private float CalculateLodMultiplier(Float3 cameraPosition)
    {
        if ((LodStartDistance <= 0.0f) && (LodCullDistance <= 0.0f))
        {
            return 1.0f;
        }

        float distance = Length(Position - cameraPosition);
        if (distance <= LodStartDistance)
        {
            return 1.0f;
        }

        if ((LodCullDistance > 0.0f) && (distance >= LodCullDistance))
        {
            return 0.0f;
        }

        // An inverted or degenerate band has no falloff to interpolate across.
        if (LodCullDistance <= LodStartDistance)
        {
            return 1.0f;
        }

        float t = (distance - LodStartDistance) / (LodCullDistance - LodStartDistance);
        return Max(1.0f - (t * (1.0f - LodMinRate)), LodMinRate);
    }
}
