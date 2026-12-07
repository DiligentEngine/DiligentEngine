using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Diligent.Core.Serialization;
using Diligent.Resource;

namespace Diligent.Scenes;

/// The base for a per scene system: the unit a scene owns, ticks per phase, and notifies of entity
/// lifecycle.
///
/// A component manager is the most common kind, but a system need not own components at all: a
/// spatial index, a physics world or an audio listener are plain systems.
///
/// BEHAVIOUR LIVES HERE, not on the components. That is what lets a component be plain value data
/// in a contiguous pool.
///
/// The Beef base carried a ScriptWeakSlot and a destructor to free it, so a script could hold a
/// system weakly. The no-scripting decision takes both: a system is an ordinary object its scene
/// holds.
public abstract class SceneSystem
{
    /// The capability query. A system that IS a component manager returns itself, so the scene can
    /// drive component initialisation and lookup without asking what type it is. A plain system
    /// returns null.
    public virtual ComponentManagerBase? AsComponentManager => null;

    /// The same query for a system that owns static level geometry; null for the rest.
    public virtual IStaticGeometrySource? AsStaticGeometrySource => null;

    /// And for a system that answers rays against solid surfaces; null for the rest.
    public virtual ISceneRayQuery? AsRayQuery => null;

    /// And for one that moves characters; null for the rest.
    public virtual ISceneCharacterMotion? AsCharacterMotion => null;

    /// And for one with static content to make solid (IStaticColliderSource); null for the rest.
    public virtual IStaticColliderSource? AsStaticColliderSource => null;

    /// And for one that measures entities (ISceneEntityBounds); null for the rest.
    public virtual ISceneEntityBounds? AsEntityBounds => null;

    /// And for one that poses skinned meshes (ISkinningPaletteSource); null for the rest.
    public virtual ISkinningPaletteSource? AsSkinningPaletteSource => null;

    /// And for one that answers rays against what it draws (ISceneSurfaceQuery); null for the
    /// rest.
    public virtual ISceneSurfaceQuery? AsSurfaceQuery => null;

    /// And for a component manager with networked state of its own (IReplicatedStateSource); null
    /// for the rest.
    public virtual IReplicatedStateSource? AsReplicatedStateSource => null;

    /// The scene this system was added to. BORROWED: the scene outlives its systems. Set by the
    /// scene before OnSceneCreate, so a system need not keep its own.
    public Scene? Scene { get; private set; }

    /// A system with ONE per scene settings block, as opposed to per entity state, exposes it
    /// here: an editor inspects it when no entity is selected, and saving a scene persists it
    /// alongside. All of these go together or not at all.
    ///
    /// SettingsType is the block's type, null when there is none; Settings is the live block,
    /// which a property edit writes straight into; SettingsId is its stable id on disk;
    /// SerializeSettings writes the fields, with the caller wrapping it in the versioned payload
    /// so a body can gate on the version.
    ///
    /// The Beef's SettingsInstance was a `void*` into the live block, so an inspector could write
    /// a field through it. A C# block is an object the inspector writes through its own reference,
    /// so this is the object rather than its address.
    public virtual Type? SettingsType => null;

    public virtual object? Settings => null;

    public virtual string SettingsId => string.Empty;

    /// The settings block's own data version. Bumping it REFUSES what was written under the old
    /// one rather than migrating it, unless SettingsMinReadDataVersion says otherwise. There is no
    /// reflected data version to read it off, so a system states it.
    public virtual uint SettingsDataVersion => 1;

    /// The oldest stored version the block's legacy reader still accepts, nought meaning the
    /// current one alone: set it alongside a bump when SerializeSettings branches on ar.Version
    /// for the layout before, as a component's MinReadDataVersion does.
    public virtual uint SettingsMinReadDataVersion => 0;

    /// A settings block that can take its values from a shared asset (a render profile) says so,
    /// and answers which values are in effect and which asset gives them, so a tool edits what is
    /// in effect without naming the block's type.
    public virtual Type? SettingsProfileType => null;

    public virtual object? EffectiveSettings => Settings;

    public virtual Guid SettingsProfile => default;

    /// Lower runs EARLIER within a phase.
    public virtual int UpdateOrder => 0;

    /// When true, the update hooks are skipped while the scene's simulation is paused, as in edit
    /// mode. A system with mixed work leaves this false and asks the scene instead.
    public virtual bool IsSimulationOnly => false;

    /// The scene's to call, when it adds the system; nothing else has a reason to.
    public void AttachScene(Scene scene) => Scene = scene;

    // ---- lifecycle, driven by the scene ----

    public virtual void OnSceneCreate(Scene scene)
    {
    }

    public virtual void OnSceneStarted()
    {
    }

    public virtual void OnSceneStopped()
    {
    }

    public virtual void OnEntityDestroyed(EntityHandle entity)
    {
    }

    public virtual void OnEntityActiveChanged(EntityHandle entity, bool active)
    {
    }

    // ---- per frame ----

    /// Called for EACH phase this system takes part in, so a system switches on phase. The scene
    /// runs phases in ScenePhase order and, within a phase, systems in UpdateOrder.
    public virtual void OnUpdate(ScenePhase phase, float deltaTime)
    {
    }

    public virtual void OnFixedUpdate(float fixedDeltaTime)
    {
    }

    public virtual void SerializeSettings(ISerializer ar)
    {
    }

    /// Takes the values from that profile (nil for the block's own).
    public virtual void UseSettingsProfile(Guid profile)
    {
    }

    /// Makes the values in effect the block's own, in use.
    public virtual void CopySettingsProfileIntoScene()
    {
    }

    /// Binds every resource reference this system holds, settings blocks included: the post load
    /// resolve pass. A component manager overrides it for its pools, and a plain system with
    /// resource bearing settings overrides it too.
    public virtual void ResolveResources(ResourceManager manager)
    {
    }

    /// Adds the resource ids this system's data references to outIds: its settings block's Ref&lt;T&gt;
    /// fields (the block's own values and those in effect) and the profile it takes them from.
    /// What a resource manager asks before it releases anything, so a scene's resources stay
    /// loaded while the scene is. A component manager adds its components' too; a system holding a
    /// resource another way overrides it.
    [RequiresUnreferencedCode("Walks a settings block's fields by reflection; see open question 6.")]
    public virtual void CollectResourceIds(HashSet<Guid> outIds)
    {
        ArgumentNullException.ThrowIfNull(outIds);

        if (SettingsType == null)
        {
            return;
        }

        ReferenceIds.Collect(Settings, outIds);
        object? effective = EffectiveSettings;
        if (!ReferenceEquals(effective, Settings))
        {
            ReferenceIds.Collect(effective, outIds);
        }

        Guid profile = SettingsProfile;
        if (profile != Guid.Empty)
        {
            _ = outIds.Add(profile);
        }
    }

    /// Binds the references ONE entity's component of this system holds, for a subtree that
    /// arrived after the scene was resolved. A system with no per entity data does nothing.
    public virtual void ResolveEntityResources(EntityHandle entity, ResourceManager manager)
    {
    }

    /// The asset ids this system's data names WITHOUT binding them, appended to outIds: a script
    /// property holding an asset, which the script binds only if and when it uses it. Binding
    /// those in ResolveResources would load every one with the scene, so they are reported here
    /// instead, for what follows references without loading them (a pruned export's reach). A
    /// system that names nothing it does not bind adds nothing.
    [RequiresUnreferencedCode("A manager's walk of its components reflects; see open question 6.")]
    public virtual void CollectUnboundReferences(List<Guid> outIds)
    {
    }
}
