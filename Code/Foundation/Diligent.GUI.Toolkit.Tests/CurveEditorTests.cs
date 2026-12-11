using System;
using Diligent.Core;
using Diligent.VG;
using Xunit;
using static Diligent.GUI.ToolkitTests.ToolkitFixtures;
using CoreMath = Diligent.Core.Math;

namespace Diligent.GUI.ToolkitTests;

/// A root 800 by 600 whose editors (200 by 24) the bed holds, a host recording their calls, and the
/// values it binds them to.
public sealed class CurveEditorBed
{
    public CurveEditorBed()
    {
        Root = NewRoot(800.0f, 600.0f);
        Root.EditLayoutStyle(s => s.AlignItems = Align.Start);
        Keys[0] = CurveBed.Key(0.0f, 0.0f);
        Keys[1] = CurveBed.Key(1.0f, 1.0f);
        Gradient.Colors.Add(
            new GradientColorStop(0.0f, new Color(1.0f, 0.0f, 0.0f, 1.0f)));
        Gradient.Colors.Add(
            new GradientColorStop(1.0f, new Color(0.0f, 0.0f, 1.0f, 1.0f)));
        Gradient.Alphas.Add(new GradientAlphaStop(0.0f, 1.0f));
    }

    public SceneRoot Root { get; }

    public RecordingEditHost Host { get; } = new RecordingEditHost();

    /// What the bound values are made from.
    public CurveKey[] Keys { get; } = new CurveKey[2];

    public ColorGradient Gradient { get; } = new ColorGradient();

    public EventDispatcher D => Root.EventDispatcher!;

    public static PropertyInfo Info(PropertyKind kind) =>
        new PropertyInfo
        {
            Name = "p",
            Kind = kind,
        };

    public T Editor<T>(PropertyInfo info, PropertyValue value)
        where T : PropertyEditor, new()
    {
        T editor = new T();
        editor.EditLayoutStyle(s =>
        {
            s.Width = LayoutLength.Px(200.0f);
            s.Height = LayoutLength.Px(24.0f);
        });

        Root.AddChild(editor);
        editor.Bind(Host, "p", info, value);
        Root.UpdateLayout();
        return editor;
    }

    public void Click(Node node)
    {
        ArgumentNullException.ThrowIfNull(node);

        Rect r = node.ScreenBounds;
        Float2 at = new Float2(r.X + (r.Width * 0.5f), r.Y + (r.Height * 0.5f));
        _ = D.InjectMouseMove(at);
        _ = D.InjectMouseDown(at, MouseButton.Left);
        _ = D.InjectMouseUp(at, MouseButton.Left);
    }

    public PropertyValue CurveValue(bool mixed = false) =>
        new PropertyValue
        {
            Value = Variant.FromCurve(Keys),
            Mixed = mixed,
        };

    public PropertyValue AGradient() =>
        new PropertyValue
        {
            Value = new Variant(Gradient),
        };
}

/// The property grid's curve and gradient editors: a row's preview (hatched when mixed) opens the
/// full view as a popup; every edit in it previews on the objects, the edit begun at the first;
/// closing it commits once, Escape gives the whole of it up; a read-only row opens nothing. The
/// grid chooses them by kind.
public class CurveEditorTests
{
    [Fact]
    public void ChosenByKind()
    {
        PropertyEditorRegistry registry = new PropertyEditorRegistry();
        Toolkit.RegisterDefaultPropertyEditors(registry);
        Assert.IsType<CurvePropertyEditor>(
            registry.Create(registry.Choose(CurveEditorBed.Info(PropertyKind.Curve))));
        Assert.IsType<GradientPropertyEditor>(
            registry.Create(registry.Choose(CurveEditorBed.Info(PropertyKind.Gradient))));
    }

    [Fact]
    public void ACurvesPreviewOpensItsViewItsEditsPreviewClosingCommitsOnce()
    {
        CurveEditorBed bed = new CurveEditorBed();
        PropertyInfo info = CurveEditorBed.Info(PropertyKind.Curve);
        info.MaxCount = 8;
        CurvePropertyEditor editor = bed.Editor<CurvePropertyEditor>(
            info, bed.CurveValue());
        Assert.Equal(2, editor.Preview.Value.AsCurve.Length);
        Assert.False(editor.IsViewOpen);
        bed.Click(editor.Preview);
        Assert.True(editor.IsViewOpen);

        // Opening is not editing.
        Assert.Empty(bed.Host.Calls);
        CheckNear(editor.TimeAxis.Duration, 1.0f);
        Assert.Equal(2, editor.View.Source!.GetKeys(0).Length);

        // Two edits in the view: begun once, previewed each.
        Assert.True(editor.View.InsertKey(0, 0.5f));
        Assert.True(editor.View.InsertKey(0, 0.25f));
        Assert.Equal(3, bed.Host.Calls.Count);
        Assert.Equal("begin p", bed.Host.Calls[0]);
        Assert.Equal("preview p=3 keys", bed.Host.Calls[1]);
        Assert.Equal("preview p=4 keys", bed.Host.Last);

        // The row shows it as it goes.
        Assert.Equal(4, editor.Preview.Value.AsCurve.Length);

        _ = bed.D.ClosePopup(editor.View.Parent!);
        Assert.Equal("commit p=4 keys", bed.Host.Last);
        Assert.Equal(4, bed.Host.Calls.Count);
    }

    [Fact]
    public void EscapeGivesTheWholeOfAnOpenViewUpClosingItUnchangedEditsNothing()
    {
        CurveEditorBed bed = new CurveEditorBed();
        CurvePropertyEditor editor = bed.Editor<CurvePropertyEditor>(
            CurveEditorBed.Info(PropertyKind.Curve), bed.CurveValue());
        bed.Click(editor.Preview);
        Assert.True(editor.IsViewOpen);
        Assert.True(editor.View.InsertKey(0, 0.5f));
        _ = bed.D.InjectKeyDown((uint)KeyCode.Escape);
        Assert.False(editor.IsViewOpen);
        Assert.Equal("cancel p", bed.Host.Last);

        bed.Host.Clear();
        bed.Click(editor.Preview);
        Assert.True(editor.IsViewOpen);

        // The value bound, not the given-up edit.
        Assert.Equal(2, editor.View.Source!.GetKeys(0).Length);
        _ = bed.D.ClosePopup(editor.View.Parent!);
        Assert.Empty(bed.Host.Calls);
    }

    [Fact]
    public void MixedIsHatchedReadOnlyOpensNothing()
    {
        CurveEditorBed bed = new CurveEditorBed();
        CurvePropertyEditor editor = bed.Editor<CurvePropertyEditor>(
            CurveEditorBed.Info(PropertyKind.Curve), bed.CurveValue(true));
        Assert.True(editor.Preview.IsMixed);
        PropertyInfo info = CurveEditorBed.Info(PropertyKind.Curve);
        info.ReadOnly = true;
        editor.Bind(bed.Host, "p", info, bed.CurveValue());
        Assert.False(editor.Preview.IsMixed);
        bed.Click(editor.Preview);
        Assert.False(editor.IsViewOpen);
    }

    [Fact]
    public void AGradientsBarOpensItsViewItsEditsPreviewClosingCommitsOnceEscapeGivesUp()
    {
        CurveEditorBed bed = new CurveEditorBed();
        PropertyInfo info = CurveEditorBed.Info(PropertyKind.Gradient);
        info.MaxCount = 3;
        GradientPropertyEditor editor = bed.Editor<GradientPropertyEditor>(
            info, bed.AGradient());
        bed.Click(editor.Preview);
        Assert.True(editor.IsViewOpen);
        Assert.Empty(bed.Host.Calls);
        Assert.True(editor.View.AddStop(false, 0.5f));

        // Its most: three.
        Assert.False(editor.View.AddStop(false, 0.25f));
        Assert.Equal(2, bed.Host.Calls.Count);
        Assert.Equal("begin p", bed.Host.Calls[0]);
        Assert.Equal("preview p=3 colours, 1 alphas", bed.Host.Last);
        _ = bed.D.ClosePopup(editor.View.Parent!);
        Assert.Equal("commit p=3 colours, 1 alphas", bed.Host.Last);

        bed.Host.Clear();
        bed.Click(editor.Preview);
        Assert.True(editor.IsViewOpen);
        Assert.True(editor.View.AddStop(true, 0.5f));
        _ = bed.D.InjectKeyDown((uint)KeyCode.Escape);
        Assert.False(editor.IsViewOpen);
        Assert.Equal("cancel p", bed.Host.Last);
    }

    [Fact]
    public void ARowsCurveStaysInItsBoxASteepTangentsOvershootClippedOrFramed()
    {
        CurveEditorBed bed = new CurveEditorBed();
        bed.Keys[0] = CurveBed.Key(0.0f, 0.0f, CurveKeyInterpolation.Cubic);
        bed.Keys[0].TangentOut = 40.0f;
        bed.Keys[1] = CurveBed.Key(1.0f, 1.0f, CurveKeyInterpolation.Cubic);
        bed.Keys[1].TangentIn = -40.0f;
        PropertyInfo info = CurveEditorBed.Info(PropertyKind.Curve);

        // A range the curve leaves by far.
        info.HasRange = true;
        info.Min = 0.0;
        info.Max = 1.0;
        CurvePropertyEditor editor = bed.Editor<CurvePropertyEditor>(
            info, bed.CurveValue());
        Rect box = editor.Preview.ScreenBounds;
        Assert.True(box.Width > 0.0f);

        // The preview alone: what it draws, less what a clip cuts away, spans no more than its box.
        VGContext vg = new VGContext();
        DrawContext ctx = new DrawContext(vg);
        editor.Preview.Draw(ctx);
        VGBatch batch = vg.GetBatch();
        float low = 1e9f;
        float high = -1e9f;
        foreach (VGCommand command in batch.Commands)
        {
            for (int k = 0; k < command.IndexCount; k++)
            {
                VGVertex v = batch.Vertices[(int)batch.Indices[command.StartIndex + k]];
                float y = v.Position.Y;
                if (command.Scissored || (command.ClipMode == VGClipMode.Scissor))
                {
                    y = CoreMath.Clamp(
                        y,
                        command.ClipRect.Y,
                        command.ClipRect.Y + command.ClipRect.Height);
                }

                low = CoreMath.Min(low, y);
                high = CoreMath.Max(high, y);
            }
        }

        Assert.True(high > low);
        Assert.True((high - low) <= (box.Height + 2.0f));
    }

    [Fact]
    public void InThePopupAGradientsStopPulledOffTheStripGoes()
    {
        CurveEditorBed bed = new CurveEditorBed();
        PropertyInfo info = CurveEditorBed.Info(PropertyKind.Gradient);
        info.MaxCount = 6;
        GradientPropertyEditor editor = bed.Editor<GradientPropertyEditor>(
            info, bed.AGradient());
        bed.Click(editor.Preview);
        Assert.True(editor.IsViewOpen);
        bed.Root.UpdateLayout();
        GradientStrip strip = editor.View.Strip;
        Rect r = strip.ScreenBounds;

        // The last colour stop.
        Float2 stop = new Float2(r.Right - 2.0f, r.Bottom - 4.0f);
        _ = bed.D.InjectMouseMove(stop);
        _ = bed.D.InjectMouseDown(stop, MouseButton.Left);
        _ = bed.D.InjectMouseMove(new Float2(stop.X, stop.Y + 10.0f));
        _ = bed.D.InjectMouseMove(new Float2(stop.X, stop.Y + 40.0f));
        _ = bed.D.InjectMouseMove(new Float2(stop.X, stop.Y + 80.0f));
        Assert.Single(editor.View.Value.Colors);
        _ = bed.D.InjectMouseUp(
            new Float2(stop.X, stop.Y + 80.0f), MouseButton.Left);
        Assert.Single(editor.View.Value.Colors);
        Assert.Equal("preview p=1 colours, 1 alphas", bed.Host.Last);
    }

    [Fact]
    public void InThePopupShiftClickAddsAKeyToTheSelection()
    {
        CurveEditorBed bed = new CurveEditorBed();
        PropertyInfo info = CurveEditorBed.Info(PropertyKind.Curve);
        info.MaxCount = 8;
        CurvePropertyEditor editor = bed.Editor<CurvePropertyEditor>(
            info, bed.CurveValue());
        bed.Click(editor.Preview);
        Assert.True(editor.IsViewOpen);
        bed.Root.UpdateLayout();
        CurveView view = editor.View;
        Rect r = view.ScreenBounds;

        Float2 At(float t, float v)
        {
            Float2 local = view.KeyPoint(t, v);
            return new Float2(r.X + local.X, r.Y + local.Y);
        }

        _ = bed.D.InjectMouseMove(At(0.0f, 0.0f));
        _ = bed.D.InjectMouseDown(At(0.0f, 0.0f), MouseButton.Left);
        _ = bed.D.InjectMouseUp(At(0.0f, 0.0f), MouseButton.Left);
        Assert.Single(view.Selection);
        _ = bed.D.InjectKeyDown((uint)KeyCode.LeftShift, Events.KeyModShift);
        _ = bed.D.InjectMouseMove(At(1.0f, 1.0f), Events.KeyModShift);
        _ = bed.D.InjectMouseDown(
            At(1.0f, 1.0f), MouseButton.Left, Events.KeyModShift);
        _ = bed.D.InjectMouseUp(
            At(1.0f, 1.0f), MouseButton.Left, Events.KeyModShift);
        _ = bed.D.InjectKeyUp((uint)KeyCode.LeftShift, 0);
        Assert.Equal(2, view.Selection.Count);
        Assert.True(editor.IsViewOpen);
    }
}
