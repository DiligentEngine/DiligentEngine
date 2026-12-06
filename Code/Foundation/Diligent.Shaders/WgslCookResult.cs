namespace Diligent.Shaders;

/// What a WGSL translation produced.
public sealed class WgslCookResult
{
    public bool Success { get; set; }

    public WgslCookStage FailedStage { get; set; } = WgslCookStage.Ok;

    /// The translated WGSL, on success.
    public string Wgsl { get; set; } = string.Empty;

    /// The tool's own diagnostic, on failure, so a shader that a browser would reject
    /// arrives with the reason rather than as a bare refusal.
    public string Error { get; set; } = string.Empty;
}
