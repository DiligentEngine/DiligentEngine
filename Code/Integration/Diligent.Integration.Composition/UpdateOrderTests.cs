using Diligent.Engine.Behavior;
using Diligent.Engine.Composition;
using Diligent.Scenes;
using Xunit;

namespace Diligent.Integration.Composition;

/// The update order across the domains, on a scene composed as a game composes it: the scene's
/// behaviours run before the systems that act on what one writes, so a destination or a graph
/// parameter set in an update takes effect that frame.
///
/// THE CROWD'S HALF WAITS FOR NAVIGATION. The Beef added the navigation scene managers and
/// asserted the behaviour system's order against the crowd's by name, the two having an order of
/// their own rather than a tie the domain list breaks. The navigation plugin is not ported (its
/// foundation is Recast's binding, which the plugin block's note holds), so what is left is the
/// claim that covers every system the port does have: all of them run after the behaviours.
public class UpdateOrderTests
{
    [Fact]
    public void BehavioursUpdateBeforeEverySystemOfAComposedScene()
    {
        using Scene level = new Scene("level");
        EngineSceneComposition.AddAllSceneManagers(level);
        BehaviorSystem? behaviours = level.GetSystem<BehaviorSystem>();
        Assert.NotNull(behaviours);

        // Every other system of the scene comes after them, so nothing a behaviour drives has
        // run before it this frame.
        foreach (SceneSystem system in level.Systems)
        {
            if (system != behaviours)
            {
                Assert.True(system.UpdateOrder > behaviours.UpdateOrder,
                    $"{system.GetType()} runs before the behaviours");
            }
        }
    }
}
