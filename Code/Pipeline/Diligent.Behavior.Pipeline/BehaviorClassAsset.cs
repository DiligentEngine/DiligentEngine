using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Pipeline.Core;

namespace Diligent.Behavior.Pipeline;

/// A behaviour class, as a project authors it: which class in the game's own assembly, and which
/// project builds it.
///
/// THE NAME THE EDITING TOOLS ALREADY USE. behavior_add's own text names a BehaviorClassAsset and
/// refuses every class because nothing produced one; this is that type, and the cook beside it is
/// what makes the refusal stop.
///
/// ONE ASSET PER CLASS, not one per project, because that is what everything downstream addresses:
/// an entity's behaviour slot holds the guid of a class, the inspector's rows read that class, and
/// the export's scan walks the classes a scene uses. A project-wide asset would make every
/// behaviour reference the same guid and nothing could tell them apart.
[DisplayName("Behavior Class")]
[Serialized(1)]
public sealed partial class BehaviorClassAsset : Asset
{
    /// The class, by the name the game registers it under: "Turret". The describer reports both
    /// the short name and the full one, and this is the short one, since that is what an author
    /// types and what a registration uses.
    public string ClassName = string.Empty;

    /// The game project that builds it, relative to the project's own folder:
    /// "Code/Game.csproj". Empty means the project's single behaviour project, which is the
    /// ordinary case and what a creator fills in.
    public string ProjectPath = string.Empty;

    /// The file the class was declared in, "Turret.cs", for a message to name. NOT SourceName,
    /// which the Asset base already answers with this asset's own file: the two are different
    /// files and sharing a name would hide one behind the other.
    public string DeclaredIn = string.Empty;
}
