using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;

namespace Diligent.Shell.Null;

/// A fully working window manager with no operating system behind it.
///
/// Headless does not mean inert: creation, destruction, the deferred flush and main window
/// tracking all behave exactly as a real backend must, which is what lets multi window logic be
/// tested without a display.
public sealed class NullWindowManager : IWindowManager
{
    private readonly List<NullWindow> m_live = [];
    private readonly List<IWindow> m_asInterface = [];
    private readonly List<uint> m_pendingDestroy = [];

    /// Empty unless a test posts some: there is no OS to raise events.
    private readonly List<WindowEvent> m_events = [];

    /// Empty unless a test gives some: headless, there is nothing to place a window on.
    private readonly List<Screen> m_screens = [];

    private WindowCapabilities m_capabilities = new WindowCapabilities(true, true);

    private uint m_nextId = 1;
    private uint m_mainWindowId;

    public NullWindowManager(WindowSettings main) => _ = CreateWindow(main);

    public ReadOnlySpan<IWindow> Windows => CollectionsMarshal.AsSpan(m_asInterface);

    /// Tracked by id, so destroying the main window never promotes another into its place.
    public IWindow? MainWindow => GetWindow(m_mainWindowId);

    public ReadOnlySpan<WindowEvent> Events =>
        CollectionsMarshal.AsSpan(m_events);

    public ReadOnlySpan<Screen> Screens =>
        CollectionsMarshal.AsSpan(m_screens);

    /// Headless windows record where they are put, as many as are made.
    public WindowCapabilities Capabilities => m_capabilities;

    public Result<IWindow> CreateWindow(WindowSettings settings)
    {
        uint id = m_nextId++;
        NullWindow window = new NullWindow(id, settings);
        m_live.Add(window);
        m_asInterface.Add(window);

        if (m_mainWindowId == 0)
        {
            m_mainWindowId = id;
        }

        return Result<IWindow>.Ok(window);
    }

    public void DestroyWindow(IWindow window)
    {
        // Only what this manager owns, and matched by IDENTITY rather than id: a window from
        // another manager can carry the same id, and acting on it would corrupt the bookkeeping of
        // both.
        if (!Owns(window))
        {
            return;
        }

        window.Close();
        m_pendingDestroy.Add(window.Id);
    }

    public IWindow? GetWindow(uint id)
    {
        foreach (NullWindow window in m_live)
        {
            if (window.Id == id)
            {
                return window;
            }
        }

        return null;
    }

    /// A window event, as a pump would bring it (a test's: kept until ClearEvents).
    public void PostEvent(WindowEvent windowEvent) => m_events.Add(windowEvent);

    public void ClearEvents() => m_events.Clear();

    /// What it says its windows can do (a test's: one that plays a system that places none).
    public void SetCapabilities(WindowCapabilities capabilities) => m_capabilities = capabilities;

    /// The screens it reports (a test's).
    ///
    /// The Beef copied each name, because a Screen borrowed a String the caller could mutate
    /// afterwards. A C# string is immutable, so the struct copy already holds a name nothing can
    /// change behind it.
    public void SetScreens(ReadOnlySpan<Screen> screens)
    {
        m_screens.Clear();
        foreach (Screen screen in screens)
        {
            m_screens.Add(screen);
        }
    }

    public void FlushDestroyed()
    {
        foreach (uint id in m_pendingDestroy)
        {
            for (int i = 0; i < m_live.Count; i++)
            {
                if (m_live[i].Id == id)
                {
                    m_live.RemoveAt(i);
                    m_asInterface.RemoveAt(i);
                    break;
                }
            }
        }

        m_pendingDestroy.Clear();
    }

    private bool Owns(IWindow window)
    {
        if (window == null)
        {
            return false;
        }

        foreach (NullWindow live in m_live)
        {
            if (ReferenceEquals(live, window))
            {
                return true;
            }
        }

        return false;
    }
}
