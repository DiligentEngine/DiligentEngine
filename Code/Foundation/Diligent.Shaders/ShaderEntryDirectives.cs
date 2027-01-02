namespace Diligent.Shaders;

using global::System.Collections.Generic;

/// One "// entry:" line of a shader the RHI binds directly: the stage, and the function it
/// names. A ray tracing library's entry names none ("// entry: raygen"), and Entry is empty.
public sealed class ShaderEntryDirective
{
    public ShaderStage Stage { get; set; } = ShaderStage.Vertex;

    public string Entry { get; set; } = string.Empty;
}

/// What a shader the RHI binds directly (an RHI sample's, often several entry points in one
/// file) names in its own comments, one line each:
///
///     // entry: vertex VSMain
///     // entry: fragment PSMain
///     // model: 6_5
///
/// Read by ShaderPackCooker.ParseEntryDirectives; a source with no entry line names none.
public sealed class ShaderEntryDirectives
{
    public List<ShaderEntryDirective> Entries { get; } = [];

    /// The shader model the entries compile at: 6_0 when the source names none.
    public string ShaderModel { get; set; } = "6_0";
}
