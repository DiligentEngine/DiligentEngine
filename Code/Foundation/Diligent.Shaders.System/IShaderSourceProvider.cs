namespace Diligent.Shaders;

using global::System.Collections.Generic;
using global::System.Text;

/// The PULL seam for shader source.
///
/// Instead of every pass pushing strings in, the shader system asks a provider when it
/// misses. In development that is files under the shader root, so an edit hot reloads with no
/// rebuild; in a shipped build it is a cooked pack. An explicit RegisterSource still wins, so
/// a module with a bespoke inline shader keeps working unchanged.
public interface IShaderSourceProvider
{
    /// The HLSL for a name and stage, and the entry point that stage's function is called in
    /// it; false when this provider has no such shader.
    bool FetchSource(string name, ShaderStage stage, StringBuilder outSource,
        StringBuilder outEntryPoint);

    /// Every shader name this can serve, for tooling.
    void CollectShaderNames(List<string> outNames);

    /// Every shared include (.hlsli) this serves, as an include names it ("wind.hlsli",
    /// "surface/forward.hlsli"). The shader system reads them through its include resolver
    /// for the effect blocks they declare.
    void CollectIncludeNames(List<string> outNames);

    /// Appends the names whose source changed since the last poll, returning whether any did.
    /// A changed include is appended too, by its file name (ending in ".hlsli"), so shaders
    /// from elsewhere that include it are rebuilt as well.
    ///
    /// Called once per frame, so an implementation THROTTLES rather than sweeping every time:
    /// the caller has no way to know how expensive the check is.
    bool PollChanges(List<string> outChangedNames);
}
