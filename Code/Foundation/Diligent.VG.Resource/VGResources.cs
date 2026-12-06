using Diligent.Core.Serialization;
using Diligent.Resource;

namespace Diligent.VG.Resource;

/// Registration for the vector graphics resource types.
///
/// Which factories a host wants stays the application's business, as everywhere else.
[SerializableRegistry]
public static partial class VGResources
{
    private static ResourceModule? s_module;

    /// This library's resource module: its type registration and the factory descriptions the
    /// engine composition creates from, built on first use so no static initialisation order
    /// matters.
    public static ResourceModule Module => s_module ??= new ResourceModule("vg",
        () => RegisterAll(),
        [ResourceFactoryDesc.ByDefault<VectorImage, VectorImageResource, VectorImageFactory>()]);
}
