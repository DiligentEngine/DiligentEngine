namespace Diligent.Shaders;

using global::System.Collections.Generic;
using global::System.Globalization;

/// What a corpus cook did, and everything that went wrong.
///
/// Errors accumulate rather than stopping the cook, so one broken shader does not hide the
/// rest. Success means the list is empty; a partially filled pack is left behind either way
/// and the caller decides whether to ship it, which a shipped build should not.
public sealed class ShaderCookReport
{
    public bool Success { get; set; }

    /// Stage files processed.
    public int FilesCooked { get; set; }

    /// Variant and format pairs emitted.
    public int VariantsCooked { get; set; }

    /// Lint and compile diagnostics, one line each.
    public List<string> Errors { get; } = [];

    public void AddError(string file, string message) =>
        Errors.Add(string.Create(CultureInfo.InvariantCulture, $"{file}: {message}"));
}
