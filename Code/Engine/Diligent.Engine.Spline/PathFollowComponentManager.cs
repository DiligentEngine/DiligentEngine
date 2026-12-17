using System;
using Diligent.Core;
using Diligent.Scenes;
using Diligent.Spline;
using static Diligent.Core.Math;

namespace Diligent.Engine.Spline;

/// Advances every follower, and only while the scene is simulating: edit mode never moves them,
/// which is what keeps an authored start offset where the designer put it.
public sealed class PathFollowComponentManager : SerializableComponentManager<PathFollowComponent>
{
    /// BORROWED: the scene owns this manager.
    private Scene? m_scene;

    public override bool IsSimulationOnly => true;

    public override void OnSceneCreate(Scene scene) => m_scene = scene;

    public override void OnUpdate(ScenePhase phase, float deltaTime)
    {
        if ((phase != ScenePhase.Update) || (m_scene == null) || (deltaTime <= 0.0f))
        {
            return;
        }

        SplineComponentManager? splines = m_scene.GetSystem<SplineComponentManager>();
        if (splines == null)
        {
            return;
        }

        ForEachEdit((ref PathFollowComponent follow, EntityHandle owner) =>
        {
            if (!follow.Playing || follow.Spline.IsNil || !m_scene.IsEffectivelyActive(owner))
            {
                return;
            }

            EntityHandle splineEntity = m_scene.FindEntity(follow.Spline.Id);
            if (!splines.Has(splineEntity))
            {
                return;
            }

            SplineCurve? curve = splines.Get(splineEntity).Curve;
            if (curve == null)
            {
                return;
            }

            float length = curve.Length;
            if (length <= 0.0f)
            {
                return;
            }

            follow.Distance += follow.Speed * deltaTime;
            if (curve.Closed || follow.Loop)
            {
                follow.Distance -= MathF.Floor(follow.Distance / length) * length;
            }
            else if (follow.Distance >= length)
            {
                follow.Distance = length;

                // Arrived.
                follow.Playing = false;
            }
            else if (follow.Distance < 0.0f)
            {
                follow.Distance = 0.0f;
                follow.Playing = false;
            }

            float t = curve.DistanceToT(follow.Distance);
            Float4x4 splineWorld = m_scene.GetWorldMatrix(splineEntity);
            Float3 world = TransformPoint(curve.Evaluate(t), splineWorld);

            // ASSUMES an unparented follower, so local is world. A parented one would need the
            // world position mapped back into its parent's space first.
            Transform transform = m_scene.GetLocalTransform(owner);
            transform.Position = world;

            if (follow.AlignToTangent)
            {
                Float3 tangent = Normalized(TransformDirection(curve.Tangent(t), splineWorld));
                if (LengthSquared(tangent) > 0.5f)
                {
                    // Yaw and pitch that turn -Z onto the tangent, leaving roll alone.
                    float yaw = MathF.Atan2(-tangent.X, -tangent.Z);
                    float horizontal = MathF.Sqrt((tangent.X * tangent.X)
                        + (tangent.Z * tangent.Z));
                    float pitch = MathF.Atan2(tangent.Y, horizontal);
                    transform.Rotation = Quaternion.FromAxisAngle(new Float3(0, 1, 0), yaw)
                        * Quaternion.FromAxisAngle(new Float3(1, 0, 0), pitch);
                }
            }

            m_scene.SetLocalTransform(owner, transform);
        });
    }
}
