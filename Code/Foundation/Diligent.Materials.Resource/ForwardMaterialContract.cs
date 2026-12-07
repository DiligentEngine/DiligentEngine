using System;

namespace Diligent.Materials.Resource;

/// What a source targeting the built in forward shader has to declare.
///
/// The forward pass reads a fixed uniform block. A source missing part of it produces a
/// SHORT buffer, and the shader then reads past the end of it, which is a class of bug that
/// shows up as noise in whichever field happens to follow.
///
/// A stale source is REFUSED rather than upgraded in memory. Upgrading would need this
/// layer to know the offsets the shader expects, which is exactly the coupling the data
/// driven model exists to avoid; and a source that silently gains properties on load is a
/// source that never gets re-cooked. (A stored colour's TYPE is brought in line on read,
/// MaterialSource.AdoptTemplateColorTypes: no property, offset or size changes.)
public static class ForwardMaterialContract
{
    public const string ShaderName = "forward";

    /// The properties added after the first version of the forward block. A source
    /// declaring the earlier set predates them.
    public static readonly string[] RequiredProperties =
        ["EmissiveColor", "OcclusionStrength", "NormalScale", "AlphaCutoff"];

    /// True when the source is usable, with the first missing property in
    /// <paramref name="missing"/>. Anything not targeting the forward shader passes
    /// unexamined: a custom shader declares its own block and this knows nothing about it.
    ///
    /// The Beef filled an optional string the caller owned; the name comes back as an `out`.
    public static bool IsComplete(MaterialSource source, out string missing)
    {
        ArgumentNullException.ThrowIfNull(source);

        missing = string.Empty;
        if (!string.Equals(source.ShaderName, ShaderName, StringComparison.Ordinal))
        {
            return true;
        }

        foreach (string required in RequiredProperties)
        {
            bool present = false;
            foreach (string declared in source.PropertyNames)
            {
                if (string.Equals(declared, required, StringComparison.Ordinal))
                {
                    present = true;
                    break;
                }
            }

            if (!present)
            {
                missing = required;
                return false;
            }
        }

        return true;
    }
}
