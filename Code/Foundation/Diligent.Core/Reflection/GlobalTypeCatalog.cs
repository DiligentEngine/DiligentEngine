namespace Diligent.Core.Reflection;

/// The process wide catalog, which is what everything defaults to.
///
/// A global because the ordinary case is one surface for the whole program, populated at startup
/// by each module registering what it declares, exactly as GlobalSerializableRegistry is. The
/// injectable parameter beside it is for the cases that are not ordinary.
public static class GlobalTypeCatalog
{
    public static TypeCatalog Current { get; } = new TypeCatalog();
}
