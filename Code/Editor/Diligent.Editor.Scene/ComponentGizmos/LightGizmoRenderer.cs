using System;
using Diligent.Core;
using Diligent.Engine.Render;
using Diligent.Render;
using Diligent.Scenes;
using Diligent.Spline;
using static Diligent.Core.Math;
using static Diligent.Editor.Scene.GizmoDrawHelpers;

namespace Diligent.Editor.Scene;

/// A directional light's arrow, a point light's range sphere, a spot light's cone.
public sealed class LightGizmoRenderer : IGizmoRenderer
{
    public Type ComponentType => typeof(LightComponent);

    public void Draw(object component, EntityHandle owner, GizmoContext ctx)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        LightComponent light = (LightComponent)component;
        Float4x4 world = ctx.Scene!.GetWorldMatrix(owner);
        Float3 position = WorldPosition(world);
        Float3 forward = WorldForward(world);
        DebugDraw dd = ctx.Debug!;
        Color color = new Color(System.Math.Clamp(light.Color.R, 0.0f, 1.0f),
            System.Math.Clamp(light.Color.G, 0.0f, 1.0f),
            System.Math.Clamp(light.Color.B, 0.0f, 1.0f), 1.0f);

        switch (light.Type)
        {
            case LightType.Directional:
            {
                DrawCenterCross(dd, position, 0.3f, color);
                Float3 tip = position + (forward * 1.5f);
                dd.DrawArrow(position, tip, color, 0.2f);
                break;
            }

            case LightType.Point:
                dd.DrawWireSphere(position, light.Range, color, 24);
                DrawCenterCross(dd, position, 0.15f, color);
                break;

            case LightType.Spot:
            {
                float tipDist = System.Math.Max(light.Range, 0.1f);
                Float3 tipCenter = position + (forward * tipDist);
                float tipRadius = tipDist * System.MathF.Tan(light.OuterAngle);

                Float3 up = (System.Math.Abs(forward.Y) < 0.99f)
                    ? new Float3(0, 1, 0)
                    : new Float3(0, 0, 1);
                Float3 right = Normalized(Cross(forward, up));
                Float3 trueUp = Cross(right, forward);

                dd.DrawCircle(tipCenter, right, trueUp, tipRadius, color, 24);
                dd.DrawLine(position, tipCenter + (right * tipRadius), color);
                dd.DrawLine(position, tipCenter - (right * tipRadius), color);
                dd.DrawLine(position, tipCenter + (trueUp * tipRadius), color);
                dd.DrawLine(position, tipCenter - (trueUp * tipRadius), color);
                break;
            }

            default:
                break;
        }
    }
}
