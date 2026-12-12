using System;
using Diligent.Editor.Preview;
using Diligent.Graphics;
using Diligent.GUI;

namespace Diligent.Editor.App;

// The preview half of a preview page's markup (Data/Editor/PreviewPage.xml), bound: the preview in
// `preview-stage`, Frame (`preview-frame`, and F over the preview), the preview's own choices after
// `preview-own`, and what shows when there is nothing to preview (`preview-empty`, its words
// `preview-empty-title` and `preview-empty-text`). The page fills the preview's scene and frames
// what it shows.
public sealed class PreviewPane
{
    // The markup's: the tree holds them.
    private readonly Node? m_stage;
    private readonly Node? m_empty;
    private readonly Label? m_emptyTitle;
    private readonly Label? m_emptyText;
    private readonly Node? m_own;

    private int m_controls;

    /// The pane over `root`'s parts, its preview's scene named `sceneName`; `root` and `services`
    /// are borrowed.
    public PreviewPane(Node root, AssetPageServices services, string sceneName)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(services);
        if (services.Host != null)
        {
            Viewport = new PreviewViewport(services.Host, services.Gui, sceneName);
        }

        m_stage = root.FindElement("preview-stage");
        m_empty = root.FindElement("preview-empty");
        m_emptyTitle = root.FindElement("preview-empty-title") as Label;
        m_emptyText = root.FindElement("preview-empty-text") as Label;
        m_own = root.FindElement("preview-own");
        if ((m_stage != null) && (Viewport != null))
        {
            m_stage.AddChild(Viewport.View);
        }

        if (root.FindElement("preview-frame") is ButtonBase frame)
        {
            frame.SetOnClick(() => OnFrame?.Invoke());
        }

        ShowEmpty(string.Empty, string.Empty);
    }

    /// Told when Frame is clicked or F pressed over the preview: the page frames what it shows.
    public System.Action? OnFrame { get; set; }

    /// The preview (null without a host).
    public PreviewViewport? Viewport { get; }

    public bool Showing { get; private set; }

    /// The preview shown (its stage), the empty state hidden.
    public void Show()
    {
        Showing = true;
        if (m_stage != null)
        {
            m_stage.Displayed = Viewport != null;
        }

        if (m_empty != null)
        {
            m_empty.Displayed = Viewport == null;
        }
    }

    /// Nothing to preview: `title` and `why` in its place (empty: the markup's words).
    public void ShowEmpty(string title, string why)
    {
        Showing = false;
        if (m_stage != null)
        {
            m_stage.Displayed = false;
        }

        if (m_empty != null)
        {
            m_empty.Displayed = true;
        }

        if ((m_emptyTitle != null) && (title.Length > 0))
        {
            m_emptyTitle.Text = title;
        }

        if ((m_emptyText != null) && (why.Length > 0))
        {
            m_emptyText.Text = why;
        }
    }

    /// Puts `control` among the preview's own choices, after those placed before it.
    public void AddControl(Node control)
    {
        Node? bar = m_own?.Parent;
        if (bar == null)
        {
            return;
        }

        _ = bar.AddChildAt(control, bar.GetChildIndex(m_own) + 1 + m_controls);
        m_controls++;
    }

    /// Once a frame, from the page's OnUpdate: the camera, and F.
    public void Update(float dt)
    {
        if ((Viewport != null) && Viewport.Update(dt))
        {
            OnFrame?.Invoke();
        }
    }

    /// From the page's OnRenderWindow.
    public void Render(ref FrameContext frame)
    {
        if ((Viewport != null) && Showing)
        {
            Viewport.RenderFrame(ref frame);
        }
    }

    /// From the page's OnClose: the preview's scene goes while the device lives.
    public void Close() => Viewport?.Shutdown();
}
