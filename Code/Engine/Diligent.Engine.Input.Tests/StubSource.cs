using Diligent.Input;
using Diligent.Core;
using Diligent.Shell;

namespace Diligent.Engine.Input.Tests;

/// A source that reports nothing, standing in for one viewport's gated facades.
///
/// The cases below compare source IDENTITY and never read a device, so the whole fake is the
/// interface's defaults. Input.Tests has a fuller one, but reaching across two test projects for it
/// would cost more than this.
public sealed class StubSource : IInputSourceProvider
{
    public IKeyboard? Keyboard => null;

    public IMouse? Mouse => null;

    public int GamepadCount => 0;

    public IGamepad? GetGamepad(int index) => null;

    public Float2 PointerArea => new Float2(0.0f, 0.0f);
}
