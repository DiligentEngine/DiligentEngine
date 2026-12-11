using Diligent.GUI;

namespace Diligent.Profiling.GUI;

// Profiling.GUI: the profiler's views on the GUI: the frame strip, the counters, the timeline, the
// scope table and a scope's detail, each reading an IProfileSource through one focus, so they work
// on the live store and on a capture alike; and the in-game overlay.
//
// ProfileFocus.cs: what a page looks at, held once. ProfilerWidget.cs: what every view shares.
// FrameStrip.cs: the frames side by side (the strip, the counters' plots) on one frame axis.
// ProfileTimeline.cs: the frames chosen on one time axis, a lane per thread and the GPU's.
// ScopeTable.cs: the frames chosen's scopes as a call tree or a flat list. ScopeDetail.cs: the
// name chosen, apart: its callers, its children, its calls' spread. ProfilerOverlay.cs: the
// in-game overlay, one panel in a corner taking no pointer. ProfilerSheet.cs: the views' default
// sheet. Their reflection is their [GuiReflect] attributes: the elements markup places, their
// focus and axis given in code.
//
// The Beef's `static {}` blocks are the `ProfilerViews` static class here, as the port does
// throughout: the sheet and this registration are its members. It is not called `Profiling`,
// which is the namespace the store lives in.
public static partial class ProfilerViews
{
    private static bool s_profilerElementsRegistered;

    /// Registers the profiler's element types (ElementTypes.Register), once: a host calls it at
    /// start-up beside RegisterGuiElements.
    public static void RegisterProfilerElements()
    {
        if (s_profilerElementsRegistered)
        {
            return;
        }

        s_profilerElementsRegistered = true;
        ElementTypes.Register(FrameStrip.StaticGuiType);
        ElementTypes.Register(CounterPlot.StaticGuiType);
        ElementTypes.Register(ProfileTimeline.StaticGuiType);
        ElementTypes.Register(ScopeTable.StaticGuiType);
        ElementTypes.Register(ScopeDetail.StaticGuiType);
    }
}
