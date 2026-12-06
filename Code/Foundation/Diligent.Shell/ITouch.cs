namespace Diligent.Shell;

public interface ITouch
{
    int TouchCount { get; }

    bool GetTouchPoint(int index, out TouchPoint point);

    bool HasTouch { get; }
}
