namespace Diligent.Graphics;

/// The shared command line validation override.
///
/// `--gpu-validation` forces the API validation layer and the RHI's own wrapper ON,
/// `--no-gpu-validation` forces them OFF; neither leaves the caller's default standing. The last
/// flag given wins, and a longer argument that merely starts with one is not a match.
///
/// Every executable builds its GraphicsDeviceDesc through GraphicsDeviceDesc.FromArguments, which
/// runs its arguments through this, rather than assign EnableValidation itself, so one binary can
/// be measured and debugged without a rebuild.
public static class ValidationSelection
{
    public static bool FromArguments(string[]? args, bool fallback)
    {
        if (args == null)
        {
            return fallback;
        }

        bool enabled = fallback;
        foreach (string argument in args)
        {
            switch (argument)
            {
                case "--gpu-validation":
                    enabled = true;
                    break;
                case "--no-gpu-validation":
                    enabled = false;
                    break;
                default:
                    break;
            }
        }

        return enabled;
    }
}
