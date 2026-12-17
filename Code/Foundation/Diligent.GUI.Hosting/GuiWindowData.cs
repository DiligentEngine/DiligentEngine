using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Graphics;
using Diligent.RenderGraph;
using Diligent.RHI;
using Diligent.VG;
using Diligent.VG.Renderer;

namespace Diligent.GUI;

/// One window's GUI, the payload GuiHost stashes on its RenderWindow.
///
/// WHO FREES IT: the Beef's RenderWindow owned the payload and deleted it after the GPU was done
/// with it. Here the window disposes a payload that is IDisposable, which this is, so the canvas,
/// the renderer and the pass targets still go with the window and in that order.
public sealed class GuiWindowData : IRenderWindowData, IDisposable
{
    /// The first is the window's root.
    private readonly List<Pane> m_panes = [];

    private readonly List<RetiredTargets> m_retired = [];

    private bool m_disposed;

    public IReadOnlyList<Pane> Panes => m_panes;

    public List<RetiredTargets> Retired => m_retired;

    public VGContext? Canvas { get; set; }

    public VGRenderer Renderer { get; } = new VGRenderer();

    /// Null: a plain single-sampled pass.
    public VGPassTargets? Targets { get; set; }

    /// Its renderer draws the multisampled pass (its targets were made), never the plain one.
    public bool Multisampled { get; set; }

    /// Blends encoded values, through the backbuffer's UNORM view.
    public bool Encoded { get; set; }

    public TextureFormat DrawFormat { get; set; } = TextureFormat.Undefined;

    /// Update's verdict: the panes draw this frame, else the last batch is encoded.
    public bool NeedsFrame { get; set; } = true;

    /// The window's UI on the GPU (its layers and its pass) as the profiler's `gui.window`: one a
    /// window, since a timer measures one pass a frame.
    public GpuPassTimer GpuTimer { get; } = new GpuPassTimer("gui.window");

    /// The frame size its sizes were last logged at.
    public uint LoggedWidth { get; set; }

    public uint LoggedHeight { get; set; }

    public SceneRoot? Root => (m_panes.Count == 0) ? null : m_panes[0].Root;

    internal List<Pane> PaneList => m_panes;

    public void Dispose()
    {
        if (m_disposed)
        {
            return;
        }

        m_disposed = true;
        GpuTimer.Dispose();
        Renderer.Dispose();
        Targets?.Dispose();
        Targets = null;
        foreach (RetiredTargets retired in m_retired)
        {
            retired.Targets.Dispose();
        }

        m_retired.Clear();
    }

    /// A root over a region of the window (empty: all of it), with its own input. It owns its
    /// surface and bridge; WHERE THE BEEF HELD A REFERENCE to its root, this holds the root
    /// itself.
    public sealed class Pane
    {
        public SceneRoot? Root { get; set; }

        public Rectangle Region { get; set; }

        /// Another GUI's; null: the host's. Borrowed.
        public StyleManager? Styles { get; set; }

        public Diligent.Shell.InputSurface? Surface { get; set; }

        public GuiInputBridge? Bridge { get; set; }
    }

    /// Targets a resize replaced, kept until the frames in flight that drew into them are done.
    public sealed class RetiredTargets
    {
        /// Takes `targets`.
        public RetiredTargets(VGPassTargets targets, uint framesLeft)
        {
            Targets = targets;
            FramesLeft = framesLeft;
        }

        public VGPassTargets Targets { get; }

        public uint FramesLeft { get; set; }
    }
}
