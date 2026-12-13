using System.Collections.Generic;
using Diligent.Scenes;

namespace Navigation;

/// The pool of navigation agents.
public sealed class NavAgentComponentManager : SerializableComponentManager<NavAgentComponent>
{
    /// An agent whose component went (its entity destroyed, or the component removed), for the
    /// navigation to take out of its crowd on its next update.
    public struct ReleasedAgent
    {
        public int ZoneIndex;
        public NavigationAgentId AgentId;
    }

    private readonly List<ReleasedAgent> m_released = [];

    /// The agents released since the last call, moved into `outReleased`.
    public void TakeReleased(List<ReleasedAgent> outReleased)
    {
        System.ArgumentNullException.ThrowIfNull(outReleased);

        outReleased.AddRange(m_released);
        m_released.Clear();
    }

    protected override void OnComponentDestroyed(ref NavAgentComponent component,
        EntityHandle entity)
    {
        if (component.AgentId.IsValid)
        {
            m_released.Add(new ReleasedAgent
            {
                ZoneIndex = component.ZoneIndex,
                AgentId = component.AgentId,
            });
        }
    }
}
