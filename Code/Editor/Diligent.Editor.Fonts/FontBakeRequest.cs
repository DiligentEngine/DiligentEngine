namespace Diligent.Editor.Fonts;

/// What a preview bake needs, captured on the UI thread so the worker touches no page state: the
/// source path and the bake parameters, tagged with the generation that asked.
public sealed class FontBakeRequest
{
    public bool Valid;
    public string Path = string.Empty;
    public bool DistanceField;
    public float Size;

    /// Distance field only: the field's spread in texels.
    public float DistanceFieldRange = 4.0f;

    public int FirstCodepoint;
    public int LastCodepoint;
    public uint AtlasWidth;
    public uint AtlasHeight;
    public ulong Generation;
}
