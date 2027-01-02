namespace Diligent.RHI.Null;

using Diligent.RHI;

/// Bringing the null backend up.
public static class NullRhi
{
    /// A backend for headless work: tests, tooling, and CI boxes with no GPU.
    ///
    /// The CALLER owns what comes back. Destroy tears down what the backend holds, matching the
    /// other backends; in C# the object itself goes when nothing references it.
    public static IBackend CreateBackend() => new NullBackend();
}
