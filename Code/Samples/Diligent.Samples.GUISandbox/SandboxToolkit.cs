using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using Diligent.Core;
using Diligent.GUI;
using CoreMath = Diligent.Core.Math;
using GraphId = System.UInt64;

namespace Diligent.Samples.GUISandbox;

// The Toolkit page: its tool bars' commands and the status bar, a property grid over three lamps
// (LampSource), a reflected camera rig's grid, a clip of the lamps' values in a dopesheet and a
// curve view, a dataflow graph and a lamp's state machine, breadcrumb bars, and toasts. The undo of
// each is the page's (an application's), never the widget's.
//
// WHERE THE BEEF FREED WHAT THE WIDGETS READ, nothing does: its ReleaseToolkit deleted the sources,
// the models and the formats after the trees had gone, in that order. The collector takes them here
// once the page and its widgets have, so the file is the page's wiring and nothing else.

/// One of the Toolkit page's node graphs and the page's history of its changes.
public sealed class GraphHistory
{
    public GraphSet Set { get; set; } = new GraphSet();

    public List<GraphChange> Undo { get; } = [];

    public List<GraphChange> Redo { get; } = [];

    /// Told each change and each step back or on (null: none).
    public System.Action? Changed { get; set; }
}

/// A change of the reflected cameras and the cameras it was made on (0, 1, or 2 for both).
public sealed class CameraStep
{
    public ReflectedChange Change { get; } = new ReflectedChange();

    public int Selection { get; set; }
}

public partial class GUISandboxApp
{
    private static readonly string[] CrumbFolders =
    [
        "Content",
        "Content/Models",
        "Content/Models/Characters",
        "Content/Models/Characters/Fox",
        "Content/Models/Characters/Robot",
        "Content/Models/Props",
        "Content/Models/Props/Crate",
        "Content/Models/Props/Lamp",
        "Content/Textures",
        "Content/Textures/Wood",
        "Content/Textures/Stone",
        "Content/Audio",
        "Content/Audio/Music",
        "Content/Audio/Effects",
        "Content/Audio/Effects/Footsteps",
        "Content/Scenes",
        "Content/Scenes/Town",
        "Content/Scenes/Forest",
    ];

    // The reflected cameras, their source and its format, and the page's history of the source's
    // changes (each with the cameras it was made on).
    private readonly CameraRig?[] m_cameras = new CameraRig?[2];
    private readonly List<CameraStep> m_cameraUndo = [];
    private readonly List<CameraStep> m_cameraRedo = [];

    // The Toolkit page's edit history: changes left to save, to undo and to redo.
    private int m_toolkitUnsaved;
    private int m_toolkitDone;
    private int m_toolkitUndone;

    /// The tool bars' frame, in the page.
    private Node? m_toolkitFrame;

    // The property grid's lamps.
    private LampSource? m_lamps;

    // The clip: tracks of the lamps' values, its axis (shared with the views) and the page's
    // history of its changes.
    private CurveSet? m_clip;
    private TimeAxis? m_clipAxis;
    private readonly List<CurveChange> m_clipUndo = [];
    private readonly List<CurveChange> m_clipRedo = [];

    // The node graphs: a dataflow graph and a lamp's state machine, the format their copies are
    // written in, and the state machine's active state.
    private GraphHistory? m_flow;
    private GraphHistory? m_states;
    private XmlTextFormat? m_graphFormat;
    private GraphId m_lampState;

    // The toasts: the Progress toast's percentage, and what was posted and closed.
    private int m_cookPercent;
    private uint m_toastsPosted;
    private uint m_toastsClosed;

    private XmlTextFormat? m_cameraFormat;
    private ReflectedPropertySource? m_reflected;
    private int m_cameraSelection;
    private Label? m_cameraSaid;
    private Button? m_cameraUndoButton;
    private Button? m_cameraRedoButton;

    // === Tool bars and the status bar ===

    // The commands: Save, Undo and Redo disabled until there is something to do, with the reason a
    // tooltip shows; Grid and Snap checked; Play and Add saying what they did on the status bar;
    // Narrow showing the tool bar's overflow.
    private void FillToolkit(Node frame)
    {
        m_toolkitFrame = frame;
        (string Id, string Label, string Keys)[] commands =
        [
            ("toolkit.new", "New", "ctrl-n"),
            ("toolkit.open", "Open", "ctrl-o"),
            ("toolkit.save", "Save", "ctrl-s"),
            ("toolkit.undo", "Undo", "ctrl-z"),
            ("toolkit.redo", "Redo", "ctrl-y"),
            ("toolkit.grid", "Grid", ""),
            ("toolkit.snap", "Snap", ""),
            ("toolkit.play", "Play", "f5"),
            ("toolkit.play-here", "Play from here", ""),
            ("toolkit.play-window", "Play in a window", ""),
            ("toolkit.add-cube", "Cube", ""),
            ("toolkit.add-sphere", "Sphere", ""),
            ("toolkit.add-light", "Light", ""),
            ("toolkit.settings", "Settings", ""),
        ];

        foreach ((string id, string label, string keys) in commands)
        {
            m_gui!.DefineCommand(id).Label = label;
            if (keys.Length != 0)
            {
                // While the focus is in the frame.
                _ = m_gui.Keymap.Bind(keys, id, "toolkit");
            }
        }

        m_gui!.DefineCommand("toolkit.grid").Checked = true;

        // The canvas takes the focus a click gives it, as an editor's view does: the frame's keys
        // run while the focus is in it.
        Node? canvas = FindById(frame, "toolkit-canvas");
        if (canvas != null)
        {
            canvas.TabFocusable = true;
        }

        UpdateToolkitCommands();
        m_root!.OnCommand("toolkit.change", (ref CommandEvent e) =>
        {
            m_toolkitUnsaved++;
            m_toolkitDone++;
            m_toolkitUndone = 0;
            UpdateToolkitCommands();
            ToolkitStatus("Changed the scene");
        });

        m_root.OnCommand("toolkit.save", (ref CommandEvent e) =>
        {
            m_toolkitUnsaved = 0;
            UpdateToolkitCommands();
            ToolkitStatus("Saved");
        });

        m_root.OnCommand("toolkit.undo", (ref CommandEvent e) =>
        {
            m_toolkitDone--;
            m_toolkitUndone++;
            m_toolkitUnsaved++;
            UpdateToolkitCommands();
            ToolkitStatus("Undid the change");
        });

        m_root.OnCommand("toolkit.redo", (ref CommandEvent e) =>
        {
            m_toolkitUndone--;
            m_toolkitDone++;
            m_toolkitUnsaved++;
            UpdateToolkitCommands();
            ToolkitStatus("Redid the change");
        });

        m_root.OnCommand("toolkit.new", (ref CommandEvent e) => ToolkitStatus("A new scene"));
        m_root.OnCommand("toolkit.open", (ref CommandEvent e) => ToolkitStatus("Opened a scene"));
        m_root.OnCommand("toolkit.settings", (ref CommandEvent e) => ToolkitStatus("Settings would open here"));
        m_root.OnCommand("toolkit.grid", (ref CommandEvent e) =>
        {
            Command grid = m_gui.DefineCommand("toolkit.grid");
            grid.Checked = !grid.Checked;
            if (FindById(m_toolkitFrame, "toolkit-grid-state") is Label label)
            {
                label.Text = grid.Checked ? "Grid on" : "Grid off";
            }

            ToolkitStatus(grid.Checked ? "The grid shows" : "The grid hides");
        });

        m_root.OnCommand("toolkit.snap", (ref CommandEvent e) =>
        {
            Command snap = m_gui.DefineCommand("toolkit.snap");
            snap.Checked = !snap.Checked;
            ToolkitStatus(snap.Checked ? "Snapping to the grid" : "Not snapping");
        });

        m_root.OnCommand("toolkit.play", (ref CommandEvent e) => ToolkitStatus("Playing"));
        m_root.OnCommand("toolkit.play-here", (ref CommandEvent e) => ToolkitStatus("Playing from here"));
        m_root.OnCommand("toolkit.play-window", (ref CommandEvent e) => ToolkitStatus("Playing in a window"));
        m_root.OnCommand("toolkit.add-cube", (ref CommandEvent e) => ToolkitStatus("Added a cube"));
        m_root.OnCommand("toolkit.add-sphere", (ref CommandEvent e) => ToolkitStatus("Added a sphere"));
        m_root.OnCommand("toolkit.add-light", (ref CommandEvent e) => ToolkitStatus("Added a light"));
        m_root.OnCommand("toolkit.narrow", (ref CommandEvent e) =>
        {
            if (m_toolkitFrame is not UIWidget holder)
            {
                return;
            }

            bool narrow = !holder.HasClass("narrow");
            if (narrow)
            {
                holder.AddClass("narrow");
            }
            else
            {
                holder.RemoveClass("narrow");
            }

            Node? section = m_toolkitFrame.Parent;
            if ((section != null) && (FindById(section, "toolkit-narrow") is Button button))
            {
                button.Text = narrow ? "Widen the tool bar" : "Narrow the tool bar";
            }
        });
    }

    // Save, Undo and Redo over the page's edit history of counts.
    private void UpdateToolkitCommands()
    {
        Command save = m_gui!.DefineCommand("toolkit.save");
        save.Enabled = m_toolkitUnsaved > 0;
        save.DisabledReason = "Nothing to save: make a change first";
        Command undo = m_gui.DefineCommand("toolkit.undo");
        undo.Enabled = m_toolkitDone > 0;
        undo.DisabledReason = "Nothing to undo";
        Command redo = m_gui.DefineCommand("toolkit.redo");
        redo.Enabled = m_toolkitUndone > 0;
        redo.DisabledReason = "Nothing to redo";
    }

    // A message on the frame's status bar for three seconds.
    private void ToolkitStatus(string text)
    {
        if ((m_toolkitFrame != null) && (FindById(m_toolkitFrame, "toolkit-status") is StatusBar bar))
        {
            bar.ShowMessage(text, 3.0f);
        }
    }

    // === The property grid ===

    // Three lamps behind a selection, a search, and the page's undo.
    private void FillProperties(PropertyGrid grid)
    {
        m_lamps = new LampSource();
        grid.Source = m_lamps;
        Node? section = grid.Parent;
        if (section == null)
        {
            return;
        }

        Button? undo = ById<Button>(section, "props-undo");
        Button? redo = ById<Button>(section, "props-redo");
        Label? said = ById<Label>(section, "props-said");
        LampSource lamps = m_lamps;
        ShowLampHistory(undo, redo);
        lamps.SetOnHistoryChanged(words =>
        {
            ShowLampHistory(undo, redo);
            if (said != null)
            {
                said.Text = words;
            }
        });

        undo?.SetOnClick(lamps.Undo);
        redo?.SetOnClick(lamps.Redo);

        // Why a paste was refused.
        grid.SetOnMessage(message =>
        {
            if (said != null)
            {
                said.Text = message;
            }
        });

        if (FindById(section, "props-search") is TextField search)
        {
            search.SetOnTextChanging(text => grid.Filter = text.ToString());
        }

        if (FindById(section, "props-objects") is ComboBox objects)
        {
            objects.SetOnSelectionChanged(index =>
            {
                if (index >= 0)
                {
                    lamps.SetSelection(index);
                }
            });
        }
    }

    private void ShowLampHistory(Button? undo, Button? redo)
    {
        if (undo != null)
        {
            undo.Enabled = m_lamps!.CanUndo;
        }

        if (redo != null)
        {
            redo.Enabled = m_lamps!.CanRedo;
        }
    }

    // === The reflected grid ===

    // Two camera rigs, one or both edited, the source's changes kept here for Undo and Redo.
    private void FillReflected(PropertyGrid grid)
    {
        string[] names = ["Camera A", "Camera B"];
        for (int i = 0; i < 2; i++)
        {
            m_cameras[i] = new CameraRig
            {
                Name = names[i],
            };

            m_cameras[i]!.SetSerial((uint)(7001 + i));
        }

        // The second differs, so both show mixed.
        m_cameras[1]!.FieldOfView = 45.0f;
        Float3 position = m_cameras[1]!.Position;
        position.X = 3.0f;
        m_cameras[1]!.Position = position;
        m_cameras[1]!.Effects.Add(new BloomEffect());
        m_cameraFormat = new XmlTextFormat();
        m_reflected = new ReflectedPropertySource
        {
            TextFormat = m_cameraFormat,
        };

        // The sky is a gradient: its stops and blend, as the application says.
        m_reflected.RegisterGradientType(
            "SkyGradient", new ReflectedGradientParts("Colors", "Alphas", "Interpolation"));
        SelectCameras(0);
        grid.Source = m_reflected;

        Node? section = grid.Parent;
        if (section == null)
        {
            return;
        }

        m_cameraSaid = ById<Label>(section, "reflected-said");
        m_cameraUndoButton = ById<Button>(section, "reflected-undo");
        m_cameraRedoButton = ById<Button>(section, "reflected-redo");
        ShowCameraHistory();
        m_reflected.SetOnChange(change =>
        {
            CameraStep step = new CameraStep
            {
                Selection = m_cameraSelection,
            };

            // The source's change is its own: kept as a copy.
            step.Change.Set(change);
            m_cameraUndo.Add(step);
            m_cameraRedo.Clear();
            ShowCameraHistory();
            if (m_cameraSaid != null)
            {
                m_cameraSaid.Text = change.Words;
            }
        });

        m_cameraUndoButton?.SetOnClick(() =>
        {
            StepCameras(true);
            ShowCameraHistory();
        });

        m_cameraRedoButton?.SetOnClick(() =>
        {
            StepCameras(false);
            ShowCameraHistory();
        });

        grid.SetOnMessage(message =>
        {
            if (m_cameraSaid != null)
            {
                m_cameraSaid.Text = message;
            }
        });

        if (FindById(section, "reflected-search") is TextField search)
        {
            search.SetOnTextChanging(text => grid.Filter = text.ToString());
        }

        if (FindById(section, "reflected-objects") is ComboBox objects)
        {
            objects.SetOnSelectionChanged(index =>
            {
                if (index >= 0)
                {
                    SelectCameras(index);
                }
            });
        }
    }

    private void ShowCameraHistory()
    {
        if (m_cameraUndoButton != null)
        {
            m_cameraUndoButton.Enabled = m_cameraUndo.Count != 0;
        }

        if (m_cameraRedoButton != null)
        {
            m_cameraRedoButton.Enabled = m_cameraRedo.Count != 0;
        }
    }

    // Camera A (0), Camera B (1) or both (2) in the reflected grid.
    private void SelectCameras(int which)
    {
        m_cameraSelection = which;
        List<object?> objects = [];
        for (int i = 0; i < 2; i++)
        {
            if ((which == i) || (which >= 2))
            {
                objects.Add(m_cameras[i]);
            }
        }

        m_reflected!.SetObjects(objects.ToArray(), CameraRig.StaticGuiType);
    }

    // A change back (undo) or again (redo), on the cameras it was made on.
    private void StepCameras(bool undo)
    {
        List<CameraStep> from = undo ? m_cameraUndo : m_cameraRedo;
        List<CameraStep> to = undo ? m_cameraRedo : m_cameraUndo;
        if (from.Count == 0)
        {
            return;
        }

        CameraStep step = from[^1];
        from.RemoveAt(from.Count - 1);
        if (step.Selection != m_cameraSelection)
        {
            SelectCameras(step.Selection);
        }

        _ = m_reflected!.Restore(step.Change, undo);
        if (m_cameraSaid != null)
        {
            m_cameraSaid.Text = undo
                ? string.Create(CultureInfo.InvariantCulture, $"Undid: {step.Change.Words}")
                : string.Create(CultureInfo.InvariantCulture, $"Redid: {step.Change.Words}");
        }

        to.Add(step);
    }

    // === The clip ===

    // Eight tracks of the lamps' values ("Lamp A.intensity", "Lamp A.position.y" and the rest, the
    // dopesheet folding them by lamp and property, more rows than it shows at once), a ruler, a
    // dopesheet and a curve view on one axis. Scrubbing plays the tracks into the lamps, so the
    // grid above follows; each edit of the clip is a step of its Undo.
    private void FillClip(Node section)
    {
        if (m_lamps == null)
        {
            return;
        }

        m_clip = new CurveSet();
        AddTrack(
            "Lamp A.intensity",
            new Color(0.95f, 0.75f, 0.3f, 1.0f),
            [(0.0f, 5.0f), (1.0f, 14.0f), (2.5f, 3.0f), (4.0f, 5.0f)]);
        AddTrack(
            "Lamp A.range",
            new Color(0.45f, 0.8f, 0.55f, 1.0f),
            [(0.0f, 10.0f), (2.0f, 16.0f), (4.0f, 10.0f)]);
        AddTrack(
            "Lamp B.intensity",
            new Color(0.45f, 0.65f, 1.0f, 1.0f),
            [(0.0f, 12.5f), (1.5f, 4.0f), (3.0f, 12.5f)]);
        AddTrack(
            "Lamp C.intensity",
            new Color(0.9f, 0.45f, 0.6f, 1.0f),
            [(0.5f, 5.0f), (2.0f, 18.0f), (3.5f, 5.0f)]);
        AddTrack(
            "Lamp A.position.y",
            new Color(0.7f, 0.55f, 0.95f, 1.0f),
            [(0.0f, 3.0f), (2.0f, 6.0f), (4.0f, 3.0f)]);
        AddTrack(
            "Lamp B.range",
            new Color(0.4f, 0.85f, 0.85f, 1.0f),
            [(0.0f, 10.0f), (1.0f, 7.0f), (3.0f, 15.0f), (4.0f, 10.0f)]);
        AddTrack(
            "Lamp B.position.y",
            new Color(0.85f, 0.85f, 0.45f, 1.0f),
            [(0.5f, 3.0f), (2.5f, 1.0f), (4.0f, 3.0f)]);
        AddTrack(
            "Lamp C.range",
            new Color(0.95f, 0.6f, 0.4f, 1.0f),
            [(0.0f, 10.0f), (2.0f, 4.0f), (4.0f, 10.0f)]);
        m_clipAxis = new TimeAxis
        {
            Duration = 4.0f,
            PixelsPerSecond = 100.0f,
            FrameRate = 30.0f,
        };

        TimeRuler? ruler = ById<TimeRuler>(section, "clip-ruler");
        Dopesheet? sheet = ById<Dopesheet>(section, "clip-sheet");
        CurveView? curves = ById<CurveView>(section, "clip-curves");
        if (ruler != null)
        {
            ruler.TimeAxis = m_clipAxis;
        }

        if (sheet != null)
        {
            sheet.TimeAxis = m_clipAxis;
            sheet.Source = m_clip;
        }

        if (curves != null)
        {
            curves.TimeAxis = m_clipAxis;
            curves.SetValueRange(-1.0f, 21.0f);
            curves.Source = m_clip;
        }

        Label? said = ById<Label>(section, "clip-said");
        Button? undo = ById<Button>(section, "clip-undo");
        Button? redo = ById<Button>(section, "clip-redo");
        ShowClipHistory(undo, redo);
        m_clipAxis.SetOnPlayheadChanged(seconds =>
        {
            PlayClip(seconds);
            if (said != null)
            {
                string at = Toolkit.FormatStepped(seconds, 0.01f);
                long frame = (long)CoreMath.Round(seconds * 30.0f);
                said.Text = string.Create(
                    CultureInfo.InvariantCulture,
                    $"At frame {frame} ({at} s): the lamps above show the tracks there.");
            }
        });

        m_clip.SetOnCommit(change =>
        {
            // The set's change is its own: kept as a copy.
            m_clipUndo.Add(CopyCurveChange(change));
            m_clipRedo.Clear();
            ShowClipHistory(undo, redo);
            PlayClip(m_clipAxis.Playhead);
            if (said != null)
            {
                said.Text = string.Create(
                    CultureInfo.InvariantCulture, $"Changed {change.Curves.Count} track(s).");
            }
        });

        undo?.SetOnClick(() => StepClip(true, undo, redo, said));
        redo?.SetOnClick(() => StepClip(false, undo, redo, said));
        if (FindById(section, "clip-frame") is Button frame)
        {
            frame.SetOnClick(() => curves?.FrameAll());
        }
    }

    // A track of the clip: cubic keys, their tangents automatic, values kept between 0 and 20.
    private void AddTrack(string path, Color stroke, (float Time, float Value)[] keys)
    {
        CurveInfo info = new CurveInfo(path)
        {
            StrokeColor = stroke,
            HasRange = true,
            Min = 0.0f,
            Max = 20.0f,
        };

        CurveKey[] made = new CurveKey[keys.Length];
        for (int i = 0; i < keys.Length; i++)
        {
            made[i] = new CurveKey(keys[i].Time, keys[i].Value, CurveKeyInterpolation.Cubic)
            {
                TangentMode = CurveTangentMode.Auto,
            };
        }

        CoreMath.ApplyCurveTangentModes(made);
        _ = m_clip!.AddCurve(info, made);
    }

    private static CurveChange CopyCurveChange(CurveChange change)
    {
        CurveChange copy = new CurveChange();
        foreach (CurveEdit edit in change.Curves)
        {
            CurveEdit kept = new CurveEdit
            {
                Curve = edit.Curve,
            };

            kept.Before.AddRange(edit.Before);
            kept.After.AddRange(edit.After);
            copy.Curves.Add(kept);
        }

        return copy;
    }

    private void ShowClipHistory(Button? undo, Button? redo)
    {
        if (undo != null)
        {
            undo.Enabled = m_clipUndo.Count != 0;
        }

        if (redo != null)
        {
            redo.Enabled = m_clipRedo.Count != 0;
        }
    }

    private void StepClip(bool back, Button? undo, Button? redo, Label? said)
    {
        List<CurveChange> from = back ? m_clipUndo : m_clipRedo;
        List<CurveChange> to = back ? m_clipRedo : m_clipUndo;
        if (from.Count == 0)
        {
            return;
        }

        CurveChange change = from[^1];
        from.RemoveAt(from.Count - 1);
        m_clip!.Apply(change, back);
        to.Add(change);
        ShowClipHistory(undo, redo);
        PlayClip(m_clipAxis!.Playhead);
        if (said != null)
        {
            said.Text = back ? "Undid a clip change." : "Redid a clip change.";
        }
    }

    // The clip's tracks at `time` played into the lamps they name ("Lamp B.intensity": Lamp B's
    // intensity).
    private void PlayClip(float time)
    {
        if ((m_clip == null) || (m_lamps == null))
        {
            return;
        }

        for (int c = 0; c < m_clip.CurveCount; c++)
        {
            string path = m_clip.GetChannelPath(c);
            int dot = path.IndexOf('.', StringComparison.Ordinal);
            if (dot < 0)
            {
                continue;
            }

            int lamp = m_lamps.FindLamp(path.AsSpan(0, dot));
            ReadOnlySpan<CurveKey> keys = m_clip.GetKeys(c);
            if (!keys.IsEmpty)
            {
                m_lamps.SetAnimatedValue(
                    lamp, path[(dot + 1)..], CoreMath.EvaluateCurve(keys, time));
            }
        }
    }

    // === The node graphs ===

    // A graph of the page and its controls ("<prefix>-graph", "-undo", "-redo", "-frame",
    // "-said"): each change the graph tells goes on its Undo, and `changed` (null: none) hears it
    // and each step back or on.
    private void WireGraph(GraphHistory graph, Node section, string prefix,
        System.Action? changed)
    {
        Node? ById(string suffix) => FindById(
            section, string.Create(CultureInfo.InvariantCulture, $"{prefix}{suffix}"));

        GraphView? view = ById("-graph") as GraphView;
        Button? undo = ById("-undo") as Button;
        Button? redo = ById("-redo") as Button;
        Button? frame = ById("-frame") as Button;
        Label? said = ById("-said") as Label;
        graph.Set.TextFormat = m_graphFormat;
        if (view != null)
        {
            view.Source = graph.Set;
            view.FrameAll();
        }

        graph.Changed = changed;
        ShowGraphHistory(graph, undo, redo);
        graph.Set.SetOnChange(change =>
        {
            GraphChange kept = new GraphChange();

            // The set's change is its own: kept as a copy.
            kept.Set(change);
            graph.Undo.Add(kept);
            graph.Redo.Clear();
            ShowGraphHistory(graph, undo, redo);
            if (said != null)
            {
                said.Text = string.Create(CultureInfo.InvariantCulture, $"{change.Words}.");
            }

            graph.Changed?.Invoke();
        });

        undo?.SetOnClick(() => StepGraph(graph, true, undo, redo, said));
        redo?.SetOnClick(() => StepGraph(graph, false, undo, redo, said));
        frame?.SetOnClick(() => view?.FrameAll());
    }

    private static void ShowGraphHistory(GraphHistory graph, Button? undo, Button? redo)
    {
        if (undo != null)
        {
            undo.Enabled = graph.Undo.Count != 0;
        }

        if (redo != null)
        {
            redo.Enabled = graph.Redo.Count != 0;
        }
    }

    private static void StepGraph(GraphHistory graph, bool back, Button? undo, Button? redo,
        Label? said)
    {
        List<GraphChange> from = back ? graph.Undo : graph.Redo;
        List<GraphChange> to = back ? graph.Redo : graph.Undo;
        if (from.Count == 0)
        {
            return;
        }

        GraphChange change = from[^1];
        from.RemoveAt(from.Count - 1);
        graph.Set.Apply(change, back);
        if (said != null)
        {
            said.Text = back
                ? string.Create(CultureInfo.InvariantCulture, $"Undid: {change.Words}.")
                : string.Create(CultureInfo.InvariantCulture, $"Redid: {change.Words}.");
        }

        to.Add(change);
        ShowGraphHistory(graph, undo, redo);
        graph.Changed?.Invoke();
    }

    // A dataflow graph: two Numbers mixed into a lamp's intensity and a Colour tinted into its
    // colour, its kinds of node under Values, Maths, Colour and Output, a pin's colour its type's
    // (a float's green, a colour's amber), a link only between pins of one type. And the lamp's
    // state machine: Off, On and Flicker and the transitions between them (node links), a double
    // click making a state the lamp's, which it and its transitions out show highlighted.
    private void FillGraphs(Node section)
    {
        m_graphFormat = new XmlTextFormat();
        Color values = new Color(0.27f, 0.47f, 0.73f, 1.0f);
        Color maths = new Color(0.36f, 0.55f, 0.36f, 1.0f);
        Color colour = new Color(0.66f, 0.45f, 0.22f, 1.0f);
        Color output = new Color(0.6f, 0.3f, 0.35f, 1.0f);

        m_flow = new GraphHistory();
        GraphSet flow = m_flow.Set;
        GraphNodeInfo number = GraphNode("number", "Number", values);
        AddGraphPin(number, "value", GraphPinDirection.Output, "float");
        GraphNodeInfo tone = GraphNode("colour", "Colour", values);
        AddGraphPin(tone, "color", GraphPinDirection.Output, "color");
        GraphNodeInfo mix = GraphNode("mix", "Mix", maths);
        AddGraphPin(mix, "a", GraphPinDirection.Input, "float");
        AddGraphPin(mix, "b", GraphPinDirection.Input, "float");
        AddGraphPin(mix, "amount", GraphPinDirection.Input, "float");
        AddGraphPin(mix, "result", GraphPinDirection.Output, "float");
        GraphNodeInfo multiply = GraphNode("multiply", "Multiply", maths);
        AddGraphPin(multiply, "a", GraphPinDirection.Input, "float");
        AddGraphPin(multiply, "b", GraphPinDirection.Input, "float");
        AddGraphPin(multiply, "result", GraphPinDirection.Output, "float");
        GraphNodeInfo tint = GraphNode("tint", "Tint", colour);
        AddGraphPin(tint, "color", GraphPinDirection.Input, "color");
        AddGraphPin(tint, "amount", GraphPinDirection.Input, "float");
        AddGraphPin(tint, "color", GraphPinDirection.Output, "color");
        GraphNodeInfo lamp = GraphNode("lamp", "Lamp", output);
        lamp.Subtitle = "Lamp A";
        AddGraphPin(lamp, "intensity", GraphPinDirection.Input, "float");
        AddGraphPin(lamp, "color", GraphPinDirection.Input, "color");
        lamp.Deletable = false;
        flow.AddNodeType(new GraphNodeType("number", "Number", "Values"), number);
        flow.AddNodeType(new GraphNodeType("colour", "Colour", "Values"), tone);
        flow.AddNodeType(new GraphNodeType("mix", "Mix", "Maths"), mix);
        flow.AddNodeType(new GraphNodeType("multiply", "Multiply", "Maths"), multiply);
        flow.AddNodeType(new GraphNodeType("tint", "Tint", "Colour"), tint);
        GraphId low = PlaceNode(flow, number, 0.0f, 0.0f, "5");
        GraphId high = PlaceNode(flow, number, 0.0f, 112.0f, "14");
        GraphId mixed = PlaceNode(flow, mix, 224.0f, 32.0f, string.Empty);
        GraphId warm = PlaceNode(flow, tone, 224.0f, 208.0f, "warm white");
        GraphId tinted = PlaceNode(flow, tint, 432.0f, 192.0f, string.Empty);
        GraphId lit = PlaceNode(flow, lamp, 640.0f, 96.0f, string.Empty);
        LinkPins(flow, low, "value", mixed, "a");
        LinkPins(flow, high, "value", mixed, "b");
        LinkPins(flow, mixed, "result", lit, "intensity");
        LinkPins(flow, warm, "color", tinted, "color");
        LinkPins(flow, tinted, "color", lit, "color");
        WireGraph(m_flow, section, "flow", null);

        // The lamp's states.
        m_states = new GraphHistory();
        GraphSet states = m_states.Set;
        states.NodeLinks = true;
        GraphNodeInfo state = GraphNode("state", "State", new Color(0.4f, 0.42f, 0.5f, 1.0f));
        states.AddNodeType(new GraphNodeType("state", "State", "States"), state);
        GraphId off = PlaceNode(
            states,
            GraphNode("state", "Off", new Color(0.32f, 0.34f, 0.4f, 1.0f)),
            0.0f,
            64.0f,
            "intensity 0");
        GraphId on = PlaceNode(
            states,
            GraphNode("state", "On", new Color(0.75f, 0.6f, 0.25f, 1.0f)),
            256.0f,
            0.0f,
            "steady");
        GraphId flicker = PlaceNode(
            states,
            GraphNode("state", "Flicker", new Color(0.7f, 0.4f, 0.2f, 1.0f)),
            256.0f,
            160.0f,
            "its Flicker curve");
        LinkNodes(states, off, on);
        LinkNodes(states, on, off);
        LinkNodes(states, on, flicker);
        LinkNodes(states, flicker, on);
        m_lampState = on;
        GraphView? view = ById<GraphView>(section, "states-graph");
        Label? said = ById<Label>(section, "states-said");
        WireGraph(m_states, section, "states", () => ShowLampState(view));
        ShowLampState(view);
        view?.SetOnNodeDoubleClick(chosen =>
        {
            GraphNodeInfo? info = m_states.Set.GetNode(chosen);
            if (info == null)
            {
                return;
            }

            m_lampState = chosen;
            ShowLampState(view);
            if (said != null)
            {
                said.Text = string.Create(
                    CultureInfo.InvariantCulture, $"The lamp is {info.Title}.");
            }
        });
    }

    // The active state and its transitions out, highlighted.
    private void ShowLampState(GraphView? view)
    {
        if (view == null)
        {
            return;
        }

        GraphNodeInfo? active = m_states!.Set.GetNode(m_lampState);
        if (active == null)
        {
            m_lampState = 0;
        }

        GraphId[] one = [m_lampState];
        view.SetHighlightedNodes((active != null) ? one : []);
        List<GraphId> leaving = [];
        foreach (GraphLinkInfo at in m_states.Set.State.Links)
        {
            if ((at.Kind == GraphLinkKind.Nodes) && (at.FromNode == m_lampState))
            {
                leaving.Add(at.Id);
            }
        }

        view.SetHighlightedLinks(leaving.ToArray());
    }

    // A node's template: its type, title and header colour.
    private static GraphNodeInfo GraphNode(string type, string title, Color header) =>
        new GraphNodeInfo
        {
            Type = type,
            Title = title,
            HeaderColor = header,
        };

    // A pin, its colour its type's (a colour's amber, a float's green); an output takes many links.
    private static void AddGraphPin(GraphNodeInfo node, string name, GraphPinDirection direction,
        string type)
    {
        GraphPinInfo pin = new GraphPinInfo(
            name, direction, type, direction == GraphPinDirection.Output)
        {
            TypeColor = (type == "color")
                ? new Color(0.95f, 0.72f, 0.3f, 1.0f)
                : new Color(0.55f, 0.85f, 0.45f, 1.0f),
        };

        node.AddPin(pin);
    }

    // A copy of `template` added at (x, y) with its own subtitle (empty: the template's); its id.
    private static GraphId PlaceNode(GraphSet graph, GraphNodeInfo template, float x, float y,
        string subtitle)
    {
        GraphNodeInfo info = new GraphNodeInfo();
        info.Set(template);
        info.Position = new Float2(x, y);
        if (subtitle.Length != 0)
        {
            info.Subtitle = subtitle;
        }

        return graph.AddNode(info);
    }

    private static void LinkPins(GraphSet graph, GraphId from, string output, GraphId to,
        string input)
    {
        GraphLinkInfo made = new GraphLinkInfo
        {
            FromNode = from,
            FromPin = graph.FindPin(from, output, GraphPinDirection.Output),
            ToNode = to,
            ToPin = graph.FindPin(to, input, GraphPinDirection.Input),
        };

        _ = graph.AddLink(made);
    }

    // A transition of the state machine: a link from node to node.
    private static void LinkNodes(GraphSet graph, GraphId from, GraphId to)
    {
        GraphLinkInfo made = new GraphLinkInfo
        {
            Kind = GraphLinkKind.Nodes,
            FromNode = from,
            ToNode = to,
        };

        _ = graph.AddLink(made);
    }

    // === Breadcrumbs ===

    // Two breadcrumb bars over an invented asset tree, a path not in it answered by a toast.
    private void FillCrumbs(Node section)
    {
        BreadcrumbBar? wide = ById<BreadcrumbBar>(section, "crumbs-bar");
        BreadcrumbBar? narrow = ById<BreadcrumbBar>(section, "crumbs-narrow");
        Label? said = ById<Label>(section, "crumbs-said");
        if ((wide == null) || (narrow == null))
        {
            return;
        }

        BreadcrumbBar[] bars = [wide, narrow];
        foreach (BreadcrumbBar bar in bars)
        {
            bar.SetOnNavigate(item => GoToCrumb(wide, narrow, said, item.Id));
            bar.SetOnChildren((item, children) =>
            {
                string at = item.Id;
                foreach (string path in CrumbFolders)
                {
                    if ((path.Length <= (at.Length + 1))
                        || !path.AsSpan(0, at.Length).SequenceEqual(at)
                        || (path[at.Length] != '/'))
                    {
                        continue;
                    }

                    string name = path[(at.Length + 1)..];

                    // A direct child.
                    if (name.IndexOf('/', StringComparison.Ordinal) < 0)
                    {
                        children.Add(new BreadcrumbItem(path, name, path));
                    }
                }
            });

            bar.SetSegmentDropTypes("asset");
            bar.SetOnSegmentDrop((item, payload, effect) =>
            {
                if (said != null)
                {
                    said.Text = string.Create(
                        CultureInfo.InvariantCulture,
                        $"Moved {payload.Label} into {item.Id}.");
                }
            });
        }

        wide.IsPathEditable = true;
        wide.SetOnPathSubmitted(typed =>
        {
            string path = typed.Trim();
            while ((path.Length > 1) && path.EndsWith('/'))
            {
                path = path[..^1];
            }

            if (CrumbFolderExists(path))
            {
                GoToCrumb(wide, narrow, said, path);
                return;
            }

            ToastRequest request = new ToastRequest
            {
                Severity = ToastSeverity.Warning,
                Title = "No such folder",
                Message = string.Create(
                    CultureInfo.InvariantCulture, $"{path} is not in the asset tree."),
                Key = "crumbs-path",
            };

            _ = m_toasts!.Post(request);
        });

        GoToCrumb(wide, narrow, said, "Content/Models/Characters/Fox");
        if (FindById(section, "crumbs-up") is Button up)
        {
            up.SetOnClick(() =>
            {
                if (wide.ItemCount > 1)
                {
                    GoToCrumb(wide, narrow, said, wide.ItemAt(wide.ItemCount - 2).Id);
                }
            });
        }

        Node? chip = FindById(section, "crumbs-chip");
        chip?.SetDragSource(request =>
        {
            request.Payload.Type = "asset";
            request.Payload.Label = "fox.glb";
            return true;
        });
    }

    // Both bars at `path`.
    private static void GoToCrumb(BreadcrumbBar wide, BreadcrumbBar narrow, Label? said,
        string path)
    {
        wide.SetPath(path);
        narrow.SetPath(path);
        if (said != null)
        {
            said.Text = string.Create(CultureInfo.InvariantCulture, $"In {path}.");
        }
    }

    private static bool CrumbFolderExists(string path)
    {
        foreach (string folder in CrumbFolders)
        {
            if (folder == path)
            {
                return true;
            }
        }

        return false;
    }

    // === Toasts ===

    // Buttons posting each kind of toast to the shell's host (the core's, over the whole window).
    private void FillToasts(Node section)
    {
        Label? toastSaid = ById<Label>(section, "toast-said");
        m_toasts!.SetOnPosted((id, card) =>
        {
            m_toastsPosted++;
            TellToasts(toastSaid);
        });

        m_toasts.SetOnDismissed((id, byUser) =>
        {
            if (byUser)
            {
                m_toastsClosed++;
            }

            TellToasts(toastSaid);
        });

        void OnButton(string id, System.Action click)
        {
            if (FindById(section, id) is Button found)
            {
                found.SetOnClick(click);
            }
        }

        OnButton(
            "toast-info",
            () => PostToast(ToastSeverity.Info, string.Empty, "Autosaved the scene."));
        OnButton("toast-success", () =>
        {
            ToastRequest request = new ToastRequest
            {
                Severity = ToastSeverity.Success,
                Title = "Exported",
                Message = "Town exported to Dist/Town.",
            };

            request.Actions.Add(new ToastAction("reveal", "Reveal", string.Empty));
            _ = m_toasts.Post(request, action =>
            {
                if (toastSaid != null)
                {
                    toastSaid.Text = "Revealed Dist/Town (the toast's action).";
                }
            });
        });

        OnButton(
            "toast-warning",
            () => PostToast(
                ToastSeverity.Warning,
                "Large textures",
                "3 textures are larger than 4096 pixels."));
        OnButton("toast-error", () =>
        {
            ToastRequest request = new ToastRequest
            {
                Severity = ToastSeverity.Error,
                Title = "Cook failed",
                Message = "Models/Fox.glb: the material [b]fur[/b] is missing.",
                Rich = true,
            };

            _ = m_toasts.Post(request);
        });

        OnButton("toast-repeat", () =>
        {
            ToastRequest request = new ToastRequest
            {
                Severity = ToastSeverity.Warning,
                Message = "Shader compiled with a warning.",
                Key = "shader",
            };

            _ = m_toasts.Post(request);
        });

        OnButton("toast-progress", () =>
        {
            m_cookPercent = (m_cookPercent >= 100) ? 20 : (m_cookPercent + 20);
            bool done = m_cookPercent >= 100;
            ToastRequest request = new ToastRequest
            {
                Severity = done ? ToastSeverity.Success : ToastSeverity.Info,
                Title = done ? "Cooked" : "Cooking",
                Key = "cook",
            };

            if (done)
            {
                request.Message = "Every asset is cooked.";
            }
            else
            {
                request.Message = string.Create(
                    CultureInfo.InvariantCulture,
                    $"{m_cookPercent}% of the assets, click again to go on.");

                // Until it is done.
                request.Duration = 0.0f;
            }

            _ = m_toasts.Post(request);
        });

        OnButton("toast-widget", () =>
        {
            Panel content = new Panel();
            content.EditLayoutStyle(s =>
            {
                s.Direction = FlexDirection.Column;
                s.RowGap = 6.0f;
            });

            Label label = new Label
            {
                Text = "Baking the lights of Town",
            };

            ProgressBar bar = new ProgressBar
            {
                Value = 0.6,
            };

            bar.AddClass("toast-progress");
            _ = content.AddChild(label);
            _ = content.AddChild(bar);
            content.AccessLabel = "Baking the lights of Town, 60 percent";
            ToastRequest request = new ToastRequest
            {
                Content = content,
            };

            _ = m_toasts.Post(request);
        });

        OnButton("toast-bare", () =>
        {
            Label banner = new Label
            {
                Text = "Achievement: First steps",
            };

            banner.AddClass("achievement");
            ToastRequest request = new ToastRequest
            {
                Content = banner,
                Bare = true,
                Announcement = "Achievement unlocked: First steps",
            };

            _ = m_toasts.Post(request);
        });

        OnButton("toast-thread", () =>
        {
            ToastHost host = m_toasts;
            Thread worker = new Thread(() =>
            {
                ToastRequest request = new ToastRequest
                {
                    Title = "From a worker",
                    Message = "Posted from another thread, shown on the GUI's next frame.",
                };

                host.PostFromAnyThread(request);
            });

            worker.Start();
            worker.Join();
        });

        OnButton("toast-clear", () => m_toasts.DismissAll());
    }

    private void PostToast(ToastSeverity severity, string title, string message)
    {
        ToastRequest request = new ToastRequest
        {
            Severity = severity,
            Title = title,
            Message = message,
        };

        _ = m_toasts!.Post(request);
    }

    private void TellToasts(Label? said)
    {
        if (said != null)
        {
            said.Text = string.Create(
                CultureInfo.InvariantCulture,
                $"{m_toastsPosted} posted, {m_toastsClosed} closed by you, {m_toasts!.ShownCount} showing, {m_toasts.WaitingCount} waiting.");
        }
    }
}
