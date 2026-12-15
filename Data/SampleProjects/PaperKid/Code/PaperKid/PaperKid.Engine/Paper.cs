using System;
using Diligent.Core;
using Diligent.Behavior;
using Diligent.Scenes;
using Diligent.Scenes.Resource;

/// Paper: a thrown newspaper. Entering any trigger, it tells that trigger's entity it arrived
/// ("PaperArrived"); only a subscriber's delivery zone answers, so nothing here needs to know
/// which triggers are porches. Its first hard landing kicks up a puff of dust. Gone a while after
/// it is thrown, delivered or not.
public sealed class Paper : EntityBehavior
{
    /// FX/FxPuff: the dust where a paper lands.
    private static readonly Guid FxPuff = new Guid("4853debf-2938-4c6e-aca9-400ca73a47c3");

    private float m_lifetime = 6.0f;

    private float m_age;

    private bool m_landed;

    public Paper()
    {
        Properties.Bind("lifetime", () => m_lifetime, v => m_lifetime = v);

        // A trigger carries the other entity alone; a contact carries the other entity, the point,
        // the normal and the speed, in that order.
        Messages.SubscribeArgs("triggerEnter", args => Send(args[0].AsEntity(), "PaperArrived"));
        Messages.SubscribeArgs("contactBegin", OnContactBegin);
    }

    private void OnContactBegin(BehaviorArgs args)
    {
        // A SLOW TOUCH IS NOT A LANDING: a paper rolling against a kerb should not throw dust, and
        // only the first hard one does, so a paper that bounces twice puffs once.
        if (m_landed || (args[3].AsFloat() < 2.0f))
        {
            return;
        }

        m_landed = true;
        _ = Scene?.GetSystem<PrefabSpawnSystem>()?.Spawn(FxPuff, args[1].AsFloat3());
    }

    public override void OnUpdate(float deltaTime)
    {
        m_age += deltaTime;
        if (m_age < m_lifetime)
        {
            return;
        }

        Scene?.DestroyEntity(Entity);
    }
}
