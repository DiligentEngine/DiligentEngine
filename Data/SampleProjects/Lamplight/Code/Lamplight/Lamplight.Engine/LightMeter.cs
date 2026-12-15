using Diligent.Core;
using Diligent.Behavior;
using Diligent.Engine.GUI;
using Diligent.Engine.Render;
using Diligent.GUI;
using Diligent.Scenes;
using static Diligent.Core.Math;

/// LightMeter: how lit the thief is, on the HUD. The light reaching the chest (the renderer's own
/// lights, falloff and shadows, RenderExtract.LightAt), as a meter that eases toward it and a word
/// for it. Darkness is cover; the guards read the same light. In the dark he would be lost to the
/// player too, so as the meter empties his figure takes on a faint cold glow of its own (its
/// materials' EmissiveColor, for this mesh alone): seen by the camera, lighting nothing, so the
/// meter and the guards still read the dark.
public sealed class LightMeter : EntityBehavior
{
    /// Where the light is read, above the thief's centre (m): the chest.
    private float m_chestHeight = 0.4f;

    /// The light (luminance) that fills half the meter.
    private float m_halfLight = 0.15f;

    /// How quickly the meter follows the light.
    private float m_follow = 6.0f;

    /// Below this much light (the meter's 0..1) the glow comes up.
    private float m_glowBelow = 0.3f;

    /// The glow's strength in full dark (its EmissiveColor intensity).
    private float m_glowStrength = 0.03f;

    /// How many material slots the figure has.
    private int m_slots = 7;

    private float m_shown;

    private EntityHandle m_figure = EntityHandle.Invalid;

    /// The glow last set.
    private float m_glow = -1.0f;

    public LightMeter()
    {
        Properties.Bind("chestHeight", () => m_chestHeight, v => m_chestHeight = v);
        Properties.Bind("halfLight", () => m_halfLight, v => m_halfLight = v);
        Properties.Bind("follow", () => m_follow, v => m_follow = v);
        Properties.Bind("glowBelow", () => m_glowBelow, v => m_glowBelow = v);
        Properties.Bind("glowStrength", () => m_glowStrength, v => m_glowStrength = v);
        Properties.Bind("slots", () => m_slots, v => m_slots = v);
    }

    /// How lit, 0..1: the luminance over itself plus `halfLight`, so the dark between the lamps
    /// reads near empty, moonlight about half and standing under a lamp near full.
    private float Level(Scene scene)
    {
        Float3 p = scene.GetWorldPosition(Entity);
        Float3 light = RenderExtract.LightAt(scene, new Float3(p.X, p.Y + m_chestHeight, p.Z));
        float luminance = (0.2126f * light.X) + (0.7152f * light.Y) + (0.0722f * light.Z);
        return luminance / (luminance + m_halfLight);
    }

    public override void OnStart()
    {
        Scene? scene = Scene;
        if (scene != null)
        {
            m_shown = Level(scene);
        }
    }

    public override void OnUpdate(float deltaTime)
    {
        Scene? scene = Scene;
        if (scene == null)
        {
            return;
        }

        m_shown += (Level(scene) - m_shown) * Min(m_follow * deltaTime, 1.0f);

        // The HUD is the game's (Lamplight pushes it before the level loads), looked up each
        // frame: a new level's HUD is a new tree.
        RunGui? gui = FindService<RunGui>();
        if (gui?.Find("hud-light") is ProgressBar bar)
        {
            bar.Value = m_shown;
            if (gui.Find("hud-light-label") is Label label)
            {
                label.Text = (m_shown < 0.25f) ? "Hidden" : ((m_shown < 0.6f) ? "Dim" : "Lit");
            }
        }

        Glow(scene);
    }

    /// The glow from the meter: none above `glowBelow`, rising to `glowStrength` in full dark. Set
    /// only when it has moved a step, not every frame.
    private void Glow(Scene scene)
    {
        float dark = (m_glowBelow - m_shown) / m_glowBelow;
        float g = m_glowStrength * Clamp(dark, 0.0f, 1.0f);
        if (Abs(g - m_glow) < 0.01f)
        {
            return;
        }

        m_glow = g;
        EntityHandle figure = Figure(scene);
        MeshComponentManager? meshes = scene.GetSystem<MeshComponentManager>();
        if (!figure.IsAssigned || (meshes == null))
        {
            return;
        }

        for (int slot = 0; slot < m_slots; ++slot)
        {
            _ = meshes.SetMaterialProperty(figure, slot, "EmissiveColor",
                new Float4(0.55f, 0.65f, 0.9f, g), 16);
        }
    }

    /// The figure's mesh, in the model under the thief (Thief finds it the same way).
    private EntityHandle Figure(Scene scene)
    {
        if (!m_figure.IsAssigned)
        {
            EntityHandle model = scene.FindChildByName(Entity, "Thief");
            EntityHandle rig = model.IsAssigned ? scene.FindChildByName(model, "ThiefRig")
                : EntityHandle.Invalid;
            m_figure = rig.IsAssigned ? scene.FindChildByName(rig, "Thief") : EntityHandle.Invalid;
        }

        return m_figure;
    }
}
