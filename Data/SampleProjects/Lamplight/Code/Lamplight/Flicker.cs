using Diligent.Core;
using Diligent.Behavior;
using Diligent.Engine.Render;
using Diligent.Scenes;
using static Diligent.Core.Math;

/// Flicker: a flame's light that will not hold still. Its intensity wanders round what it was
/// authored at, two slow waves and a quick one, so a torch breathes rather than burns flat. Off (a
/// torch put out, Lamp) it stays off.
public sealed class Flicker : EntityBehavior
{
    /// How far the intensity wanders, as a share of its own.
    private float m_amount = 0.18f;

    /// How fast it wanders.
    private float m_rate = 1.0f;

    private float m_base;

    private float m_time;

    public Flicker()
    {
        Properties.Bind("amount", () => m_amount, v => m_amount = v);
        Properties.Bind("rate", () => m_rate, v => m_rate = v);
    }

    public override void OnStart()
    {
        Scene? scene = Scene;
        LightComponentManager? lights = scene?.GetSystem<LightComponentManager>();
        if ((scene == null) || (lights == null) || !lights.Has(Entity))
        {
            return;
        }

        m_base = lights.Get(Entity).Intensity;
        Float3 at = scene.GetWorldPosition(Entity);
        m_time = (at.X * 1.7f) + (at.Z * 0.9f); // each torch its own
    }

    public override void OnUpdate(float deltaTime)
    {
        LightComponentManager? lights = Scene?.GetSystem<LightComponentManager>();
        if ((lights == null) || !lights.Has(Entity))
        {
            return;
        }

        m_time += deltaTime * m_rate;
        float wave = (0.5f * Sin(m_time * 2.3f)) + (0.3f * Sin((m_time * 5.1f) + 1.3f))
            + (0.2f * Sin((m_time * 13.7f) + 0.4f));
        lights.Get(Entity).Intensity = m_base * (1.0f + (m_amount * wave));
    }
}
