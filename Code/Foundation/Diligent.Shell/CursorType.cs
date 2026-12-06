namespace Diligent.Shell;

/// A cursor shape, requested by whatever is under the pointer.
public enum CursorType : uint
{
    Default,
    Text,
    Wait,
    Crosshair,
    Progress,
    ResizeNWSE,
    ResizeNESW,
    ResizeEW,
    ResizeNS,
    ResizeNW,
    ResizeN,
    ResizeNE,
    ResizeE,
    ResizeSE,
    ResizeS,
    ResizeSW,
    ResizeW,
    Move,
    NotAllowed,
    Pointer,
    Count,
}
