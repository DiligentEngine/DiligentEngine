using System;
using Diligent.Input;
using Diligent.Core;
using Diligent.Shell;
using Xunit;

namespace Diligent.Engine.Run.Tests;

/// A mouse that records the lock asked of it, and no other device.
public sealed class LockMouseSource : IInputSourceProvider
{
    public LockMouse Locking { get; } = new LockMouse();

    public IKeyboard? Keyboard => null;

    public IMouse? Mouse => Locking;

    public int GamepadCount => 0;

    public IGamepad? GetGamepad(int index) => null;

    public Float2 PointerArea => new Float2(0.0f, 0.0f);

    public sealed class LockMouse : IMouse
    {
        public bool Relative;

        public bool Visible = true;

        public float X => 0.0f;

        public float Y => 0.0f;

        public float GlobalX => 0.0f;

        public float GlobalY => 0.0f;

        public float DeltaX => 0.0f;

        public float DeltaY => 0.0f;

        public float ScrollX => 0.0f;

        public float ScrollY => 0.0f;

        public bool RelativeMode => Relative;

        public bool CursorVisible => Visible;

        public bool IsButtonDown(MouseButton button) => false;

        public bool IsButtonPressed(MouseButton button) => false;

        public bool IsButtonReleased(MouseButton button) => false;

        public ReadOnlySpan<MouseStep> Steps => ReadOnlySpan<MouseStep>.Empty;

        public void SetRelativeMode(bool enabled) => Relative = enabled;

        public void SetCursorVisible(bool visible) => Visible = visible;

        public void SetCursor(CursorType cursor)
        {
        }

        public void SetGlobalCapture(bool enabled)
        {
        }
    }
}

/// A run's end frees a pointer its game locked.
public sealed class PointerLockRunTests
{
    /// A run ends through its behaviour's stop (the player's and the editor's stop, and a restart),
    /// the path that stops its pads too.
    [Fact]
    public void ARunsEndFreesAPointerItsGameLocked()
    {
        using ApplicationRun instance = new ApplicationRun();
        LockMouseSource source = new LockMouseSource();
        instance.SetInputSource(source);

        // As a game's pointer lock asks it.
        instance.InputRuntime.SetPointerLock(true);
        instance.DriveInput(0.016f, 1.0f);
        Assert.True(source.Locking.Relative);
        Assert.False(source.Locking.Visible);

        instance.StopRunBehavior();
        Assert.False(source.Locking.Relative);
        Assert.True(source.Locking.Visible);
        Assert.True(!instance.InputRuntime.PointerLockApplied,
            "the next run starts unlocked");

        // A run that never locked leaves a pointer someone else holds alone (an editor
        // viewport's).
        source.Locking.Relative = true;
        instance.DriveInput(0.016f, 1.0f);
        instance.StopRunBehavior();
        Assert.True(source.Locking.Relative);
    }
}
