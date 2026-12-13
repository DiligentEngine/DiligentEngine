namespace Diligent.Samples.Sandbox;

/// Where this sandbox's content sits inside the repository's data.
///
/// Every one of these is OPTIONAL: a checkout without the models, images or environment maps
/// still runs, and simply shows the parts of the scene that need nothing.
public static class SandboxPaths
{
    public const string OutputDir = "Output/Sandbox";
    public const string ModelDir = "Samples/Models";
    public const string ImageDir = "Samples/Images";
    public const string EnvironmentDir = "Samples/Environment";

    /// The sky a new project starts with.
    public const string HdrSky =
        "Templates/kloofendal_48d_partly_cloudy_puresky/kloofendal_48d_partly_cloudy_puresky_1k.hdr";

    public const string CubemapFace = "Samples/Environment/cube_sky/px.png";
    public const string LogoImage = "logo.png";
}
