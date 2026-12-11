using System;
using Diligent.Scenes;
using Xunit;

namespace Diligent.Engine.Animation.Tests;

/// The meshes an animator manager poses, recorded afresh each frame: their version moves when one
/// starts or stops being posed, and stays when the same meshes are posed again (whoever poses
/// them).
public sealed class PosedMeshesTests
{
    [Fact]
    public void TheVersionMovesWhenAMeshStartsOrStopsBeingPosedAndOnlyThen()
    {
        EntityHandle mesh = new EntityHandle(3, 1);
        EntityHandle other = new EntityHandle(7, 1);

        // mesh's index, taken by another entity.
        EntityHandle reused = new EntityHandle(3, 2);
        EntityHandle animator = new EntityHandle(1, 1);
        EntityHandle second = new EntityHandle(2, 1);
        PosedMeshes posed = new PosedMeshes();

        ulong none = Frame(posed, [], animator);
        ulong one = Frame(posed, [mesh], animator);

        // Starts being posed.
        Assert.NotEqual(none, one);

        // The same again.
        Assert.Equal(one, Frame(posed, [mesh], animator));

        // By another animator: still posed.
        Assert.Equal(one, Frame(posed, [mesh], second));

        posed.Begin();
        posed.Record(mesh, animator);

        // Two animators naming it in one frame.
        posed.Record(mesh, second);
        posed.End();
        Assert.Equal(one, posed.Version);

        // Another starts.
        ulong two = Frame(posed, [mesh, other], animator);
        Assert.NotEqual(one, two);

        // And stops.
        ulong back = Frame(posed, [mesh], animator);
        Assert.NotEqual(two, back);

        // The index posed is another entity's now.
        ulong taken = Frame(posed, [reused], animator);
        Assert.NotEqual(back, taken);

        // Nothing posed.
        Assert.NotEqual(taken, Frame(posed, [], animator));
    }

    /// A mesh posed before its animator's player evaluates has no palette yet: the version moves
    /// when the palette arrives, though the same mesh stays posed by the same animator.
    [Fact]
    public void TheVersionMovesWhenAPosedMeshsPaletteArrives()
    {
        PosedMeshes posed = new PosedMeshes();
        EntityHandle mesh = new EntityHandle(3, 1);
        EntityHandle animator = new EntityHandle(7, 1);
        posed.Begin();
        posed.Record(mesh, animator, false);
        posed.End();
        ulong waiting = posed.Version;
        posed.Begin();
        posed.Record(mesh, animator, false);
        posed.End();
        Assert.Equal(waiting, posed.Version);
        posed.Begin();
        posed.Record(mesh, animator, true);
        posed.End();
        Assert.NotEqual(waiting, posed.Version);
    }

    /// One frame posing `meshes`, all by `animator`; the version after it.
    private static ulong Frame(PosedMeshes posed, ReadOnlySpan<EntityHandle> meshes,
        EntityHandle animator)
    {
        posed.Begin();
        foreach (EntityHandle mesh in meshes)
        {
            posed.Record(mesh, animator);
        }

        posed.End();
        return posed.Version;
    }
}
