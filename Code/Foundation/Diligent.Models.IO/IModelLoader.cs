using System;

namespace Diligent.Models.IO;

/// A loader for one model file format.
///
/// Format specific loaders register themselves and the registry dispatches by extension,
/// so a caller loads a model without naming a format and adding a format touches nothing
/// that already exists.
///
/// The Beef declared a `ModelData` alias here, because inside its `Sedulous.Model.IO` the bare
/// name `Model` resolved to the enclosing namespace rather than to the type. Decision 19's
/// rename retires that segment, so the type is named `Model` throughout, as it is everywhere
/// else; the parameter is named for what it is, which is where the model is loaded INTO.
public interface IModelLoader
{
    /// Whether this loader handles an extension, WITH its dot, such as ".gltf".
    ///
    /// The Beef wrote `@extension` because `extension` is one of its keywords; C# has no such
    /// reservation here.
    bool SupportsExtension(ReadOnlySpan<char> extension);

    /// Loads into the model, replacing what it holds.
    ModelLoadResult Load(string path, Model model);
}
