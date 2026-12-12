namespace Diligent.Editor.Fonts;

/// One in flight preview bake: the outcome the worker fills, and whether the page that asked is
/// still there when the completion lands.
public sealed class FontBakeSlot
{
    public FontBakeRequest Request = new FontBakeRequest();
    public FontBakeOutcome Outcome = new FontBakeOutcome();
    public bool PageAlive = true;
}
