using System;
using Diligent.Core;
using Xunit;

namespace Diligent.Scenes.Tests;

/// The transform hierarchy: the sibling links, world matrix composition, the dirty cascade, the
/// previous frame snapshot, recursive destruction and the cycle guard.
public class TransformTests
{
    [Fact]
    public void ParentingLinksTheSiblingList()
    {
        using Scene scene = new Scene();
        EntityHandle parent = scene.CreateEntity("p");
        EntityHandle a = scene.CreateEntity("a");
        EntityHandle b = scene.CreateEntity("b");

        Assert.True(scene.GetParent(a) == EntityHandle.Invalid, "created as roots");

        scene.SetParent(a, parent);
        scene.SetParent(b, parent);

        Assert.Equal(parent, scene.GetParent(a));
        Assert.Equal(parent, scene.GetParent(b));
        Assert.Equal(2u, scene.GetChildCount(parent));
        Assert.Equal(a, scene.GetFirstChild(parent));
        Assert.Equal(b, scene.GetNextSibling(a));
        Assert.Equal(EntityHandle.Invalid, scene.GetNextSibling(b));

        scene.SetParent(b, EntityHandle.Invalid);
        Assert.Equal(EntityHandle.Invalid, scene.GetParent(b));
        Assert.Equal(1u, scene.GetChildCount(parent));
        Assert.Equal(EntityHandle.Invalid, scene.GetNextSibling(a));
    }

    [Fact]
    public void AWorldMatrixComposesTheLocalWithItsParent()
    {
        using Scene scene = new Scene();
        EntityHandle parent = scene.CreateEntity();
        EntityHandle child = scene.CreateEntity();
        scene.SetLocalPosition(parent, new Float3(10, 0, 0));
        scene.SetLocalPosition(child, new Float3(5, 0, 0));
        scene.SetParent(child, parent);

        scene.UpdateTransforms();

        Assert.True(Near(scene.GetWorldPosition(parent).X, 10.0f));
        Assert.True(Near(scene.GetWorldPosition(child).X, 15.0f),
            "the parent's ten and its own five");
        Assert.True(scene.IsTransformUpdatedThisFrame(child));
        Assert.Equal(2, scene.TransformsUpdatedThisFrame.Length);
    }

    /// Moving a parent recomputes its descendants and NOTHING ELSE. That selectivity is the whole
    /// reason for the dirty flag: a scene recomputing everything every frame would not need one.
    [Fact]
    public void TheDirtyCascadeRecomputesDescendantsAndNothingElse()
    {
        using Scene scene = new Scene();
        EntityHandle parent = scene.CreateEntity();
        EntityHandle child = scene.CreateEntity();
        EntityHandle other = scene.CreateEntity();
        scene.SetParent(child, parent);
        scene.UpdateTransforms();

        // A frame where nothing moved recomputes nothing at all.
        scene.UpdateTransforms();
        Assert.Equal(0, scene.TransformsUpdatedThisFrame.Length);

        scene.SetLocalPosition(parent, new Float3(0, 7, 0));
        scene.UpdateTransforms();
        Assert.True(scene.IsTransformUpdatedThisFrame(parent));
        Assert.True(scene.IsTransformUpdatedThisFrame(child));
        Assert.False(scene.IsTransformUpdatedThisFrame(other));
        Assert.True(Near(scene.GetWorldPosition(child).Y, 7.0f));
    }

    /// Marking dirty went up as well as down: a moved child dirtied its parent, and the parent its
    /// other children, so one entity moved recomputed everything under its root.
    [Fact]
    public void MovingAChildLeavesItsParentAndItsSiblingsClean()
    {
        using Scene scene = new Scene();
        EntityHandle root = scene.CreateEntity();
        EntityHandle a = scene.CreateEntity();
        EntityHandle b = scene.CreateEntity();
        EntityHandle aChild = scene.CreateEntity();
        scene.SetParent(a, root);
        scene.SetParent(b, root);
        scene.SetParent(aChild, a);
        scene.SetLocalPosition(root, new Float3(1, 0, 0));
        scene.UpdateTransforms();

        // Settled.
        scene.UpdateTransforms();

        scene.SetLocalPosition(a, new Float3(0, 2, 0));
        scene.UpdateTransforms();
        Assert.True(scene.IsTransformUpdatedThisFrame(a));
        Assert.True(scene.IsTransformUpdatedThisFrame(aChild));
        Assert.False(scene.IsTransformUpdatedThisFrame(root), "the parent stays clean");
        Assert.False(scene.IsTransformUpdatedThisFrame(b), "and the sibling");
        Assert.Equal(2, scene.TransformsUpdatedThisFrame.Length);
        Assert.True(Near(scene.GetWorldPosition(aChild).X, 1.0f), "still under the root's offset");
        Assert.True(Near(scene.GetWorldPosition(aChild).Y, 2.0f));
    }

    /// The previous world matrix is what a motion vector is computed from, so it has to hold LAST
    /// frame's value while something moves, and catch up the frame after it stops. Otherwise a
    /// stopped object smears forever.
    [Fact]
    public void ThePreviousWorldMatrixSnapshotsThePriorFrame()
    {
        using Scene scene = new Scene();
        EntityHandle entity = scene.CreateEntity();

        scene.SetLocalPosition(entity, new Float3(1, 0, 0));
        scene.UpdateTransforms();
        Assert.True(Near(scene.GetWorldPosition(entity).X, 1.0f));

        scene.SetLocalPosition(entity, new Float3(4, 0, 0));
        scene.UpdateTransforms();
        Assert.True(Near(scene.GetWorldPosition(entity).X, 4.0f));
        Assert.True(Near(scene.GetPrevWorldMatrix(entity).M[3][0], 1.0f), "last frame's");

        // The frame it stops: previous catches up to current.
        scene.UpdateTransforms();
        Assert.True(Near(scene.GetPrevWorldMatrix(entity).M[3][0], 4.0f));
    }

    [Fact]
    public void DestroyingAParentDestroysItsWholeSubtree()
    {
        using Scene scene = new Scene();
        EntityHandle parent = scene.CreateEntity();
        EntityHandle child = scene.CreateEntity();
        EntityHandle grandchild = scene.CreateEntity();
        EntityHandle bystander = scene.CreateEntity();
        scene.SetParent(child, parent);
        scene.SetParent(grandchild, child);
        Assert.Equal(4u, scene.EntityCount);

        scene.DestroyEntity(parent);

        Assert.False(scene.IsValid(parent));
        Assert.False(scene.IsValid(child));
        Assert.False(scene.IsValid(grandchild));
        Assert.True(scene.IsValid(bystander));
        Assert.Equal(1u, scene.EntityCount);
    }

    /// A reparent that would form a cycle is REFUSED, not half applied. A cycle would make the
    /// transform walk recurse forever, so this guard is what keeps the update total.
    [Fact]
    public void AReparentUnderItsOwnDescendantIsRefused()
    {
        using Scene scene = new Scene();
        EntityHandle a = scene.CreateEntity();
        EntityHandle b = scene.CreateEntity();
        EntityHandle c = scene.CreateEntity();
        scene.SetParent(b, a);
        scene.SetParent(c, b);

        scene.SetParent(a, c);
        Assert.True(scene.GetParent(a) == EntityHandle.Invalid, "a stays a root");
        Assert.True(scene.GetParent(c) == b, "the tree is intact");

        // And a normal move still works afterwards, without the update looping.
        scene.SetParent(a, EntityHandle.Invalid);
        scene.UpdateTransforms();
        Assert.Equal(1u, scene.GetChildCount(a));
    }

    [Fact]
    public void DestroyingAChildSplicesItOutOfTheSiblingList()
    {
        using Scene scene = new Scene();
        EntityHandle parent = scene.CreateEntity();
        EntityHandle a = scene.CreateEntity();
        EntityHandle b = scene.CreateEntity();
        EntityHandle c = scene.CreateEntity();
        scene.SetParent(a, parent);
        scene.SetParent(b, parent);
        scene.SetParent(c, parent);
        Assert.Equal(3u, scene.GetChildCount(parent));

        // The MIDDLE child, which is the case that needs both back and forward links.
        scene.DestroyEntity(b);

        Assert.Equal(2u, scene.GetChildCount(parent));
        Assert.Equal(a, scene.GetFirstChild(parent));
        Assert.Equal(c, scene.GetNextSibling(a));
    }

    /// The editor's reparent: the entity stays exactly where it is in the world, and its LOCAL
    /// transform absorbs the difference.
    [Fact]
    public void AKeepWorldReparentLeavesTheEntityWhereItIs()
    {
        using Scene scene = new Scene();
        EntityHandle parentA = scene.CreateEntity("A");
        EntityHandle parentB = scene.CreateEntity("B");
        EntityHandle child = scene.CreateEntity("child");

        Transform transformA = new Transform
        {
            Position = new Float3(10.0f, 0.0f, 0.0f),
            Rotation = Quaternion.FromAxisAngle(new Float3(0, 1, 0), 0.7f),
        };
        scene.SetLocalTransform(parentA, transformA);

        Transform transformB = new Transform
        {
            Position = new Float3(-5.0f, 2.0f, 1.0f),
            Scale = new Float3(2.0f, 2.0f, 2.0f),
        };
        scene.SetLocalTransform(parentB, transformB);

        Transform transformChild = new Transform
        {
            Position = new Float3(1.0f, 2.0f, 3.0f),
        };
        scene.SetLocalTransform(child, transformChild);
        scene.SetParent(child, parentA);

        Float4x4 before = scene.ComposeWorldMatrix(child);

        scene.SetParent(child, parentB, true);
        Assert.Equal(parentB, scene.GetParent(child));
        AssertMatricesMatch(scene.ComposeWorldMatrix(child), before);

        // The local DID change: the same place in the world, under a different parent.
        Assert.True(System.Math.Abs(scene.GetLocalTransform(child).Position.X - 1.0f) > 0.0001f);

        // Out to the root, where the local becomes the world.
        scene.SetParent(child, EntityHandle.Invalid, true);
        AssertMatricesMatch(scene.ComposeWorldMatrix(child), before);

        // A REFUSED move leaves the local alone: nothing moved, so nothing is rewritten.
        scene.SetParent(parentB, parentB, true);
        Assert.Equal(EntityHandle.Invalid, scene.GetParent(parentB));
    }

    /// A child reparented under a CLEAN parent must still recompute.
    ///
    /// The regression this pins: the update once walked only dirty ROOTS, so a freshly parented
    /// child under a settled parent kept its stale matrix until something moved the parent, and a
    /// pasted entity drew at the origin until the scene was reloaded.
    [Fact]
    public void AChildReparentedUnderACleanParentStillRecomputes()
    {
        using Scene scene = new Scene();
        EntityHandle parent = scene.CreateEntity("parent");
        scene.SetLocalPosition(parent, new Float3(10, 0, 0));
        scene.UpdateTransforms();

        // The paste sequence: create at the root, set the authored local, then parent.
        EntityHandle child = scene.CreateEntity("child");
        scene.SetLocalPosition(child, new Float3(0, 5, 0));
        scene.SetParent(child, parent);
        scene.UpdateTransforms();

        Float4x4 world = scene.GetWorldMatrix(child);
        Assert.True(Near(world.M[3][0], 10.0f), "the parent's offset is composed in");
        Assert.True(Near(world.M[3][1], 5.0f), "and its own authored local");
    }

    /// Read mid-update (a script after physics moved the entity, before UpdateTransforms), the
    /// world pose is this frame's: the cached matrix had answered last frame's. The previous matrix
    /// keeps last frame's, and after UpdateTransforms the cache agrees.
    [Fact]
    public void AWorldMatrixReadBeforeUpdateTransformsIsCurrent()
    {
        using Scene scene = new Scene();
        EntityHandle parent = scene.CreateEntity();
        EntityHandle child = scene.CreateEntity();
        EntityHandle other = scene.CreateEntity();
        scene.SetLocalPosition(parent, new Float3(10, 0, 0));
        scene.SetLocalPosition(child, new Float3(5, 0, 0));
        scene.SetLocalPosition(other, new Float3(0, 0, 3));
        scene.SetParent(child, parent);
        scene.UpdateTransforms();

        // Settled: the previous matrices caught up.
        scene.UpdateTransforms();

        scene.SetLocalPosition(parent, new Float3(20, 0, 0));
        Assert.True(Near(scene.GetWorldPosition(parent).X, 20.0f), "moved: fresh");
        Assert.True(Near(scene.GetWorldPosition(child).X, 25.0f), "under a moved parent: fresh");
        Assert.True(Near(scene.GetWorldPosition(other).Z, 3.0f), "untouched: the cache");
        Assert.True(Near(scene.GetPrevWorldMatrix(child).M[3][0], 15.0f), "last frame's, kept");

        scene.UpdateTransforms();
        Assert.True(Near(scene.GetWorldPosition(child).X, 25.0f), "the cache agrees");
        Assert.True(Near(scene.GetPrevWorldMatrix(child).M[3][0], 15.0f));
    }

    /// Each scene instance has its own serial, never reused: what tells the renderer a view now
    /// shows another scene.
    ///
    /// The Beef leaned on the stack reusing one ADDRESS to make the point that the serial is not
    /// the address. A C# scene has no address to reuse, so the serial counter is what is checked:
    /// it only ever goes up, so a scene made after another was disposed cannot repeat its serial.
    [Fact]
    public void EachSceneHasItsOwnSerial()
    {
        using Scene a = new Scene();
        using Scene b = new Scene();
        Assert.True((a.Serial != 0) && (b.Serial != 0) && (a.Serial != b.Serial));

        ulong first;
        using (Scene c = new Scene())
        {
            first = c.Serial;
        }

        using Scene d = new Scene();
        Assert.True(d.Serial != first, "a later scene is another serial");
        Assert.True(d.Serial > first, "and the counter only goes up");
    }

    /// An entity moved in two updates before one read is listed once, with its subtree; cleared, it
    /// is listed again when it next moves.
    [Fact]
    public void AMovedListHoldsAnEntityMovedTwiceOnceWithItsSubtree()
    {
        using Scene scene = new Scene();
        EntityHandle parent = scene.CreateEntity();
        EntityHandle child = scene.CreateEntity();
        EntityHandle still = scene.CreateEntity();
        scene.SetParent(child, parent);

        // Settled before the list exists: nothing to report.
        scene.UpdateTransforms();
        ChangeListId list = scene.AddMovedList();
        Assert.True(list.IsValid);
        Assert.True(scene.Moved(list).IsEmpty);

        scene.SetLocalPosition(parent, new Float3(1, 0, 0));
        scene.UpdateTransforms();
        scene.SetLocalPosition(parent, new Float3(2, 0, 0));
        scene.UpdateTransforms();
        Assert.Equal(1, CountIn(scene.Moved(list), parent));
        Assert.True(CountIn(scene.Moved(list), child) == 1, "moved with its parent");
        Assert.Equal(0, CountIn(scene.Moved(list), still));
        Assert.Equal(2, scene.Moved(list).Length);

        scene.ClearMoved(list);
        Assert.True(scene.Moved(list).IsEmpty);

        // Nothing moved.
        scene.UpdateTransforms();
        Assert.True(scene.Moved(list).IsEmpty);
        scene.SetLocalPosition(child, new Float3(0, 1, 0));
        scene.UpdateTransforms();
        Assert.True(scene.Moved(list).Length == 1, "listed again once cleared");
        Assert.Equal(child, scene.Moved(list)[0]);
    }

    /// An update from outside the frame (a tool's) loses nothing a consumer reads once a frame,
    /// where the per-frame list holds only the last update's.
    [Fact]
    public void AMovedListKeepsAnUpdateFromOutsideTheFrame()
    {
        using Scene scene = new Scene();
        EntityHandle first = scene.CreateEntity();
        EntityHandle second = scene.CreateEntity();
        ChangeListId list = scene.AddMovedList();
        scene.SetLocalPosition(first, new Float3(1, 0, 0));

        // A tool's update between two frames.
        scene.UpdateTransforms();
        scene.SetLocalPosition(second, new Float3(1, 0, 0));

        // The frame's.
        scene.UpdateTransforms();
        Assert.Equal(1, scene.TransformsUpdatedThisFrame.Length);
        Assert.Equal(1, CountIn(scene.Moved(list), first));
        Assert.Equal(1, CountIn(scene.Moved(list), second));
    }

    /// A destroyed entity's entry reads as invalid, and its slot's next entity is listed afresh.
    [Fact]
    public void AMovedListsDestroyedEntryReadsInvalidAndItsSlotsNextIsListedAfresh()
    {
        using Scene scene = new Scene();
        EntityHandle gone = scene.CreateEntity();
        ChangeListId list = scene.AddMovedList();
        scene.SetLocalPosition(gone, new Float3(1, 0, 0));
        scene.UpdateTransforms();
        scene.DestroyEntity(gone);

        // Takes the freed slot.
        EntityHandle next = scene.CreateEntity();
        Assert.Equal(gone.Index, next.Index);
        scene.SetLocalPosition(next, new Float3(2, 0, 0));
        scene.UpdateTransforms();
        Assert.Equal(2, scene.Moved(list).Length);
        Assert.False(scene.IsValid(scene.Moved(list)[0]),
            "the destroyed one, never read as the next");
        Assert.Equal(next, scene.Moved(list)[1]);
    }

    /// Lists are independent, a removed one is reused, and an unknown id reads empty.
    [Fact]
    public void MovedListsAreIndependentReusedAndAnUnknownIdReadsEmpty()
    {
        using Scene scene = new Scene();
        EntityHandle entity = scene.CreateEntity();
        ChangeListId a = scene.AddMovedList();
        ChangeListId b = scene.AddMovedList();
        Assert.False(a == b);
        scene.SetLocalPosition(entity, new Float3(1, 0, 0));
        scene.UpdateTransforms();
        scene.ClearMoved(a);
        Assert.True(scene.Moved(a).IsEmpty);
        Assert.True(scene.Moved(b).Length == 1, "b's reader has not read yet");

        scene.RemoveMovedList(a);
        Assert.True(scene.Moved(a).IsEmpty);
        ChangeListId again = scene.AddMovedList();
        Assert.True(again == a, "the slot reused, starting empty");
        Assert.True(scene.Moved(again).IsEmpty);

        // `new`, not `default`: the parameterless constructor is what makes an id invalid, and a
        // zeroed one would name list nought.
        Assert.True(scene.Moved(new ChangeListId()).IsEmpty);

        // Harmless.
        scene.ClearMoved(new ChangeListId());
    }

    /// An ancestor made inactive lists its subtree, each once, and one already inactive on its own
    /// is not listed.
    [Fact]
    public void AnAncestorMadeInactiveListsItsSubtreeOnce()
    {
        using Scene scene = new Scene();
        EntityHandle root = scene.CreateEntity();
        EntityHandle child = scene.CreateEntity();
        EntityHandle grandchild = scene.CreateEntity();
        EntityHandle off = scene.CreateEntity();
        scene.SetParent(child, root);
        scene.SetParent(grandchild, child);
        scene.SetParent(off, root);

        // Inactive on its own already.
        scene.SetActive(off, false);
        ChangeListId list = scene.AddActivityList();
        Assert.True(scene.ActivityChanged(list).IsEmpty);

        scene.SetActive(root, false);
        Assert.True(scene.ActivityChanged(list).Length == 3,
            "root, child, grandchild; not off");
        Assert.Equal(1, CountIn(scene.ActivityChanged(list), grandchild));
        Assert.Equal(0, CountIn(scene.ActivityChanged(list), off));

        // Flipped back before the read: still listed once.
        scene.SetActive(root, true);
        Assert.Equal(3, scene.ActivityChanged(list).Length);
        Assert.True(scene.IsEffectivelyActive(grandchild));

        scene.ClearActivityChanged(list);

        // No change: nothing listed.
        scene.SetActive(root, true);
        Assert.True(scene.ActivityChanged(list).IsEmpty);

        // Moved between active parents: still active.
        scene.SetParent(grandchild, root);
        Assert.True(scene.ActivityChanged(list).IsEmpty,
            "a reparent that flips nothing lists nothing");
    }

    /// A reparent under an inactive parent lists the entity, though no flag of its own changed, and
    /// out from under one lists it again.
    [Fact]
    public void AReparentUnderAnInactiveParentListsTheEntity()
    {
        using Scene scene = new Scene();
        EntityHandle hidden = scene.CreateEntity();
        EntityHandle mover = scene.CreateEntity();
        scene.SetActive(hidden, false);
        ChangeListId list = scene.AddActivityList();
        scene.SetParent(mover, hidden);
        Assert.Equal(1, scene.ActivityChanged(list).Length);
        Assert.Equal(mover, scene.ActivityChanged(list)[0]);
        Assert.False(scene.IsEffectivelyActive(mover));
        scene.ClearActivityChanged(list);
        scene.SetParent(mover, EntityHandle.Invalid);
        Assert.Equal(1, scene.ActivityChanged(list).Length);
        Assert.True(scene.IsEffectivelyActive(mover));

        scene.ClearActivityChanged(list);
        scene.SetActive(hidden, true);
        scene.SetActive(hidden, false);

        // Listed, then destroyed: its entry reads as invalid.
        scene.DestroyEntity(hidden);
        Assert.Equal(1, scene.ActivityChanged(list).Length);
        Assert.False(scene.IsValid(scene.ActivityChanged(list)[0]));
    }

    private static bool Near(float a, float b) => System.Math.Abs(a - b) < 1e-4f;

    private static void AssertMatricesMatch(Float4x4 actual, Float4x4 expected)
    {
        for (int row = 0; row < 4; row++)
        {
            for (int column = 0; column < 4; column++)
            {
                Assert.True(
                    System.Math.Abs(actual.M[row][column] - expected.M[row][column]) < 0.001f);
            }
        }
    }

    /// How many times entity is in entries.
    private static int CountIn(ReadOnlySpan<EntityHandle> entries, EntityHandle entity)
    {
        int count = 0;
        foreach (EntityHandle listed in entries)
        {
            if (listed == entity)
            {
                count++;
            }
        }

        return count;
    }
}
