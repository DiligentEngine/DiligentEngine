using System;
using System.Collections.Generic;
using Diligent.Animation;
using Diligent.Core;
using Diligent.Engine.Animation;
using Diligent.Scenes;
using static Diligent.Core.Math;

namespace Diligent.Editor.Scene;

/// Inverse kinematics on the selected entity: the solve itself while the scene runs, else the chain
/// where the bind pose puts it, its target and its pole (or up), so a chain is seen before it is
/// run. A bone name the skeleton lacks breaks the line there and marks the entity orange.
public static class IkGizmoDraw
{
    public static Color Chain => new Color(0.3f, 0.7f, 1.0f, 1.0f);

    public static Color Target => new Color(0.2f, 0.9f, 0.3f, 1.0f);

    public static Color Pole => new Color(0.8f, 0.4f, 1.0f, 1.0f);

    public static Color Missing => new Color(1.0f, 0.55f, 0.1f, 1.0f);

    /// The orange mark at the entity: no animator, or a bone the skeleton lacks.
    public static void MarkMissing(GizmoContext ctx, EntityHandle owner)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        ctx.Debug!.DrawWireSphere(ctx.Scene!.GetWorldPosition(owner), 0.08f, Missing, 10, true);
    }

    /// A chain of named bones where the bind pose stands, joint spheres and links. Answers the last
    /// joint drawn, if any.
    public static bool DrawBindChain(GizmoContext ctx, EntityHandle owner,
        IkAuthoringAnimator animator, ReadOnlySpan<string> bones, out Float3 outLast)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        outLast = new Float3(0, 0, 0);
        bool any = false;
        bool havePrevious = false;
        Float3 previous = new Float3(0, 0, 0);
        foreach (string bone in bones)
        {
            if (!IkScene.BindBoneWorld(ctx.Scene!, animator, bone, out Float3 at))
            {
                MarkMissing(ctx, owner);
                havePrevious = false;
                continue;
            }

            if (havePrevious)
            {
                ctx.Debug!.DrawLine(previous, at, Chain, true);
            }

            ctx.Debug!.DrawWireSphere(at, 0.02f, Chain, 8, true);
            previous = at;
            havePrevious = true;
            outLast = at;
            any = true;
        }

        return any;
    }

    public static bool EntityAt(GizmoContext ctx, EntityRef reference, out Float3 outWorld)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        outWorld = new Float3(0, 0, 0);
        if (reference.Id == Guid.Empty)
        {
            return false;
        }

        EntityHandle e = ctx.Scene!.FindEntity(reference.Id);
        if (!ctx.Scene.IsValid(e))
        {
            return false;
        }

        outWorld = ctx.Scene.GetWorldPosition(e);
        return true;
    }

    /// While the scene runs the component draws its own solve; true when it did.
    public static bool DrawSolving(GizmoContext ctx, IkRuntime? runtime)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        if ((runtime == null) || (runtime.Status != IkStatus.Solving) || !runtime.Modifier.Solved)
        {
            return false;
        }

        IkScene.Draw(ctx.Debug!, runtime);
        return true;
    }

    /// The animator, or the orange mark and false.
    public static bool Animator(GizmoContext ctx, EntityHandle owner,
        out IkAuthoringAnimator outAnimator)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        if (IkScene.FindAuthoringAnimator(ctx.Scene!, owner, out outAnimator) == IkLookup.Found)
        {
            return true;
        }

        MarkMissing(ctx, owner);
        return false;
    }
}

public sealed class TwoBoneIkGizmoRenderer : IGizmoRenderer
{
    public Type ComponentType => typeof(TwoBoneIkComponent);

    public void Draw(object component, EntityHandle owner, GizmoContext ctx)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        TwoBoneIkComponent c = (TwoBoneIkComponent)component;
        if (IkGizmoDraw.DrawSolving(ctx, c.Runtime))
        {
            return;
        }

        if (!IkGizmoDraw.Animator(ctx, owner, out IkAuthoringAnimator animator))
        {
            return;
        }

        string[] bones = [c.StartBone, c.MidBone, c.EndBone];
        _ = IkGizmoDraw.DrawBindChain(ctx, owner, animator, bones, out _);

        if (!IkGizmoDraw.EntityAt(ctx, c.Target, out Float3 target))
        {
            target = ctx.Scene!.GetWorldPosition(owner);
        }

        Diligent.Render.DebugDraw dd = ctx.Debug!;
        dd.DrawWireSphere(target, 0.05f, IkGizmoDraw.Target, 12, true);
        if (IkGizmoDraw.EntityAt(ctx, c.Pole, out Float3 pole)
            && IkScene.BindBoneWorld(ctx.Scene!, animator, c.MidBone, out Float3 mid))
        {
            dd.DrawLine(mid, pole, IkGizmoDraw.Pole, true);
        }
    }
}

public sealed class AimIkGizmoRenderer : IGizmoRenderer
{
    public Type ComponentType => typeof(AimIkComponent);

    public void Draw(object component, EntityHandle owner, GizmoContext ctx)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        AimIkComponent c = (AimIkComponent)component;
        if (IkGizmoDraw.DrawSolving(ctx, c.Runtime))
        {
            return;
        }

        if (!IkGizmoDraw.Animator(ctx, owner, out IkAuthoringAnimator animator))
        {
            return;
        }

        List<string> bones = [];
        foreach (AimIkBone bone in c.Bones ?? [])
        {
            if (bones.Count < InverseKinematics.MaxAimBones)
            {
                bones.Add(bone.Bone);
            }
        }

        bool drew = IkGizmoDraw.DrawBindChain(ctx, owner, animator, [.. bones],
            out Float3 last);

        if (!IkGizmoDraw.EntityAt(ctx, c.Target, out Float3 target))
        {
            target = ctx.Scene!.GetWorldPosition(owner);
        }

        Diligent.Render.DebugDraw dd = ctx.Debug!;
        dd.DrawWireSphere(target, 0.05f, IkGizmoDraw.Target, 12, true);
        if (drew)
        {
            dd.DrawLine(last, target, IkGizmoDraw.Target, true);
            if (IkGizmoDraw.EntityAt(ctx, c.Up, out Float3 up))
            {
                dd.DrawLine(last, up, IkGizmoDraw.Pole, true);
            }
        }
    }
}

public sealed class FootIkGizmoRenderer : IGizmoRenderer
{
    public Type ComponentType => typeof(FootIkComponent);

    public void Draw(object component, EntityHandle owner, GizmoContext ctx)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        FootIkComponent c = (FootIkComponent)component;
        if (IkGizmoDraw.DrawSolving(ctx, c.Runtime))
        {
            return;
        }

        if (!IkGizmoDraw.Animator(ctx, owner, out IkAuthoringAnimator animator))
        {
            return;
        }

        // Each leg, and the reach of its ground probe (above and below the foot, along the model's
        // up).
        Float3 up = Normalized(TransformDirection(new Float3(0, 1, 0),
            ctx.Scene!.GetWorldMatrix(animator.ModelEntity)));
        foreach (FootIkLegBones leg in c.Legs ?? [])
        {
            string[] bones = [leg.StartBone, leg.MidBone, leg.EndBone];
            _ = IkGizmoDraw.DrawBindChain(ctx, owner, animator, bones, out _);
            if (IkScene.BindBoneWorld(ctx.Scene, animator, leg.EndBone, out Float3 foot))
            {
                ctx.Debug!.DrawLine(foot + (up * c.RayUp), foot - (up * c.RayDown),
                    IkGizmoDraw.Target, true);
            }
        }
    }
}
