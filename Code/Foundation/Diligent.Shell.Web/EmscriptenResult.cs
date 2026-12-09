namespace Diligent.Shell.Web;

/// What every emscripten_* HTML5 entry point returns. Zero is success and the failures are
/// NEGATIVE, so a caller checks against Success rather than for non-zero.
public enum EmscriptenResult
{
    Success = 0,
    Deferred = 1,
    NotSupported = -1,
    FailedNotDeferred = -2,
    InvalidTarget = -3,
    UnknownTarget = -4,
    InvalidParam = -5,
    Failed = -6,
    NoData = -7,
    TimedOut = -8,
}
