namespace Diligent.GUI;

public enum ToastSeverity : byte
{
    Info,
    Success,
    Warning,
    Error,
}

/// A button on a toast. Pressed, it closes the toast, runs its command (if it names one), calls
/// the post's callback with it, and sends `activate` with its id from its button (a script's). A
/// class: it owns its text; Set copies another.
public partial class ToastAction
{
}

public partial class ToastRequest
{
}

/// One toast (`toast`, with its severity's class): a card holding its parts, or bare. Its host
/// fills it.
public partial class ToastCard
{
}

public partial class ToastHost
{
    private partial class Incoming
    {
    }

    private partial class Waiting
    {
    }
}

/// What Toast.bf keeps out of the public surface.
internal static partial class ToastHostDetail
{
}
