using static Diligent.Core.Math;

namespace Diligent.Engine.Render.Tests;

/// The float comparison every case in this suite uses, which the Beef declared as a private
/// static in each of its test classes.
internal static class Near
{
    public static bool IsNear(float a, float b) => Abs(a - b) < 1e-3f;

    public static bool IsNear(float a, float b, float tolerance) => Abs(a - b) < tolerance;
}
