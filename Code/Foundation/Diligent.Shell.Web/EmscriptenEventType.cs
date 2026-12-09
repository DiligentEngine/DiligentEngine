namespace Diligent.Shell.Web;

/// The eventType every HTML5 callback is handed as its first argument, so one callback can serve
/// both halves of a pair. Values are html5.h's EMSCRIPTEN_EVENT_* and are not contiguous: only
/// the ones this shell listens for are named.
internal static class EmscriptenEventType
{
    public const int KeyDown = 2;
    public const int KeyUp = 3;
    public const int MouseDown = 5;
    public const int MouseUp = 6;
    public const int MouseMove = 8;
    public const int Wheel = 9;
    public const int Blur = 12;
    public const int Focus = 13;
    public const int TouchStart = 22;
    public const int TouchEnd = 23;
    public const int TouchMove = 24;
    public const int TouchCancel = 25;
}
