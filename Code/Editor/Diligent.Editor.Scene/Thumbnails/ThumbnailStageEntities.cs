using System;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Diligent.Core;
using Diligent.Editor.Core;
using Diligent.Engine.Animation;
using Diligent.Engine.Render;
using Diligent.Scenes;
using static Diligent.Core.Hashing;
using static Diligent.Core.Math;

namespace Diligent.Editor.Scene;

/// The display entity and key light a single object thumbnail is staged with, made once on the
/// shared stage and switched off between jobs.
public sealed class ThumbnailStageEntities
{
    public EntityHandle Display = EntityHandle.Invalid;
    public EntityHandle Sun = EntityHandle.Invalid;

    /// The display entity's mesh component, creating both entities on first use; a NULL REF (as the
    /// Beef answered a null pointer) when the stage lacks the managers.
    public ref MeshComponent Ensure(Diligent.Scenes.Scene stage, string name)
    {
        ArgumentNullException.ThrowIfNull(stage);

        MeshComponentManager? meshes = stage.GetSystem<MeshComponentManager>();
        LightComponentManager? lights = stage.GetSystem<LightComponentManager>();
        if ((meshes == null) || (lights == null))
        {
            return ref Unsafe.NullRef<MeshComponent>();
        }

        if (!Display.IsAssigned || !stage.IsValid(Display))
        {
            Display = stage.CreateEntity(name);
            _ = meshes.Add(Display);
            Sun = stage.CreateEntity("ThumbSun");

            Transform t = new Transform
            {
                Rotation = Quaternion.FromAxisAngle(new Float3(0, 1, 0), 0.35f)
                    * Quaternion.FromAxisAngle(new Float3(1, 0, 0), -1.05f),
            };

            stage.SetLocalTransform(Sun, t);

            // A lone preview object has nothing to shadow.
            lights.Add(Sun).CastsShadows = false;
        }

        stage.SetActive(Display, true);
        stage.SetActive(Sun, true);
        return ref meshes.Edit(Display);
    }

    public void Deactivate(Diligent.Scenes.Scene stage)
    {
        ArgumentNullException.ThrowIfNull(stage);

        if (Display.IsAssigned && stage.IsValid(Display))
        {
            stage.SetActive(Display, false);
        }

        if (Sun.IsAssigned && stage.IsValid(Sun))
        {
            stage.SetActive(Sun, false);
        }
    }
}
