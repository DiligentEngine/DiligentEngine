namespace Diligent.Shell.SDL3;

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using global::SDL3;

/// The devices, the frame's event stream, and which window has the pointer and the focus.
public sealed unsafe class SDL3InputManager : IInputManager
{
    private readonly SDL3Keyboard m_keyboard = new SDL3Keyboard();
    private readonly SDL3Mouse m_mouse = new SDL3Mouse();
    private readonly SDL3Touch m_touch = new SDL3Touch();

    /// A slot may be null: a pad keeps its number while the others are unplugged.
    private readonly List<SDL3Gamepad?> m_gamepads = [];

    private readonly List<InputEvent> m_events = [];
    private uint m_hoverWindow;
    private uint m_focusWindow;

    public IKeyboard Keyboard => m_keyboard;

    public IMouse Mouse => m_mouse;

    public ITouch Touch => m_touch;

    public int GamepadCount => m_gamepads.Count;

    public IGamepad? GetGamepad(int index)
    {
        if ((index < 0) || (index >= m_gamepads.Count))
        {
            return null;
        }

        return m_gamepads[index];
    }

    /// The Beef handed back a span over its own list storage. A `List` cannot do that
    /// safely across an Add, so the span is over an array taken from it.
    public ReadOnlySpan<InputEvent> Events => m_events.ToArray();

    public uint HoverWindow => m_hoverWindow;

    public uint FocusedWindow => m_focusWindow;

    /// Starts a frame: the previous state is copied and the event stream emptied, so
    /// everything the pump then delivers belongs to this frame.
    public void Update()
    {
        m_events.Clear();
        m_keyboard.BeginFrame();
        m_mouse.BeginFrame();
        foreach (SDL3Gamepad? pad in m_gamepads)
        {
            pad?.BeginFrame();
        }
    }

    /// Closes every SDL owned device. Called BEFORE SDL_Quit, and idempotent so a second
    /// call does nothing.
    public void ReleaseDevices()
    {
        foreach (SDL3Gamepad? pad in m_gamepads)
        {
            pad?.Close();
        }

        m_gamepads.Clear();
        m_mouse.ReleaseCursors();
    }

    public SDL3Keyboard KeyboardDevice => m_keyboard;

    public SDL3Mouse MouseDevice => m_mouse;

    public SDL3Touch TouchDevice => m_touch;

    public void SetWindow(SDL_Window window) => m_mouse.SetWindow(window);

    public void EmitEvent(InputEvent e) => m_events.Add(e);

    public void SetHoverWindow(uint id) => m_hoverWindow = id;

    public void SetFocusWindow(uint id) => m_focusWindow = id;

    /// Opens a pad SDL just reported, in the first free slot: a pad keeps its number while
    /// it is connected, and one that comes back after another left takes the place that one
    /// left. Its INDEX is its slot, which is what a caller iterates, and is not SDL's
    /// instance id.
    public void AddGamepad(uint instanceId)
    {
        if (FindGamepadById(instanceId) != null)
        {
            return;
        }

        SDL_Gamepad handle = SDL.SDL_OpenGamepad(instanceId);
        if (handle.IsNull)
        {
            return;
        }

        string name = Marshal.PtrToStringUTF8((IntPtr)SDL.SDL_GetGamepadName(handle))
            ?? "Gamepad";
        int slot = 0;
        while ((slot < m_gamepads.Count) && (m_gamepads[slot] != null))
        {
            slot++;
        }

        SDL3Gamepad pad = new SDL3Gamepad(handle, instanceId, slot,
            (name.Length > 0) ? name : "Gamepad");
        if (slot == m_gamepads.Count)
        {
            m_gamepads.Add(pad);
        }
        else
        {
            m_gamepads[slot] = pad;
        }
    }

    /// Removes a pad, emptying its slot: the others keep their numbers, so player 2's pad
    /// stays player 2's when player 1's is unplugged (bindings and events name a pad by
    /// number). A caller iterating zero to GamepadCount meets the holes as null pads;
    /// trailing ones drop.
    public void RemoveGamepad(uint instanceId)
    {
        for (int i = m_gamepads.Count - 1; i >= 0; i--)
        {
            SDL3Gamepad? pad = m_gamepads[i];
            if ((pad != null) && (pad.Id == instanceId))
            {
                pad.Disconnect();
                pad.Close();
                m_gamepads[i] = null;
            }
        }

        while ((m_gamepads.Count > 0) && (m_gamepads[^1] == null))
        {
            m_gamepads.RemoveAt(m_gamepads.Count - 1);
        }
    }

    public SDL3Gamepad? FindGamepadById(uint instanceId)
    {
        foreach (SDL3Gamepad? pad in m_gamepads)
        {
            if ((pad != null) && (pad.Id == instanceId))
            {
                return pad;
            }
        }

        return null;
    }
}
