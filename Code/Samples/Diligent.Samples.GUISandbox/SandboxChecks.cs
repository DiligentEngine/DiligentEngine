using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.GUI;
using Diligent.GUI.Testing;
using Diligent.Image.IO;
using Diligent.Imaging;
using CoreIO = Diligent.Core.IO;
using CoreMath = Diligent.Core.Math;

namespace Diligent.Samples.GUISandbox;

/// The sandbox's checks, each a command-line mode: --keys (typed and pointed input), --sweep and
/// --soak (every widget clicked, every page walked by keys and the pad), --mirror-audit (every page
/// laid out both ways), --image-tests (every page drawn offscreen and compared with its reference,
/// or written as its reference with --approve-images) and --bench (a page's frame cost by stage).
public partial class GUISandboxApp
{
    // === The image tests ===

    public const uint ImageWidth = 960;
    public const uint ImageHeight = 720;

    /// Frames on the fixed clock before a page's picture.
    public const int ImageFrames = 40;

    /// Where the references are, under the data folder.
    public const string ImageReferences = "Tests/GUI/Images";

    private readonly List<string> m_imagePages = [];

    // === The sweep, the soak and the mirror audit ===

    private readonly List<SweepStep> m_sweepSteps = [];

    /// What warned or erred while the sweep ran: a logger beside the application's.
    private readonly SweepLog m_sweepLog = new SweepLog();

    /// Frame times (ms) since the last row.
    private readonly List<float> m_soakFrames = [];

    private bool m_imageTests;

    /// Empty compares; "shared" or "backend" writes the references.
    private string m_approve = string.Empty;
    private string m_imageOut = "build/gui-images";
    private string m_backendName = "vulkan";
    private int m_imagePage;
    private int m_imageFrame;
    private uint m_imagesDone;
    private uint m_imageFailures;

    // === The bench ===

    private string m_benchPage = string.Empty;
    private uint m_benchFrames;
    private uint m_benchFrame;
    private double m_benchDraw;
    private double m_benchPrepare;
    private double m_benchGpu;
    private ulong m_benchVertices;
    private ulong m_benchCommands;
    private ulong m_benchDrawn;
    private ulong m_benchCulled;

    /// The damage's bounds, as a share of the window, summed over the frames.
    private double m_benchDamaged;

    private bool m_sweep;
    private bool m_sweepDone;
    private bool m_mirrorAudit;
    private bool m_mirrorAuditDone;
    private uint m_mirrorMisplaced;
    private int m_sweepNext;

    /// The application's logger while the sweep listens in beside it.
    private ILogger? m_outerLogger;
    private bool m_sweepListening;

    /// > 0: soaking, not sweeping once.
    private float m_soakSeconds;
    private string m_soakCsv = "gui-soak.csv";
    private float m_soakStart = -1.0f;
    private float m_soakNextRow;
    private bool m_soakWriting;

    /// The image tests and the bench draw offscreen on a fixed clock: the window shows nothing.
    private bool DrawsOffscreen => m_imageTests || (m_benchPage.Length != 0);

    // === Setters for the command line ===

    /// --sweep: every page, each widget hovered, clicked and right-clicked, and each page walked by
    /// keys and the pad, one step a frame, each printed first (a crash's last line names its
    /// widget); then exit, failing if anything warned or erred while it ran.
    public void SetSweep(bool sweep) => m_sweep = sweep;

    /// --mirror-audit: each page laid out left to right and then right to left, in one language
    /// (its text measures the same both ways); every widget must stand at the mirror of its left to
    /// right place within the page. Prints each that does not; exits 1 if any did.
    public void SetMirrorAudit(bool on) => m_mirrorAudit = on;

    /// --soak &lt;minutes&gt; [--soak-csv &lt;path&gt;]: the sweep's steps over and over for that
    /// long, a CSV row every ten seconds (frame time percentiles, resident memory).
    public void SetSoak(float minutes)
    {
        m_soakSeconds = CoreMath.Max(0.0f, minutes) * 60.0f;
        m_sweep = m_soakSeconds > 0.0f;
    }

    public void SetSoakCsv(string path) => m_soakCsv = path;

    /// --image-tests: each page drawn offscreen at a fixed size on a fixed clock, compared with its
    /// reference; --approve-images writes the pictures as the references instead.
    public void SetImageTests(bool on) => m_imageTests = on;

    /// "shared": the references every backend compares with; "backend": this backend's own.
    public void SetApproveImages(string how)
    {
        m_imageTests = true;
        m_approve = how;
    }

    public void SetImageOut(string directory) => m_imageOut = directory;

    /// --bench &lt;page&gt; [frames]: the page drawn offscreen at the image tests' size, its title's
    /// text changed each frame (the smallest change a frame can carry), and the frames' average
    /// cost printed by stage: the GUI's draw, the renderer's prepare, the GPU's work.
    public void SetBench(string page, uint frames)
    {
        m_benchPage = page;
        m_benchFrames = System.Math.Max(frames, 1u);
    }

    public void SetBackendName(string name) => m_backendName = name;

    /// What Main returns: a check's verdict (77, skipped, when no device came up), else the run's.
    public int ImageExitCode(int runCode)
    {
        if (m_mirrorAudit)
        {
            return m_mirrorAuditDone ? ((m_mirrorMisplaced == 0) ? 0 : 1) : 77;
        }

        if (!m_imageTests)
        {
            return m_sweep ? SweepExitCode() : runCode;
        }

        if (m_imagesDone == 0)
        {
            return 77;
        }

        return (m_imageFailures == 0) ? 0 : 1;
    }

    /// The sweep's verdict: 77 (skipped) when it never ran (no device), else whether anything
    /// warned.
    public int SweepExitCode()
    {
        if (!m_sweepDone)
        {
            return 77;
        }

        if (m_sweepLog.Problems != 0)
        {
            Console.WriteLine(string.Create(
                CultureInfo.InvariantCulture,
                $"GUISandbox sweep: {m_sweepLog.Problems} warnings or errors"));
        }

        return (m_sweepLog.Problems == 0) ? 0 : 1;
    }

    /// The widgets under `node` a sweep visits: shown, sized, in the tree's order.
    private static void CollectSweep(Node node, List<Node> outNodes)
    {
        if (!node.Visible)
        {
            return;
        }

        if ((node.Size.X > 0.0f) && (node.Size.Y > 0.0f) && (node is UIWidget))
        {
            outNodes.Add(node);
        }

        for (int i = 0; i < node.ChildCount; i++)
        {
            Node? child = node.GetChildAt(i);
            if (child != null)
            {
                CollectSweep(child, outNodes);
            }
        }
    }

    /// One of the two fingers of a gesture at `t` (0 to 1) of its way, on `side` (-1 or 1).
    private static Float2 Finger(Float2 at, Float2 by, float half, float spread, float turn,
        float t, float side)
    {
        float reach = half * (1.0f + ((spread - 1.0f) * t)) * side;
        return new Float2(
            at.X + (by.X * t) + (reach * CoreMath.Cos(turn * t)),
            at.Y + (by.Y * t) + (reach * CoreMath.Sin(turn * t)));
    }

    /// A node's debug name, which the Beef appended to a String the caller owned.
    private static string DebugNameOf(Node node)
    {
        StringBuilder text = new StringBuilder();
        node.DebugName(text);
        return text.ToString();
    }

    /// The process's resident memory in MiB.
    private static double ResidentMiB() =>
        Environment.WorkingSet / (1024.0 * 1024.0);

    /// The sorted frame times' value `share` of the way up.
    private static float Percentile(List<float> sorted, float share) =>
        sorted[System.Math.Min(sorted.Count - 1, (int)(share * sorted.Count))];

    /// The widgets a mirror audit checks: shown and sized, outside what is placed physically on
    /// purpose (a dock's sides, a popup or a window at a point, a canvas's children at theirs; what
    /// a window or a canvas's child holds is checked), what runs one way whatever the page (a
    /// direction set on it) and an item view's rows, which it recycles from item to item (the unit
    /// tests check theirs).
    private static void CollectMirrored(Node node, List<Node> outNodes, bool placed = false)
    {
        if (!node.Visible || !node.Displayed || node.InTopLayer)
        {
            return;
        }

        if (!placed && (node.Size.X > 0.0f) && (node.Size.Y > 0.0f) && (node is UIWidget)
            && (node is not Window))
        {
            outNodes.Add(node);
        }

        if ((node.LayoutStyle.Kind == Display.Dock) || (node is ItemView))
        {
            return;
        }

        for (int i = 0; i < node.ChildCount; i++)
        {
            Node? child = node.GetChildAt(i);
            if (child == null)
            {
                continue;
            }

            // The page's own direction is the audit's.
            Node.LayoutDirection direction = child.GetLayoutDirection();
            if ((direction != Node.LayoutDirection.LeftToRight)
                && (direction != Node.LayoutDirection.RightToLeft))
            {
                CollectMirrored(child, outNodes, node.PlacesChildren);
            }
        }
    }

    // === --keys ===

    /// --keys: the named keystrokes, one every 15 frames once the GUI is up.
    private void TypeKeys(SceneRoot root)
    {
        if ((m_keys.Length == 0) || (m_frames < 10) || (((m_frames - 10) % 15) != 0))
        {
            return;
        }

        // The Beef split with the GUI's SplitTopLevel, which is internal to the module here: a
        // --keys step holds no brackets, so a plain split on spaces says the same thing.
        List<string> keys = [.. m_keys.Split(' ', StringSplitOptions.RemoveEmptyEntries)];
        int index = (int)((m_frames - 10) / 15);
        if (index >= keys.Count)
        {
            return;
        }

        // Pointer steps (logical units, as a screenshot is): click:x,y rclick:x,y move:x,y
        // down:x,y up:x,y, and two fingers' pinch:, turn: and pan2:; or at the middle of what a
        // selector or a text finds: click:#ok, click:text=Show, move:text~=Sett (no spaces: a step
        // ends at one).
        string step = keys[index];
        int colon = step.IndexOf(':', StringComparison.Ordinal);
        if (colon >= 0)
        {
            string verb = step[..colon];
            string place = step[(colon + 1)..];
            int comma = place.IndexOf(',', StringComparison.Ordinal);
            float scale = root.DisplayScale;
            string xText = (comma >= 0) ? place[..comma] : place;
            string yText = (comma >= 0) ? place[(comma + 1)..] : string.Empty;
            _ = float.TryParse(xText, CultureInfo.InvariantCulture, out float x);
            _ = float.TryParse(yText, CultureInfo.InvariantCulture, out float y);
            Float2 at = new Float2(x * scale, y * scale);
            bool numeric = (place.Length != 0) && (char.IsDigit(place[0]) || (place[0] == '-'));
            if (!numeric)
            {
                List<Node> found = [];
                Finder.Parse(place).All(root, found);
                if (found.Count == 0)
                {
                    Console.WriteLine(string.Create(
                        CultureInfo.InvariantCulture,
                        $"GUISandbox: --keys: {place} found nothing"));
                    return;
                }

                Rect bounds = found[0].ScreenBounds;
                at = new Float2(
                    bounds.X + (bounds.Width * 0.5f), bounds.Y + (bounds.Height * 0.5f));
            }

            EventDispatcher d = root.EventDispatcher!;
            if (verb == "move")
            {
                _ = d.InjectMouseMove(at);
            }
            else if (verb == "down")
            {
                _ = d.InjectMouseDown(at, MouseButton.Left);
            }
            else if (verb == "up")
            {
                _ = d.InjectMouseUp(at, MouseButton.Left);
            }
            else if ((verb == "click") || (verb == "rclick"))
            {
                MouseButton button = (verb == "click") ? MouseButton.Left : MouseButton.Right;
                _ = d.InjectMouseMove(at);
                _ = d.InjectMouseDown(at, button);
                _ = d.InjectMouseUp(at, button);
            }
            else if ((verb == "pinch") || (verb == "turn") || (verb == "pan2"))
            {
                // Two fingers about it: pinch spreads them from 100 to 200 apart, turn turns them a
                // quarter, pan2 moves them together 60 across and 30 down (logical units).
                float half = 50.0f * scale;
                float spread = (verb == "pinch") ? 2.0f : 1.0f;
                float turn = (verb == "turn") ? (CoreMath.Pi * 0.5f) : 0.0f;
                Float2 by = (verb == "pan2")
                    ? new Float2(60.0f * scale, 30.0f * scale)
                    : new Float2(0.0f, 0.0f);
                _ = d.InjectTouchDown(1, Finger(at, by, half, spread, turn, 0.0f, -1.0f));
                _ = d.InjectTouchDown(2, Finger(at, by, half, spread, turn, 0.0f, 1.0f));
                for (int i = 1; i <= 8; i++)
                {
                    float t = i / 8.0f;
                    _ = d.InjectTouchMove(1, Finger(at, by, half, spread, turn, t, -1.0f));
                    _ = d.InjectTouchMove(2, Finger(at, by, half, spread, turn, t, 1.0f));
                }

                _ = d.InjectTouchUp(2, Finger(at, by, half, spread, turn, 1.0f, 1.0f));
                _ = d.InjectTouchUp(1, Finger(at, by, half, spread, turn, 1.0f, -1.0f));
            }

            return;
        }

        Keystroke? parsed = Keys.ParseKeystroke(step);
        if (parsed.HasValue)
        {
            Keystroke stroke = parsed.Value;
            if (stroke.Pad)
            {
                root.EventDispatcher!.InjectPadButton((PadButton)stroke.Code);
            }
            else
            {
                _ = root.EventDispatcher!.InjectKeyDown(stroke.Code, stroke.Modifiers);
            }
        }
    }

    // === The sweep and the soak ===

    /// From here on a warning fails the sweep: its logger listens beside the application's.
    ///
    /// WHERE THE BEEF SAID WHO OWNED THE LOGGER, the composite is detached rather than shut down:
    /// `InitGlobalLogger` took an `owns` flag, and C#'s `GlobalLogger.Init` disposes what it
    /// replaces while `CompositeLogger.Dispose` disposes its children. Detaching hands the
    /// composite back undisposed, so the application's own logger survives the sweep.
    private void ListenForProblems()
    {
        if (m_sweepListening)
        {
            return;
        }

        m_outerLogger = GlobalLogger.Detach();
        CompositeLogger composite = new CompositeLogger(LogLevel.Warning, "GUISandbox");

        // Not owned: given back when the sweep ends.
        composite.Add(m_outerLogger);
        composite.Add(m_sweepLog);
        GlobalLogger.Init(composite);
        m_sweepListening = true;
    }

    /// The application's logger back as it was.
    private void StopListeningForProblems()
    {
        if (!m_sweepListening)
        {
            return;
        }

        // The composite, undisposed: it holds the application's logger.
        _ = GlobalLogger.Detach();
        if (m_outerLogger != null)
        {
            GlobalLogger.Init(m_outerLogger);
        }

        m_outerLogger = null;
        m_sweepListening = false;
    }

    private void Sweep()
    {
        if (m_frames < 10)
        {
            return;
        }

        if ((m_sweepSteps.Count == 0) && (m_sweepNext == 0))
        {
            // Plan it: each page shown in turn, its widgets' centres as they lie once shown.
            foreach (Page page in m_pages)
            {
                if (page.Id == "stress")
                {
                    // Thousands of widgets: a smoke test of every one would take minutes.
                    continue;
                }

                ShowPage(page.Id);
                m_root!.UpdateLayout();
                List<Node> nodes = [];
                CollectSweep(page.Node!, nodes);
                foreach (Node node in nodes)
                {
                    Rect bounds = node.ScreenBounds;
                    if ((bounds.Y + (bounds.Height * 0.5f)) > m_height)
                    {
                        // Below the fold.
                        continue;
                    }

                    m_sweepSteps.Add(new SweepStep
                    {
                        Page = page.Id,
                        At = new Float2(
                            bounds.X + (bounds.Width * 0.5f),
                            bounds.Y + (bounds.Height * 0.5f)),
                        What = DebugNameOf(node),
                    });
                }

                m_sweepSteps.Add(new SweepStep
                {
                    Page = page.Id,
                    Keys = true,
                    What = "keys and pad",
                });
            }

            ShowPage(m_startPage);
            m_sweepSteps.Add(new SweepStep
            {
                Menu = true,
                What = "open the game menu",
            });

            Console.WriteLine(string.Create(
                CultureInfo.InvariantCulture,
                $"GUISandbox sweep: {m_sweepSteps.Count} steps"));
            ListenForProblems();
        }

        if ((m_soakSeconds > 0.0f) && (m_sweepNext >= m_sweepSteps.Count)
            && ((m_totalTime - m_soakStart) < m_soakSeconds))
        {
            // Soaking: round again.
            m_sweepNext = 0;
        }

        if (m_sweepNext >= m_sweepSteps.Count)
        {
            StopListeningForProblems();
            m_sweepDone = true;
            Console.WriteLine("GUISandbox sweep: done");
            Exit();
            return;
        }

        SweepStep step = m_sweepSteps[m_sweepNext++];
        Console.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"GUISandbox sweep {m_sweepNext}: {step.Page} {step.What} at {step.At.X:F0}, {step.At.Y:F0}"));
        if (step.Menu)
        {
            OpenMenu();
            return;
        }

        if (step.Page != m_current)
        {
            ShowPage(step.Page);
        }

        if (step.Keys)
        {
            // Through the page by Tab, the arrows and the pad: what a keyboard or pad player
            // reaches.
            EventDispatcher keys = m_root!.EventDispatcher!;
            KeyCode[] codes =
            [
                KeyCode.Tab,
                KeyCode.Tab,
                KeyCode.Down,
                KeyCode.Right,
                KeyCode.Up,
                KeyCode.Left,
                KeyCode.Space,
            ];

            foreach (KeyCode code in codes)
            {
                _ = keys.InjectKeyDown((uint)code);
                _ = keys.InjectKeyUp((uint)code);
            }

            keys.InjectPadButton(PadButton.South);
            keys.InjectPadButton(PadButton.East);
            _ = keys.InjectKeyDown((uint)KeyCode.Escape);
            return;
        }

        // Device pixels: the root's transform maps them (its display scale).
        Float2 at = new Float2(
            step.At.X * m_root!.DisplayScale, step.At.Y * m_root.DisplayScale);
        EventDispatcher d = m_root.EventDispatcher!;
        _ = d.InjectMouseMove(at);
        _ = d.InjectMouseDown(at, MouseButton.Left);
        _ = d.InjectMouseUp(at, MouseButton.Left);
        _ = d.InjectMouseDown(at, MouseButton.Right);
        _ = d.InjectMouseUp(at, MouseButton.Right);

        // Close what a click opened.
        _ = d.InjectKeyDown((uint)KeyCode.Escape);
    }

    private void SoakFrame()
    {
        if (m_soakStart < 0.0f)
        {
            m_soakStart = m_totalTime;
            m_soakNextRow = m_totalTime + 10.0f;
            m_soakWriting = CoreIO.FileSystem.WriteFile(
                m_soakCsv,
                Encoding.UTF8.GetBytes(
                    "seconds,frames,p50_ms,p95_ms,p99_ms,resident_mib\n")).IsOk;
            Console.WriteLine(string.Create(
                CultureInfo.InvariantCulture,
                $"GUISandbox soak: {m_soakSeconds / 60.0f:F1} minutes, rows in {m_soakCsv}"));
        }

        m_soakFrames.Add(m_deltaTime * 1000.0f);
        if ((m_totalTime < m_soakNextRow) || (m_soakFrames.Count == 0))
        {
            return;
        }

        m_soakNextRow += 10.0f;
        List<float> sorted = [.. m_soakFrames];
        sorted.Sort();
        float p50 = Percentile(sorted, 0.5f);
        float p95 = Percentile(sorted, 0.95f);
        float p99 = Percentile(sorted, 0.99f);
        double resident = ResidentMiB();
        Console.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"GUISandbox soak {m_totalTime - m_soakStart:F0}s: p50 {p50:F2} ms, p95 {p95:F2} ms, p99 {p99:F2} ms, {resident:F1} MiB resident"));
        if (m_soakWriting)
        {
            string row = string.Create(
                CultureInfo.InvariantCulture,
                $"{m_totalTime - m_soakStart:F1},{sorted.Count},{p50:F3},{p95:F3},{p99:F3},{resident:F2}\n");

            // A row at a time: a crash keeps the rows before it. Core's file system writes
            // whole files, so the append is the framework's.
            File.AppendAllText(m_soakCsv, row);
        }

        m_soakFrames.Clear();
        if ((m_totalTime - m_soakStart) >= m_soakSeconds)
        {
            m_soakWriting = false;
        }
    }

    // === The mirror audit ===

    /// Styled and laid out as a frame would, without drawing.
    private void Settle()
    {
        LayOutShell();
        m_gui!.Update(TimeSpan.FromTicks(TimeSpan.TicksPerSecond / 60));
        m_styles!.MediaContext = m_root!.MediaContext;
        m_styles.ApplyTree(m_root);
        m_root.UpdateLayout();
    }

    private void MirrorAudit()
    {
        // Each widget's layout box within its parent (before its own transform, which CSS keeps
        // physical, and its parent's scroll): in right to left, at the mirror of where it was.
        uint widgets = 0;
        foreach (Page page in m_pages)
        {
            if ((page.Id == "stress") || (page.Id == "motion"))
            {
                // Thousands of widgets all alike; things on the move.
                continue;
            }

            ShowPage(page.Id);
            page.Node!.SetLayoutDirection(Node.LayoutDirection.LeftToRight);
            for (int i = 0; i < 3; i++)
            {
                // Rows measured once styled, a frame on.
                Settle();
            }

            List<Node> nodes = [];
            CollectMirrored(page.Node, nodes);
            List<Placed> before = [];
            foreach (Node node in nodes)
            {
                if ((node != page.Node) && (node.Parent != null))
                {
                    before.Add(new Placed(node, node.Position, node.Size));
                }
            }

            page.Node.SetLayoutDirection(Node.LayoutDirection.RightToLeft);
            for (int i = 0; i < 3; i++)
            {
                Settle();
            }

            foreach (Placed p in before)
            {
                widgets++;
                Float2 at = p.Node.Position;
                float want = p.Node.Parent!.Size.X - p.At.X - p.Size.X;
                if ((CoreMath.Abs(at.X - want) <= 1.0f)
                    && (CoreMath.Abs(p.Node.Size.X - p.Size.X) <= 1.0f)
                    && (CoreMath.Abs(at.Y - p.At.Y) <= 1.0f))
                {
                    continue;
                }

                m_mirrorMisplaced++;
                string what = DebugNameOf(p.Node);
                if (p.Node is Label label)
                {
                    what += string.Create(
                        CultureInfo.InvariantCulture,
                        $" \"{label.Text[..System.Math.Min(label.Text.Length, 24)]}\"");
                }

                Console.WriteLine(string.Create(
                    CultureInfo.InvariantCulture,
                    $"GUISandbox mirror: {page.Id} {what} in {DebugNameOf(p.Node.Parent)} at x {at.X:F1}, wanted {want:F1} (left to right {p.At.X:F1}, {p.Size.X:F1} wide; y {at.Y:F1} from {p.At.Y:F1})"));
            }

            page.Node.SetLayoutDirection(Node.LayoutDirection.Inherit);
        }

        ShowPage(m_startPage);
        Console.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"GUISandbox mirror: {widgets} widgets, {m_mirrorMisplaced} misplaced"));
        m_mirrorAuditDone = true;
        Exit();
    }

    // === The image tests ===

    /// The image tests: each page shown, run on a fixed clock at a fixed size and scale 1, drawn
    /// offscreen and read back through the RHI, so the backend in use is the one tested; the
    /// picture goes to --image-out, and is compared with its reference under Data/Tests/GUI/Images:
    /// its own backend's when there is one, else the one the backends share. A miss writes a diff
    /// beside the picture. --approve-images writes the shared reference (or, with "backend", this
    /// backend's own), which is for after the user has looked at the pictures: the references are
    /// pictures this engine drew.
    private void RunImageTests()
    {
        if ((m_imagePages.Count == 0) && (m_imagePage == 0))
        {
            foreach (Page page in m_pages)
            {
                if (page.Id == "stress")
                {
                    // Its numbers are the machine's.
                    continue;
                }

                m_imagePages.Add(page.Id);
                if (page.Id == "language")
                {
                    // And right to left, in Arabic.
                    m_imagePages.Add("language@ar");
                }
            }

            if ((m_offscreen == null) || !m_offscreen.IsReady)
            {
                Console.WriteLine("GUISandbox: image tests: no offscreen target");
                Exit();
                return;
            }

            _ = CoreIO.FileSystem.CreateDirectory(m_imageOut);
        }

        if (m_imagePage >= m_imagePages.Count)
        {
            Console.WriteLine(string.Create(
                CultureInfo.InvariantCulture,
                $"GUISandbox: image tests on {m_backendName}: {m_imagesDone} pictures, {m_imageFailures} failed"));
            Exit();
            return;
        }

        // "<page>@<language>": the page in that language; any other in English. Pictured as
        // <page>.<language>.
        string entry = m_imagePages[m_imagePage];
        int at = entry.LastIndexOf('@');
        bool another = at >= 0;
        string pageId = another ? entry[..at] : entry;
        string language = another ? entry[(at + 1)..] : "en";
        string id = another
            ? string.Create(CultureInfo.InvariantCulture, $"{pageId}.{language}")
            : entry;
        if (m_imageFrame == 0)
        {
            if ((m_localization.Language != language)
                || m_localization.Pseudolocalization.Enabled)
            {
                SetLanguage(language);
            }

            ShowPage(pageId);
        }

        // A fixed size and scale and a fixed clock: the same frames on every machine.
        m_root!.DisplayScale = 1.0f;
        m_root.ViewportSize = new Float2(ImageWidth, ImageHeight);
        Settle();
        if (++m_imageFrame < ImageFrames)
        {
            return;
        }

        m_imageFrame = 0;
        m_imagePage++;

        string name = string.Create(CultureInfo.InvariantCulture, $"{id}.{m_backendName}");
        string picturePath = string.Create(
            CultureInfo.InvariantCulture, $"{m_imageOut}/{name}.png");
        Diligent.Imaging.Image picture = new Diligent.Imaging.Image();

        // A frame first, uncaptured, when a picture is waiting to be baked: the capture shows the
        // page as every frame after its first does.
        if (m_guiHost!.Baker is GpuPictureBaker baker)
        {
            ulong bakes = baker.Generation;
            _ = m_offscreen!.Draw(m_root);
            if (baker.Generation != bakes)
            {
                // The root redraws from the bakes.
                m_root.NeedsFrame();
            }
        }

        if (!m_offscreen!.Picture(m_root, picturePath, picture))
        {
            Console.WriteLine(string.Create(
                CultureInfo.InvariantCulture,
                $"GUISandbox: image {name}: could not be drawn"));
            m_imageFailures++;
            return;
        }

        m_imagesDone++;
        string shared = DataFile(
            string.Create(CultureInfo.InvariantCulture, $"{ImageReferences}/{id}.png"));
        string own = DataFile(
            string.Create(CultureInfo.InvariantCulture, $"{ImageReferences}/{name}.png"));
        if (m_approve.Length != 0)
        {
            string to = (m_approve == "backend") ? own : shared;
            _ = CoreIO.FileSystem.CreateDirectory(DataFile(ImageReferences));
            bool saved = ImageIO.SaveImage(picture, to, ImageFileFormat.PNG).IsOk;
            Console.WriteLine(string.Create(
                CultureInfo.InvariantCulture,
                $"GUISandbox: image {name}: {(saved ? "approved as" : "could not write")} {to}"));
            if (!saved)
            {
                m_imageFailures++;
            }

            return;
        }

        string referencePath = CoreIO.FileSystem.FileExists(own) ? own : shared;
        Diligent.Imaging.Image reference = new Diligent.Imaging.Image();
        if (!CoreIO.FileSystem.FileExists(referencePath)
            || ImageIO.LoadImage(referencePath, reference).IsError)
        {
            Console.WriteLine(string.Create(
                CultureInfo.InvariantCulture,
                $"GUISandbox: image {name}: FAIL, no reference (look at {picturePath}, then --approve-images)"));
            m_imageFailures++;
            return;
        }

        ImageData rgba = reference.ConvertFormat(PixelFormat.RGBA8);
        Diligent.Imaging.Image diff = new Diligent.Imaging.Image();
        ImageComparison result = Diligent.GUI.Testing.Pictures.CompareImages(
            picture, rgba, 8, 0.001, diff);
        if (result.Matches)
        {
            Console.WriteLine(string.Create(
                CultureInfo.InvariantCulture,
                $"GUISandbox: image {name}: ok ({result.Differing} pixels past 8, largest difference {result.LargestDelta})"));
            return;
        }

        m_imageFailures++;
        string diffPath = string.Create(
            CultureInfo.InvariantCulture, $"{m_imageOut}/{name}.diff.png");
        if (result.SameSize)
        {
            _ = ImageIO.SaveImage(diff, diffPath, ImageFileFormat.PNG);
        }

        Console.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"GUISandbox: image {name}: FAIL against {referencePath}: {(result.SameSize ? "" : "not the same size; ")}{result.Differing} of {result.Pixels} pixels past 8 (largest {result.LargestDelta}); see {diffPath}"));
    }

    // === The bench ===

    /// The bench: settle the page, then time frames that each change the page title's text.
    private void RunBench()
    {
        const uint Settles = 30;
        if (m_benchFrame == 0)
        {
            if ((m_offscreen == null) || !m_offscreen.IsReady)
            {
                Console.WriteLine("GUISandbox: bench: no offscreen target");
                Exit();
                return;
            }

            ShowPage(m_benchPage);
        }

        m_root!.DisplayScale = 1.0f;
        m_root.ViewportSize = new Float2(ImageWidth, ImageHeight);
        uint measured = (m_benchFrame >= Settles) ? (m_benchFrame - Settles) : 0;
        if (m_benchFrame >= Settles)
        {
            foreach (Page page in m_pages)
            {
                if ((page.Id != m_benchPage) || (page.Node == null)
                    || (page.Node.ChildCount == 0))
                {
                    continue;
                }

                // The page's title.
                if (page.Node.GetChildAt(0) is Label title)
                {
                    title.Text = string.Create(
                        CultureInfo.InvariantCulture, $"{m_benchPage} {measured}");
                }
            }
        }

        Settle();
        if (!m_offscreen!.Draw(m_root, out GuiOffscreen.Times times))
        {
            Console.WriteLine("GUISandbox: bench: a frame could not be drawn");
            Exit();
            return;
        }

        if (m_benchFrame++ < Settles)
        {
            return;
        }

        FrameStats stats = m_root.LastFrameStats;
        m_benchDraw += stats.DrawMs;
        m_benchPrepare += times.Prepare;
        m_benchGpu += times.Gpu;
        m_benchVertices += stats.Vertices;
        m_benchCommands += stats.Commands;
        m_benchDrawn += stats.NodesDrawn;
        m_benchCulled += stats.NodesCulled;
        Rect damage = m_root.LastDamageBounds;
        m_benchDamaged += (double)(damage.Width * damage.Height) / (ImageWidth * ImageHeight);
        if ((measured + 1) < m_benchFrames)
        {
            return;
        }

        double n = m_benchFrames;
        Console.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"GUISandbox bench {m_benchPage} on {m_backendName}, {m_benchFrames} frames, {ImageWidth}x{ImageHeight}, each changing one label: draw {m_benchDraw / n:F3} ms, prepare {m_benchPrepare / n:F3} ms, gpu+wait {m_benchGpu / n:F3} ms; {m_benchDrawn / n:F0} nodes drawn, {m_benchCulled / n:F0} culled, {m_benchVertices / n:F0} vertices, {m_benchCommands / n:F0} commands; damage {100.0 * m_benchDamaged / n:F1}% of the window"));
        Exit();
    }

    /// A step of the sweep: a page to show first (empty: none), or the page walked by Tab, the
    /// arrows and the pad instead of a click at a point.
    ///
    /// WHAT WENT WITH THE SCRIPTING: the Beef's last step opened the game menu, which is a script's
    /// screen; the sweep ends with the pages here.
    private sealed class SweepStep
    {
        public string Page { get; set; } = string.Empty;

        public bool Keys { get; set; }

        /// The game menu opened, the sweep's last step.
        public bool Menu { get; set; }

        public Float2 At { get; set; }

        public string What { get; set; } = string.Empty;
    }

    /// A widget's layout box within its parent before the page turned right to left.
    private readonly struct Placed
    {
        public Placed(Node node, Float2 at, Float2 size)
        {
            Node = node;
            At = at;
            Size = size;
        }

        public Node Node { get; }

        public Float2 At { get; }

        public Float2 Size { get; }
    }
}
