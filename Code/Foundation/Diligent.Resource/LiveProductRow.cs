namespace Diligent.Resource;

/// What the cache is holding, for one product type.
///
/// The instrumentation an eviction policy has to be designed against: measure what is resident
/// before deciding what to throw away. Unreferenced is the interesting column, because those are
/// the products nothing outside the cache is using.
public struct LiveProductRow
{
    /// Zero for handles whose product type never resolved.
    public ulong ProductTypeId;

    /// A product is present.
    public int Live;

    /// A decode is in flight.
    public int Pending;

    /// Failed or empty, and still cached.
    public int Failed;

    /// Live AND watched by nothing but the cache: exactly what a purge would release.
    ///
    /// Counted from the handle's HOLD count, which is what the Beef read off its weak reference
    /// count: a proxy that is stored says so, and the cache itself is not counted.
    public int Unreferenced;
}
