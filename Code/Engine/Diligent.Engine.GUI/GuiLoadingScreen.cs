using Diligent.GUI;

namespace Diligent.Engine.GUI;

/// The loading screen a game shows while its first scene loads when it authors none (its
/// GuiLoadingDocumentId is unset), on the GUI: the engine logo (the SVG text; left out when empty
/// or unreadable) over a progress bar and "Loading", centred on a dark screen. Progress is the bar
/// the player drives (0 to 1), in Root.
public struct GuiLoadingScreen
{
    /// The aspect (width over height) of the engine logo with its wordmark.
    public const float EngineLogoAspect = 885.0f / 200.0f;

    public Node? Root;

    public ProgressBar? Progress;

    public static GuiLoadingScreen Build(string logoSvg)
    {
        GuiLoadingScreen screen = new GuiLoadingScreen();

        // The screen: dark, its column in the middle (the overlay layer stacks it over the window).
        UIWidget root = new UIWidget
        {
            Id = "loading-screen",
        };
        root.SetInlineStyle("background-color", "#0a0a0c");
        root.EditLayoutStyle(s =>
        {
            s.Direction = FlexDirection.Column;
            s.JustifyContent = Justify.Center;
            s.AlignItems = Align.Center;
            s.RowGap = 14.0f;
        });
        screen.Root = root;
        if (!string.IsNullOrEmpty(logoSvg))
        {
            SvgDrawable? logo = SvgDrawable.FromText(logoSvg);
            if (logo != null)
            {
                const float LogoHeight = 72.0f;
                Diligent.GUI.Image image = new Diligent.GUI.Image
                {
                    Id = "logo",
                };
                image.SetDrawable(logo);
                image.EditLayoutStyle(s =>
                {
                    s.Width = LayoutLength.Px(LogoHeight * EngineLogoAspect);
                    s.Height = LayoutLength.Px(LogoHeight);

                    // The logo stands clear of the bar.
                    s.Margin.Bottom = 22.0f;
                });
                root.AddChild(image);
            }
        }

        ProgressBar bar = new ProgressBar
        {
            Id = "progress",
        };
        bar.EditLayoutStyle(s =>
        {
            s.Width = LayoutLength.Px(320.0f);
            s.Height = LayoutLength.Px(6.0f);
        });
        root.AddChild(bar);
        screen.Progress = bar;
        Label status = new Label
        {
            Id = "status",
            Text = "Loading",
        };
        status.SetInlineStyle("font-size", "13px");
        status.SetInlineStyle("color", "#9aa3b2");
        root.AddChild(status);
        return screen;
    }
}
