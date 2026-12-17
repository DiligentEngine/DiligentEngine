using System;
using Diligent.Core;
using Diligent.Behavior;
using Diligent.Engine.GUI;
using Diligent.Engine.Input;
using Diligent.Engine.Render;
using Diligent.GUI;
using Diligent.Materials;
using Diligent.Scenes;

/// Lamp: an oil lamp the thief can put out and light again. In reach, the HUD says which, and the
/// Interact control does it. Out, its light is off and its flame and chimney stop glowing (their
/// materials swapped for dark ones, MeshComponentManager.SetMaterial), so the room goes as dark as
/// the renderer and the light meter say. Lit at the start unless `lit` is off.
public sealed class Lamp : EntityBehavior
{
    [BehaviorProperty]
    [Description("The thief.")]
    private EntityHandle m_thief = EntityHandle.Invalid;

    [BehaviorProperty]
    [Description("The lamp's light.")]
    private EntityHandle m_light = EntityHandle.Invalid;

    [BehaviorProperty]
    [Description("How near the thief must stand to reach it (m).")]
    private float m_reach = 1.6f;

    [BehaviorProperty]
    [Description("Lit at the start.")]
    private bool m_lit = true;

    [BehaviorProperty]
    [Description("The material slot of the flame.")]
    private int m_flameSlot = 1;

    [BehaviorProperty]
    [Description("The material slot of the chimney.")]
    private int m_chimneySlot = 2;

    [BehaviorProperty, References(typeof(Material))]
    private Guid m_flameLit;

    [BehaviorProperty, References(typeof(Material))]
    private Guid m_flameOut;

    [BehaviorProperty, References(typeof(Material))]
    private Guid m_chimneyLit;

    [BehaviorProperty, References(typeof(Material))]
    private Guid m_chimneyOut;

    private bool m_prompting;

    public override void OnStart() => Apply();

    public override void OnUpdate(float deltaTime)
    {
        Scene? scene = Scene;
        RunInput? input = FindService<RunInput>();
        if (!m_thief.IsAssigned || (scene == null) || (input == null))
        {
            return;
        }

        Float3 a = scene.GetWorldPosition(Entity);
        Float3 b = scene.GetWorldPosition(m_thief);
        float dx = a.X - b.X;
        float dz = a.Z - b.Z;
        bool near = ((dx * dx) + (dz * dz)) <= (m_reach * m_reach);
        if (near && input.WasPressed("Interact"))
        {
            m_lit = !m_lit;
            Apply();
        }

        Prompt(input, near);
    }

    /// A slot below 0 (a torch has no chimney) changes nothing.
    private void Apply()
    {
        Scene? scene = Scene;
        if (scene == null)
        {
            return;
        }

        LightComponentManager? lights = scene.GetSystem<LightComponentManager>();
        if (m_light.IsAssigned && (lights != null) && lights.Has(m_light))
        {
            lights.Edit(m_light).Enabled = m_lit;
        }

        MeshComponentManager? meshes = scene.GetSystem<MeshComponentManager>();
        _ = meshes?.SetMaterial(Entity, m_lit ? m_flameLit : m_flameOut, m_flameSlot);
        _ = meshes?.SetMaterial(Entity, m_lit ? m_chimneyLit : m_chimneyOut, m_chimneySlot);
    }

    /// The HUD's prompt while in reach; cleared on leaving, only by the lamp that set it.
    private void Prompt(RunInput input, bool near)
    {
        RunGui? gui = FindService<RunGui>();
        if (near)
        {
            Node? panel = gui?.Find("hud-prompt-panel");
            if (panel == null)
            {
                return; // the HUD is not up
            }

            // The control Interact takes on the device in hand ("F", "Pad South"), not the
            // action's name.
            string use = input.Describe("Interact");
            if (gui?.Find("hud-prompt") is Label prompt)
            {
                prompt.Text = use + (m_lit ? ": put out the lamp" : ": light the lamp");
            }

            panel.Visible = true;
            if (gui?.Find("hud-pick") is Node pick)
            {
                pick.Visible = false; // a door's
            }

            m_prompting = true;
        }
        else if (m_prompting)
        {
            if (gui?.Find("hud-prompt-panel") is Node panel)
            {
                panel.Visible = false;
            }

            m_prompting = false;
        }
    }
}
