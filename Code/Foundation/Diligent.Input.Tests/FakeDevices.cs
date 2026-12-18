using System.Collections.Generic;
using Diligent.Core;
using Diligent.Shell;

namespace Diligent.Input.Tests;

/// Every synthetic device behind one provider.
internal sealed class FakeDevices : IInputSourceProvider
{
    public FakeKeyboard FakeKeyboard { get; } = new FakeKeyboard();

    public FakeMouse FakeMouse { get; } = new FakeMouse();

    public FakeTouch FakeTouch { get; } = new FakeTouch();

    public List<FakeGamepad> Pads { get; } = [];

    public IKeyboard? Keyboard => FakeKeyboard;

    public IMouse? Mouse => FakeMouse;

    public ITouch? Touch => FakeTouch;

    public int GamepadCount => Pads.Count;

    public IGamepad? GetGamepad(int index) =>
        ((index >= 0) && (index < Pads.Count)) ? Pads[index] : null;

    public Float2 PointerArea { get; set; }

    /// Adds a pad reporting the index it sits at, which is what a device filtered binding matches
    /// against.
    public FakeGamepad AddPad()
    {
        FakeGamepad pad = new FakeGamepad();
        pad.Index = Pads.Count;
        Pads.Add(pad);
        return pad;
    }
}
