namespace Diligent.Shell;

/// One finger. The id follows a single contact from down to up, so a gesture can be tracked
/// across frames while other fingers come and go; a browser numbers its first finger 0, so 0 is a
/// real id.
///
/// X and Y are NORMALIZED over the space its source's mouse reports in (0 to 1 across the window,
/// or the content a surface fits): what the touch bindings' regions read. PointerX and PointerY
/// are the same place in that mouse's own coordinates: what a pointer consumer, the UI, reads, so
/// a finger lands where the cursor would.
public struct TouchPoint
{
    public ulong Id;
    public float X;
    public float Y;
    public float Pressure;
    public float PointerX;
    public float PointerY;

    /// The Beef's parameterless constructor existed to make Pressure 1, which `default` cannot
    /// do: a defaulted TouchPoint here has no pressure, and every producer sets it.
    public TouchPoint(ulong id, float x, float y, float pressure = 1.0f, float pointerX = 0.0f,
        float pointerY = 0.0f)
    {
        Id = id;
        X = x;
        Y = y;
        Pressure = pressure;
        PointerX = pointerX;
        PointerY = pointerY;
    }
}
