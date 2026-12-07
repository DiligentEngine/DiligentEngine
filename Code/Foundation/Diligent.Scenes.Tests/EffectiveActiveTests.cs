using Xunit;

namespace Diligent.Scenes.Tests;

/// The EFFECTIVE active state: an entity's own flag AND every ancestor's.
///
/// The bit is cached and resettled only at the choke points that can change it, creation,
/// SetActive and a reparent, so reading it is O(1) rather than a walk up the chain on every gate.
/// These tests are about that cache staying honest.
public class EffectiveActiveTests
{
    /// Darkening the MIDDLE of a chain darks everything below it, and leaves every own flag below
    /// untouched, so turning it back on restores exactly what was on before.
    [Fact]
    public void AMidAncestorDarksTheWholeSubtree()
    {
        using Scene scene = new Scene("eff");
        EntityHandle a = scene.CreateEntity("a");
        EntityHandle b = scene.CreateEntity("b");
        EntityHandle c = scene.CreateEntity("c");
        EntityHandle d = scene.CreateEntity("d");
        scene.SetParent(b, a);
        scene.SetParent(c, b);
        scene.SetParent(d, c);

        Assert.True(scene.IsEffectivelyActive(a));
        Assert.True(scene.IsEffectivelyActive(d));

        scene.SetActive(b, false);
        Assert.True(scene.IsEffectivelyActive(a), "above the toggle is unaffected");
        Assert.False(scene.IsEffectivelyActive(b));
        Assert.False(scene.IsEffectivelyActive(c));
        Assert.False(scene.IsEffectivelyActive(d));

        // The own flags below are NOT written, which is what makes the restore exact.
        Assert.True(scene.IsActive(c));
        Assert.True(scene.IsActive(d));

        scene.SetActive(b, true);
        Assert.True(scene.IsEffectivelyActive(c));
        Assert.True(scene.IsEffectivelyActive(d));
    }

    /// The restore is exact in BOTH directions: a child that was off before the parent went off is
    /// still off after the parent comes back.
    [Fact]
    public void AChildsOwnFlagSurvivesAParentToggle()
    {
        using Scene scene = new Scene("eff2");
        EntityHandle parent = scene.CreateEntity("p");
        EntityHandle onChild = scene.CreateEntity("on");
        EntityHandle offChild = scene.CreateEntity("off");
        scene.SetParent(onChild, parent);
        scene.SetParent(offChild, parent);
        scene.SetActive(offChild, false);

        scene.SetActive(parent, false);
        Assert.False(scene.IsEffectivelyActive(onChild));
        Assert.False(scene.IsEffectivelyActive(offChild));

        scene.SetActive(parent, true);
        Assert.True(scene.IsEffectivelyActive(onChild), "was on, so back on");
        Assert.False(scene.IsEffectivelyActive(offChild), "its own flag is still off");
        Assert.False(scene.IsActive(offChild));
    }

    /// A REPARENT changes the ancestor chain without touching a flag, so the cache has to resettle
    /// from the move alone.
    [Fact]
    public void ReparentingIntoAndOutOfADarkSubtreeResettles()
    {
        using Scene scene = new Scene("eff3");
        EntityHandle darkHost = scene.CreateEntity("host");
        EntityHandle mover = scene.CreateEntity("mover");
        EntityHandle moverChild = scene.CreateEntity("mc");
        scene.SetParent(moverChild, mover);
        scene.SetActive(darkHost, false);

        scene.SetParent(mover, darkHost);
        Assert.False(scene.IsEffectivelyActive(mover));
        Assert.False(scene.IsEffectivelyActive(moverChild), "the whole subtree came with it");
        Assert.True(scene.IsActive(mover), "the move did not write its own flag");

        scene.SetParent(mover, EntityHandle.Invalid);
        Assert.True(scene.IsEffectivelyActive(mover));
        Assert.True(scene.IsEffectivelyActive(moverChild));
    }

    /// MoveBefore can change the parent as well as the position, so it resettles too. This is the
    /// case a splice that only reordered would miss.
    [Fact]
    public void MoveBeforeAcrossParentsResettlesTheSubtree()
    {
        using Scene scene = new Scene("eff4");
        EntityHandle activeParent = scene.CreateEntity("ap");
        EntityHandle inactiveParent = scene.CreateEntity("ip");
        EntityHandle anchor = scene.CreateEntity("anchor");
        EntityHandle mover = scene.CreateEntity("mover");
        scene.SetParent(anchor, inactiveParent);
        scene.SetParent(mover, activeParent);
        scene.SetActive(inactiveParent, false);

        scene.MoveBefore(mover, anchor);
        Assert.Equal(inactiveParent, scene.GetParent(mover));
        Assert.False(scene.IsEffectivelyActive(mover));
    }

    [Fact]
    public void ACreatedRootIsActiveAndADeadHandleIsNot()
    {
        using Scene scene = new Scene("eff5");
        EntityHandle entity = scene.CreateEntity("e");
        Assert.True(scene.IsEffectivelyActive(entity), "created as an active root");
        Assert.False(scene.IsEffectivelyActive(EntityHandle.Invalid));

        scene.DestroyEntity(entity);
        Assert.False(scene.IsEffectivelyActive(entity));
    }
}
