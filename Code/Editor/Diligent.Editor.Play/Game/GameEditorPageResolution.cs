using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.Engine.Project;
using Diligent.GUI;
using Diligent.VFS;
using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Editor.Play;

/// The Game tab's resolution choice, per project: a section of the project's editor store.
[Serialized(1)]
public sealed partial class GamePageSettings
{
    /// The chosen entry's key: "project", "export:&lt;preset&gt;", "preset:&lt;name&gt;" or
    /// "panel".
    public string ResolutionKey = string.Empty;

    /// The tab previews a phone held upright: its screen is a portrait phone's, and a game held to
    /// the other orientation is presented turned.
    [Appended]
    public bool PhonePreview;
}

/// The resolution the Game tab draws at (GameResolution.Collect says the choices), in the bar's
/// dropdown from the markup. A fixed choice is fitted into the panel by the project's render fit,
/// as the player fits it into its window, and turned when the game is held to the other
/// orientation. The phone toggle makes the tab's screen a phone held upright, letterboxed in the
/// panel. The quality dropdown plays the game at the previewed preset's level (else the project's
/// starting one) or at one of the project's levels, for the session.
public sealed partial class GameEditorPage
{
    /// Seconds between looks at whether the choices changed (a preset, the project's resolution):
    /// cheap, and a reopened dropdown is fresh within one.
    private const float ResolutionRefreshSeconds = 1.0f;

    private readonly List<GameResolutionChoice> m_resolutionChoices = [];

    /// The quality dropdown's entries and its choice, for the session (not saved).
    private readonly List<GameQualityChoice> m_qualityChoices = [];

    /// The content's: null with no markup (a test), the chosen key's entry then the choice.
    private ComboBox? m_resolutionCombo;

    /// What the choices were built from; rebuilt only when it changes.
    private string m_resolutionSignature = string.Empty;

    /// The chosen entry's key, kept across rebuilds and saved per project.
    private string m_resolutionKey = string.Empty;

    private float m_resolutionRefresh;

    /// Set while the items are replaced, so the rebuild's own selection is not a user's.
    private bool m_resolutionRebuilding;

    /// What the game draws at, fitted into the panel by m_renderFit; nought draws at the panel's
    /// size.
    private uint m_renderWidth;
    private uint m_renderHeight;
    private FitMode m_renderFit = FitMode.Letterbox;

    /// How the game is held (the chosen preset's, else the project's), and whether the tab previews
    /// a phone held upright.
    private ScreenOrientation m_orientation = ScreenOrientation.Any;
    private bool m_phonePreview;
    private ButtonBase? m_phoneToggle;

    private ComboBox? m_qualityCombo;
    private string m_qualityKey = GameResolution.PresetQualityKey;

    public string ResolutionKey => m_resolutionKey;

    public bool PhonePreview => m_phonePreview;

    public string QualityKey => m_qualityKey;

    public List<GameResolutionChoice> ResolutionChoices()
    {
        RefreshResolutionChoices(false);
        return m_resolutionChoices;
    }

    public bool SelectResolution(string key)
    {
        RefreshResolutionChoices(false);
        for (int i = 0; i < m_resolutionChoices.Count; i++)
        {
            if (m_resolutionChoices[i].Key != key)
            {
                continue;
            }

            m_resolutionKey = m_resolutionChoices[i].Key;

            // The dropdown shows it; its handler stays out.
            m_resolutionRebuilding = true;
            if (m_resolutionCombo != null)
            {
                m_resolutionCombo.SelectedIndex = i;
            }

            m_resolutionRebuilding = false;
            SaveResolutionKey();
            ApplyResolution();
            return true;
        }

        return false;
    }

    public void SelectPhonePreview(bool shown)
    {
        if (m_phoneToggle != null)
        {
            // Code's change: its handler stays out.
            m_phoneToggle.Checked = shown;
        }

        SetPhonePreview(shown);
        SaveResolutionKey();
    }

    public List<GameQualityChoice> QualityChoices()
    {
        RefreshQualityChoices();
        return m_qualityChoices;
    }

    public bool SelectQuality(string key)
    {
        RefreshQualityChoices();
        for (int i = 0; i < m_qualityChoices.Count; i++)
        {
            if (m_qualityChoices[i].Key != key)
            {
                continue;
            }

            m_qualityKey = m_qualityChoices[i].Key;
            m_resolutionRebuilding = true;
            if (m_qualityCombo != null)
            {
                m_qualityCombo.SelectedIndex = i;
            }

            m_resolutionRebuilding = false;
            return true;
        }

        return false;
    }

    /// The level the tab plays at: the dropdown's, else the previewed preset's (nil: the project's
    /// starting level).
    public Guid PlayedQualityLevel()
    {
        foreach (GameQualityChoice choice in m_qualityChoices)
        {
            if ((choice.Key == m_qualityKey) && (choice.LevelId != Guid.Empty))
            {
                // One of the project's levels, chosen for the session.
                return choice.LevelId;
            }
        }

        // The previewed preset's level, if it has one.
        int index = SelectedResolution();
        return ((index >= 0) && (index < m_resolutionChoices.Count))
            ? m_resolutionChoices[index].QualityLevelId
            : Guid.Empty;
    }

    private void BindResolution()
    {
        m_resolutionCombo = Find<ComboBox>("game-resolution");
        m_resolutionCombo?.SetOnSelectionChanged(index =>
        {
            if (m_resolutionRebuilding || (index < 0) || (index >= m_resolutionChoices.Count))
            {
                return;
            }

            m_resolutionKey = m_resolutionChoices[index].Key;
            SaveResolutionKey();
            ApplyResolution();
        });

        // A phone held upright: the game as a phone would show it, turned when it is held the other
        // way (mouse and touch map through the same turn).
        m_phoneToggle = Find<ButtonBase>("game-phone");
        m_phoneToggle?.SetOnToggled(on =>
        {
            SetPhonePreview(on);
            SaveResolutionKey();
        });

        LoadResolutionKey();
        if (m_phoneToggle != null)
        {
            // Code's change: its handler stays out.
            m_phoneToggle.Checked = m_phonePreview;
        }

        RefreshResolutionChoices(true);
    }

    /// The chosen entry's index: the dropdown's, or with none (no markup) the chosen key's.
    private int SelectedResolution()
    {
        if (m_resolutionCombo != null)
        {
            return m_resolutionCombo.SelectedIndex;
        }

        for (int i = 0; i < m_resolutionChoices.Count; i++)
        {
            if (m_resolutionChoices[i].Key == m_resolutionKey)
            {
                return i;
            }
        }

        return (m_resolutionChoices.Count == 0) ? -1 : 0;
    }

    /// The phone preview: the tab's screen becomes a portrait phone's, or the panel again.
    private void SetPhonePreview(bool on)
    {
        m_phonePreview = on;
        ApplyResolution();
    }

    /// Once a frame: rebuilds the choices when what they come from changed.
    private void TickResolution(float dt)
    {
        m_resolutionRefresh -= dt;
        if (m_resolutionRefresh > 0.0f)
        {
            return;
        }

        m_resolutionRefresh = ResolutionRefreshSeconds;
        RefreshResolutionChoices(false);

        // The project's levels change with its settings too.
        RefreshQualityChoices();
    }

    private void BindQuality()
    {
        m_qualityCombo = Find<ComboBox>("game-quality");
        m_qualityCombo?.SetOnSelectionChanged(index =>
        {
            if (m_resolutionRebuilding || (index < 0) || (index >= m_qualityChoices.Count))
            {
                return;
            }

            m_qualityKey = m_qualityChoices[index].Key;
        });

        RefreshQualityChoices();
    }

    /// The dropdown's entries: the previewed preset's level, then each of the project's levels.
    /// Rebuilt only when they changed.
    private void RefreshQualityChoices()
    {
        List<GameQualityChoice> fresh =
        [
            new GameQualityChoice
            {
                Key = GameResolution.PresetQualityKey,
                Label = "Quality: the preset's",
            },
        ];

        EditorProject? project = m_context.Project;
        if (project != null)
        {
            List<ProjectQualityLevel> levels = [];
            project.QualityLevels(levels);
            foreach (ProjectQualityLevel level in levels)
            {
                fresh.Add(new GameQualityChoice
                {
                    Key = level.Id.ToString("D"),
                    Label = level.Name,
                    LevelId = level.Id,
                });
            }
        }

        bool same = fresh.Count == m_qualityChoices.Count;
        for (int i = 0; same && (i < fresh.Count); i++)
        {
            same = (fresh[i].Key == m_qualityChoices[i].Key)
                && (fresh[i].Label == m_qualityChoices[i].Label);
        }

        if (same)
        {
            return;
        }

        m_qualityChoices.Clear();
        m_qualityChoices.AddRange(fresh);

        // The choice survives a rebuild by its key; a level the project no longer lists falls back
        // to the preset's.
        int selected = 0;
        for (int i = 0; i < m_qualityChoices.Count; i++)
        {
            if (m_qualityChoices[i].Key == m_qualityKey)
            {
                selected = i;
            }
        }

        m_qualityKey = m_qualityChoices[selected].Key;
        if (m_qualityCombo != null)
        {
            // The dropdown shows the choice; its handler stays out.
            m_resolutionRebuilding = true;
            m_qualityCombo.ItemsText = string.Empty;
            foreach (GameQualityChoice choice in m_qualityChoices)
            {
                m_qualityCombo.AddItem(choice.Label);
            }

            m_qualityCombo.SelectedIndex = selected;
            m_resolutionRebuilding = false;
        }
    }

    /// The run's quality choice follows the level the tab plays at: the one its behaviours read as
    /// current, when it is offered.
    private void SyncQualityChoice()
    {
        if (m_applicationRun == null)
        {
            return;
        }

        EditorProject? project = m_context.Project;
        Guid played = (project != null)
            ? GameQualityLevel(project.Settings, PlayedQualityLevel())
            : Guid.Empty;
        m_applicationRun.Quality.CurrentId =
            m_applicationRun.Quality.Offers(played) ? played : Guid.Empty;
    }

    private void RefreshResolutionChoices(bool force)
    {
        List<GameResolutionChoice> fresh = [];
        CollectResolutionChoices(fresh);

        StringBuilder signature = new StringBuilder();
        GameResolution.Signature(fresh, Settings(), signature);
        if (!force && (signature.ToString() == m_resolutionSignature))
        {
            return;
        }

        m_resolutionSignature = signature.ToString();
        m_resolutionChoices.Clear();
        m_resolutionChoices.AddRange(fresh);

        // The chosen entry survives a rebuild by its key; gone, the project's comes back.
        int selected = 0;
        for (int i = 0; i < m_resolutionChoices.Count; i++)
        {
            if (m_resolutionChoices[i].Key == m_resolutionKey)
            {
                selected = i;
            }
        }

        m_resolutionKey = m_resolutionChoices[selected].Key;
        if (m_resolutionCombo != null)
        {
            m_resolutionRebuilding = true;
            m_resolutionCombo.ItemsText = string.Empty;
            foreach (GameResolutionChoice choice in m_resolutionChoices)
            {
                m_resolutionCombo.AddItem(choice.Label);
            }

            m_resolutionCombo.SelectedIndex = selected;
            m_resolutionRebuilding = false;
        }

        ApplyResolution();
    }

    private void CollectResolutionChoices(List<GameResolutionChoice> outChoices)
    {
        ExportPresetSet? presets = null;
        EditorProject? project = m_context.Project;
        if (project != null)
        {
            ExportPresetSet loaded = new ExportPresetSet();
            NativeFileSystem root = new NativeFileSystem(project.Directory);
            if (ExportPresetsFile.Load(root, loaded).IsOk)
            {
                presets = loaded;
            }
        }

        GameResolution.Collect(Settings(), presets,
            GamePreviewSettings.From(m_context.UserEditorSettings), outChoices);
    }

    /// The chosen size, fitted into the tab's screen by the project's render fit and turned to how
    /// the game is held, as the player fits it into its window: the scene draws at it into the
    /// fitted rectangle of the target, the screen UI lays out at it and draws crisp, and the
    /// pointer maps into it.
    private void ApplyResolution()
    {
        int index = SelectedResolution();
        if ((index < 0) || (index >= m_resolutionChoices.Count))
        {
            return;
        }

        GameResolutionChoice choice = m_resolutionChoices[index];
        ProjectSettings? settings = Settings();
        m_renderWidth = choice.Width;
        m_renderHeight = choice.Height;
        m_renderFit = settings?.RenderFit ?? FitMode.Letterbox;
        m_orientation = choice.OverridesOrientation
            ? choice.Orientation
            : (settings?.Orientation ?? ScreenOrientation.Any);

        // The previewed phone's screen is the target, letterboxed in the panel; else the panel is.
        m_viewport.SetFixedResolution(
            m_phonePreview ? GameResolution.PhonePreviewWidth : 0,
            m_phonePreview ? GameResolution.PhonePreviewHeight : 0);
        m_viewport.FitMode = m_phonePreview ? FitMode.Letterbox : FitMode.Stretch;
        SyncGameFit();
    }

    /// The input surface's content follows the game's fit on the tab's current target, which may
    /// change shape (and so the turn, and the pointer's map) as the panel resizes.
    private void SyncGameFit()
    {
        uint w = m_viewport.RenderWidth;
        uint h = m_viewport.RenderHeight;
        if ((w == 0) || (h == 0))
        {
            m_viewport.SetContentResolution(m_renderWidth, m_renderHeight, m_renderFit);
            return;
        }

        ContentFit fit = GameFitIn(w, h);
        if (GameFitted(fit))
        {
            m_viewport.SetContentResolution((uint)fit.ContentSize.X, (uint)fit.ContentSize.Y,
                fit.Mode, fit.Rotation);
        }
        else
        {
            m_viewport.SetContentResolution(0, 0, m_renderFit);
        }
    }

    /// The game on a `width` x `height` target (the panel, or the previewed phone's screen), as the
    /// player puts it in its window.
    private ContentFit GameFitIn(uint width, uint height) =>
        GameResolution.GameFitOn(width, height, m_renderWidth, m_renderHeight, m_renderFit,
            m_orientation);

    /// Whether the game draws fitted (at a resolution of its own, or turned) rather than straight
    /// at the target.
    private bool GameFitted(ContentFit fit) =>
        ((m_renderWidth > 0) && (m_renderHeight > 0)) || (fit.Rotation != ContentRotation.None);

    private ProjectSettings? Settings() => m_context.Project?.Settings;

    private void LoadResolutionKey()
    {
        m_resolutionKey = GameResolution.ProjectKey;
        GamePageSettings? section = m_context.ProjectEditorSettings?.Find<GamePageSettings>();
        if (section == null)
        {
            return;
        }

        if (section.ResolutionKey.Length != 0)
        {
            m_resolutionKey = section.ResolutionKey;
        }

        m_phonePreview = section.PhonePreview;
    }

    private void SaveResolutionKey()
    {
        SettingsStore? store = m_context.ProjectEditorSettings;
        if (store == null)
        {
            return;
        }

        GamePageSettings section = store.Section<GamePageSettings>();
        section.ResolutionKey = m_resolutionKey;
        section.PhonePreview = m_phonePreview;
        store.MarkChanged<GamePageSettings>();
        m_context.RequestProjectEditorSettingsSave();
    }
}
