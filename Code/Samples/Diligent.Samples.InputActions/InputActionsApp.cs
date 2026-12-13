using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Engine.Input;
using Diligent.Graphics;
using Diligent.Input;
using Diligent.Input.Resource;
using Diligent.Runtime;
using Diligent.Runtime.Client;
using Diligent.Shell;
using Diligent.VFS;
using Diligent.Xml.Serialization;
using Imgui;
using static CImGui.CImGuiNative;
using static Diligent.Core.IO.FileSystem;
using static Diligent.Core.SystemPaths;

namespace Diligent.Samples.InputActions;

/// The whole input stack in one application: named actions over three device families, an
/// exclusive menu set, the smoothing processors, the time scale, a rebind overlay persisted to
/// the user settings file, and the touch regions drawn where they are.
///
/// The moving square is the window's CLEAR COLOUR, position mapped to colour. Nothing here is
/// about drawing: the colour is just somewhere to put the numbers.
public sealed class InputActionsApp : IApplication, IDisposable
{
    /// The process's plugins (Dear ImGui), and what this app offers them: a bare IApplication
    /// makes its own host, as a DefaultApplication's CreatePluginHost would.
    private readonly ClientServices m_clientServices = new ClientServices();

    /// The user's rebinds live in the settings store, which owns the section.
    private readonly Diligent.Settings.Settings m_store =
        new Diligent.Settings.Settings();

    private InputSubsystem? m_input;
    private PluginHost? m_plugins;

    /// The pristine defaults, kept UNTOUCHED so a reset has something to go back to.
    private InputMap? m_asset;

    private ActionRef m_move;
    private ActionRef m_jump;
    private ActionRef m_confirm;

    /// The action being rebound, empty when nothing is being captured.
    private string m_capturing = string.Empty;
    private CaptureFilter m_captureFilter = new CaptureFilter();

    private float m_x = 0.5f;
    private float m_y = 0.5f;

    /// OWNED: this sample is a bare IApplication, so it finds the data root itself rather than
    /// taking one a DefaultApplication resolved.
    private NativeFileSystem? m_dataMount;

    private InputBindingOverrides Overlay => m_store.Section<InputBindingOverrides>();

    public void Configure(IApplicationHost host)
    {
        ArgumentNullException.ThrowIfNull(host);

        m_dataMount = new NativeFileSystem(DataRoot.FindDataRoot());
        m_input = new InputSubsystem(host.Shell?.Input);
        host.Subsystems.RegisterSubsystem<InputSubsystem>(m_input);

        // Dear ImGui is a plugin: it adds its own subsystem from the host and the data mount.
        m_clientServices.Host = host;
        m_clientServices.Data = m_dataMount;
        m_plugins = new PluginHost(host.Subsystems, HostRole.Player,
            Diligent.Engine.Project.EngineVersion.Version);
        _ = m_plugins.Provide(m_clientServices);
        _ = m_plugins.AddRegistered();
        m_plugins.Load(["imgui"], new PluginLoadReport());
    }

    /// The plugins come out before the subsystems they added to go.
    public void OnShutdown(IApplicationHost host) => m_plugins?.Unload();

    public void OnStartup(IApplicationHost host)
    {
        // The overrides section is read back by TYPE, so the table has to know it first.
        InputResources.RegisterAll();

        m_asset = DefaultInputMap.Create();
        LoadOverlay();
        ApplyEffectiveMap();

        Console.WriteLine("InputActions: WASD, a stick or a touch drives the clear colour;");
        Console.WriteLine("  the panel has rebinding, the time scale, and the menu toggle.");
    }

    public void OnUpdate(IApplicationHost host, float deltaTime)
    {
        ArgumentNullException.ThrowIfNull(host);

        ActionRuntime actions = m_input!.Runtime;
        IInputManager? shellInput = host.Shell?.Input;

        ImguiSubsystem? gui = host.Subsystems.GetSubsystem<ImguiSubsystem>();
        if (gui != null)
        {
            gui.NewFrame(shellInput, deltaTime);
            DrawDebugPanel(host);
            DrawTouchOverlay(host);
        }

        UpdateCapture(shellInput);

        Float2 move = actions.Value2D(m_move);
        m_x = System.Math.Clamp(m_x + (move.X * deltaTime * 0.6f), 0.0f, 1.0f);
        m_y = System.Math.Clamp(m_y + (move.Y * deltaTime * 0.6f), 0.0f, 1.0f);

        if (actions.WasPressed(m_jump))
        {
            Console.WriteLine("InputActions: Jump!");
        }

        if (actions.WasPressed(m_confirm))
        {
            Console.WriteLine("InputActions: Confirm.");
        }
    }

    public void OnRenderWindow(IApplicationHost host, ref FrameContext frame)
    {
        ArgumentNullException.ThrowIfNull(host);

        frame.Clear(0.1f + (0.8f * m_x), 0.1f + (0.8f * m_y), 0.25f, 1.0f);
        host.Subsystems.GetSubsystem<ImguiSubsystem>()?.Render(ref frame);
    }

    /// Nothing here owns an unmanaged handle: the subsystem and the mount are managed, as the
    /// port's own are, so this is here for the `using` in Main and does nothing else.
    public void Dispose()
    {
    }

    /// Capture started from the panel: the FIRST matching input wins, and Escape cancels.
    private void UpdateCapture(IInputManager? shellInput)
    {
        if ((m_capturing.Length == 0) || (shellInput == null))
        {
            return;
        }

        if (shellInput.Keyboard.IsKeyPressed(KeyCode.Escape))
        {
            m_capturing = string.Empty;
            return;
        }

        ShellInputSource devices = new ShellInputSource(shellInput);
        if (!BindingCapture.Capture(devices, m_captureFilter, out Binding captured))
        {
            return;
        }

        // A REPLACEMENT rather than an addition: rebinding means these are the keys now.
        Overlay.Set("Gameplay", m_capturing, [captured]);
        m_capturing = string.Empty;
        SaveOverlay();
        ApplyEffectiveMap();
    }

    /// The effective map is the pristine asset with the user's overlay laid over it, rebuilt
    /// from scratch every time: applying an overlay to an already overlaid map would compound.
    private void ApplyEffectiveMap()
    {
        InputMap effective = new InputMap();
        m_asset!.CopyTo(effective);
        Overlay.ApplyTo(effective);

        // The runtime keeps its own copy.
        m_input!.SetMap(effective);
        m_move = m_input.Runtime.Resolve("Move");
        m_jump = m_input.Runtime.Resolve("Jump");
        m_confirm = m_input.Runtime.Resolve("Confirm");
    }

    private static string OverlayPath() =>
        Diligent.Core.IO.Path.Join(GetUserDataDirectory(), "inputactions.rebinds.xml");

    private void LoadOverlay()
    {
        List<byte> bytes = [];
        if (ReadFile(OverlayPath(), bytes).IsError)
        {
            return;
        }

        MemoryStream stream = new MemoryStream();
        _ = stream.Write(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(bytes));
        _ = stream.Seek(0, System.IO.SeekOrigin.Begin);

        SerializerFactory factory = (innerStream, mode) =>
            new XmlSerializerContext(innerStream, mode);
        if (m_store.Load(stream, factory).IsOk)
        {
            Console.WriteLine("InputActions: loaded the user's rebinds.");
        }
    }

    private void SaveOverlay()
    {
        MemoryStream stream = new MemoryStream();
        SerializerFactory factory = (innerStream, mode) =>
            new XmlSerializerContext(innerStream, mode);
        if (m_store.Save(stream, factory).IsError)
        {
            return;
        }

        string path = OverlayPath();
        _ = CreateDirectory(Diligent.Core.IO.Path.Parent(path).ToString());
        if (WriteFile(path, stream.Bytes).IsOk)
        {
            Console.WriteLine("InputActions: rebinds saved.");
        }
    }

    private void DrawDebugPanel(IApplicationHost host)
    {
        ActionRuntime actions = m_input!.Runtime;

        ImguiUi.SetNextWindowPos(10.0f, 10.0f);
        _ = ImguiUi.Begin("Input");

        Float2 move = actions.Value2D(m_move);
        ImguiUi.Text(string.Create(CultureInfo.InvariantCulture,
            $"Move  {move.X:+0.00;-0.00} {move.Y:+0.00;-0.00}"));
        ImguiUi.Text($"Jump  {(actions.IsDown(m_jump) ? "DOWN" : "up")}");

        // The engine time scale: Move is flagged for it and slows, Jump's press is not.
        float scale = host.Subsystems.TimeScale;
        if (ImguiUi.SliderFloat("time scale", ref scale, 0.0f, 2.0f))
        {
            host.Subsystems.TimeScale = scale;
        }

        bool menuOpen = actions.ExclusiveDepth > 0;
        if (ImguiUi.Button(menuOpen
            ? "Close Menu (gameplay resumes)"
            : "Open Menu (gameplay suppressed)"))
        {
            if (menuOpen)
            {
                actions.PopExclusiveSet();
            }
            else
            {
                actions.PushExclusiveSet("Menu");
            }
        }

        ImguiUi.Separator();
        ImguiUi.Text("Rebinding (an overlay over the pristine defaults):");
        DrawRebindRow("Jump");
        DrawRebindRow("Move");

        if (ImguiUi.Button("Reset ALL to defaults"))
        {
            Overlay.Overrides.Clear();
            m_capturing = string.Empty;
            SaveOverlay();
            ApplyEffectiveMap();
        }

        if (m_capturing.Length != 0)
        {
            ImguiUi.TextColored(1.0f, 0.8f, 0.2f, 1.0f,
                $"Press the new input for {m_capturing} (Esc cancels)...");
        }

        ImguiUi.End();
    }

    private void DrawRebindRow(string actionName)
    {
        // The EFFECTIVE first binding, which is what a player sees on the row.
        Binding first = new Binding();
        bool haveFirst = false;
        foreach (ActionSet set in m_input!.Runtime.Map.Sets)
        {
            foreach (InputAction action in set.Actions)
            {
                if (action.Name != actionName)
                {
                    continue;
                }

                if (action.Bindings.Count != 0)
                {
                    first = action.Bindings[0];
                    haveFirst = true;
                }

                break;
            }
        }

        ImguiUi.Text(haveFirst
            ? $"{actionName}: {BindingLabels.SourceLabel(first.Source)}#{first.Code}"
            : $"{actionName}: (unbound)");

        ImguiUi.SameLineAt(180.0f);
        if (ImguiUi.Button($"Rebind##{actionName}"))
        {
            m_capturing = actionName;
            m_captureFilter = new CaptureFilter();
            if (actionName == "Move")
            {
                // An Axis2D takes a STICK: the keyboard keeps the default composite, which a
                // single captured key could not replace.
                m_captureFilter.Keys = false;
                m_captureFilter.MouseButtons = false;
                m_captureFilter.GamepadButtons = false;
                m_captureFilter.GamepadSticks = true;
            }
        }

        ImguiUi.SameLine();
        if (ImguiUi.Button($"Reset##{actionName}"))
        {
            Overlay.Clear("Gameplay", actionName);
            SaveOverlay();
            ApplyEffectiveMap();
        }
    }

    /// The touch regions drawn where they actually are, plus the live contacts. A virtual stick
    /// with no visible zone is guesswork.
    private unsafe void DrawTouchOverlay(IApplicationHost host)
    {
        CImGui.ImDrawList* draw = igGetForegroundDrawList_ViewportPtr(igGetMainViewport());
        if (draw == null)
        {
            return;
        }

        CImGui.ImVec2 size = igGetIO_Nil()->DisplaySize;

        // The stick zone and the jump zone.
        Rect(draw, size, 0.0f, 0.3f, 0.45f, 0.7f, 0x78FFA05A);
        Rect(draw, size, 0.55f, 0.55f, 0.45f, 0.45f, 0x785A8CFF);

        ITouch? touch = host.Shell?.Input?.Touch;
        if (touch == null)
        {
            return;
        }

        for (int i = 0; i < touch.TouchCount; ++i)
        {
            if (!touch.GetTouchPoint(i, out TouchPoint point))
            {
                continue;
            }

            ImDrawList_AddCircle(draw,
                new CImGui.ImVec2 { x = point.X * size.x, y = point.Y * size.y },
                24.0f, 0xC8FFFFFF, 0, 3.0f);
        }
    }

    private static unsafe void Rect(CImGui.ImDrawList* draw, CImGui.ImVec2 size, float x,
        float y, float w, float h, uint color)
    {
        ImDrawList_AddRect(draw,
            new CImGui.ImVec2 { x = x * size.x, y = y * size.y },
            new CImGui.ImVec2 { x = (x + w) * size.x, y = (y + h) * size.y },
            color, 0.0f, 0, 2.0f);
    }
}
