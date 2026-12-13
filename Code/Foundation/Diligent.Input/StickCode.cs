using Diligent.Core.Reflection;

namespace Diligent.Input;

/// Which gamepad stick a binding reads.
///
/// The Beef carried [Reflect(.StaticFields)] so tools could name the cases, because Beef
/// reflection is opt in. C# reflection is not, so the attribute has nothing to ask for: what the
/// player needs is for the names to survive trimming, and that is the descriptor generator's job.
/// An input map stores the numbers, so the values are the Beef's.
/// REFLECTED so an agent can name its cases: an input map stores the number, and
/// `type_info` over the generated catalog is where a tool reads which case that is.
[Reflect]
public enum StickCode : uint
{
    Left = 0,
    Right = 1,
}
