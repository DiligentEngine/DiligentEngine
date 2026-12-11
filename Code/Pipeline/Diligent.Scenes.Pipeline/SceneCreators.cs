using System;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Engine.Render;
using Diligent.Pipeline.Core;
using Diligent.Scenes.Resource;

namespace Diligent.Scenes.Pipeline;

/// The scene domain's New Asset creators: a scene seeded with a directional sun under Scenes/, and
/// a prefab with a single root entity under Prefabs/, unless a group was picked. The sun needs the
/// render engine's light component in a plain scene, not a device, which is why the scene domain has
/// a pipeline library of its own linking Engine.Render.
public static class SceneCreators
{
    public static void Register(AssetCreatorRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);

        _ = registry.Register(new AssetCreator("Scene", string.Empty, typeof(SceneDocument),
            context => CreateScene(context.Target, context.NameOr("Scene")), true)
            .Under("Scenes"));
        _ = registry.Register(new AssetCreator("Prefab", string.Empty, typeof(PrefabDocument),
            context => CreatePrefab(context.Target, context.NameOr("Prefab")))
            .Under("Prefabs"));
    }

    public static Instance? CreatePrefab(Group? target, string baseName = "Prefab")
    {
        if (target == null)
        {
            return null;
        }

        string name = target.UniqueInstanceName(baseName);
        Instance? instance = target.CreateInstance(name,
            typeof(PrefabDocument).FullName ?? string.Empty);
        if (instance == null)
        {
            return null;
        }

        PrefabDocument doc = new PrefabDocument();
        doc.Name = name;
        if (!instance.WriteObject(doc).IsOk)
        {
            return null;
        }

        using Scenes.Scene seed = new Scenes.Scene("seed");
        EntityHandle root = seed.CreateEntity(name);
        MemoryStream buffer = new MemoryStream();
        if (PrefabCapture.Capture(seed, root, buffer).IsOk)
        {
            _ = instance.WriteData("scene", buffer.Bytes);
        }

        return instance;
    }

    public static Instance? CreateScene(Group? target, string baseName = "Scene")
    {
        if (target == null)
        {
            return null;
        }

        string name = target.UniqueInstanceName(baseName);
        Instance? instance = target.CreateInstance(name,
            typeof(SceneDocument).FullName ?? string.Empty);
        if (instance == null)
        {
            return null;
        }

        SceneDocument doc = new SceneDocument();
        doc.Name = name;
        if (!instance.WriteObject(doc).IsOk)
        {
            return null;
        }

        // A directional sun, angled and strong enough that the first mesh dropped in casts a shadow
        // you can see: at the component default (1) and 60 degrees up, the sky's light filled a
        // short shadow in until it read as a smudge (user, 2026-10-11).
        using Scenes.Scene seeded = new Scenes.Scene(name);
        _ = seeded.AddSystem<LightComponentManager>();
        EntityHandle sun = seeded.CreateEntity("Sun");
        Transform t = new Transform();

        // Shines along the entity's forward (-Z): 40 degrees down, travelling toward +X and +Z, so a
        // shadow falls toward a camera that looks at the origin from that side.
        t.Rotation = Quaternion.FromAxisAngle(new Float3(0, 1, 0), -2.35619f)
            * Quaternion.FromAxisAngle(new Float3(1, 0, 0), -0.698132f);
        seeded.SetLocalTransform(sun, t);
        ref LightComponent light = ref seeded.GetSystem<LightComponentManager>()!.Add(sun);
        light.CastsShadows = true;
        light.Intensity = 4.0f;
        _ = SceneStorage.SaveScene(seeded, instance);
        return instance;
    }
}
