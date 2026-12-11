using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.VFS;

namespace Diligent.Pipeline.Core;

/// What a builder cooks against: where its source bytes come from, where its product goes, and
/// what it may read on the way.
///
/// Everything here is BORROWED and lives as long as the cook. The driver or the editor's cook
/// service owns all of it.
public sealed class AssetBuildContext
{
    /// The mount the asset's file name, and any extra file it declares, resolve against. FILE
    /// ACCESS GOES THROUGH HERE, never a raw path, so a cook running under a pak or a remote mount
    /// behaves the same as one running on a working tree.
    public IFileSystem? Sources;

    /// The SOURCE instance being cooked, which is where an embedded data stream lives.
    public Instance? Source;

    /// Where the cooked resource is written.
    public Instance? Output;

    /// The COOKED products view, for resolving a reference another product already provides.
    public IContentDatabase? Database;

    /// The SOURCE database, holding asset envelopes and their raw sidecars.
    ///
    /// Distinct from Database on purpose: at cook time that one is the cooked view, so a builder
    /// needing another asset's SOURCE form, its envelope's file name or its embedded pixels, has
    /// to come through here. Casting a cooked product back to its authoring envelope does not
    /// work, which is the lesson the terrain palette cook paid for.
    public IContentDatabase? SourceDatabase;

    /// How to make a serializer, for a builder that has to round trip data through one.
    ///
    /// Neither language has a copy constructor for a polymorphic graph, so a faithful clone goes
    /// out through a serializer and back, and the factory is the driver's to choose.
    public SerializerFactory? Serializers;

    /// The target being produced for, which a variant builder reads its encoder profile from.
    public CookTarget Target = CookTarget.Host;

    /// The cook's job system, or null when the caller has none: a builder with work that splits, a
    /// texture's block rows, fans it out over this rather than standing up its own. BORROWED, and
    /// outlives the build.
    public JobSystem? Jobs;
}
