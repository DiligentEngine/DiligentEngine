using Diligent.Core.Reflection;

namespace Diligent.Mcp.Reflection.Tests.Alpha;

/// A reflected fixture with data members, methods and a base, so type_info has something real to
/// describe.
///
/// The Beef's fixture said reflection "is opt-in per type, which is why the attribute is here and
/// not a workspace setting: a test that relies on a global switch passes for the wrong reason."
/// That is still exactly why: .NET would reflect this type without being asked, and a test that
/// leaned on that would pass under CoreCLR and tell us nothing about the player.
[Reflect]
public class Widget
{
    public int Width;
    public int Height;

    /// Reaches the catalog on its own, by carrying the attribute. The Beef needed this field to
    /// reify Mode, because AlwaysInclude was not allowed on an enum and the enum had to be
    /// referenced from an included type to exist at runtime at all. A generated description needs
    /// no such trick.
    public Mode State;

    public int Area() => Width * Height;

    public void Resize(int width, int height)
    {
        Width = width;
        Height = height;
    }
}

/// Derives from Widget, so type_info has a base to report.
[Reflect]
public sealed class Gadget : Widget
{
    public bool Enabled;
}

/// An enum with explicit values, so type_info has a value list to report.
[Reflect]
public enum Mode
{
    Off = 0,
    Idle = 3,
    Running = 7,
}
