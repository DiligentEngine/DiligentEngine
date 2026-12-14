namespace Diligent.Core;

/// Why an operation failed.
///
/// The enum names failures only. Success is the Ok case of <see cref="Result"/> rather than a
/// member here, which is the division Beef's Result&lt;void, ErrorCode&gt; made and the reason
/// there is no Success member to test against by mistake.
public enum ErrorCode
{
    Unknown,
    InvalidArgument,
    OutOfRange,
    OutOfMemory,
    NotFound,
    NotSupported,
    AlreadyExists,
    Internal,

    /// Told to stop through its cancellation token, and stopped.
    Cancelled,

    /// No longer matches what it serves (a swap chain its surface outgrew): make it again.
    OutOfDate,

    /// What it needs is not here (a plugin not loaded): not done, and no fault of its own.
    Unavailable,

    /// Where it would write is read-only (a plugin's content in a distribution): nothing written.
    ReadOnly,
}
