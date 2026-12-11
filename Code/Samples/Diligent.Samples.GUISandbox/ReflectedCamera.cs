using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.GUI;
using Diligent.Xml;
using Diligent.Xml.Serialization;

namespace Diligent.Samples.GUISandbox;

// The Toolkit page's reflected object: a camera rig declared with the GUI's reflection and nothing
// else, which the toolkit's ReflectedPropertySource shows: values with ranges and names, an enum,
// flags by their flag, a Float3, a Quaternion as Euler degrees, a Color, an HDR glow (a colour and
// an intensity in stops), a nested lens, a list of stops, a list of effects added by type, a
// read-only serial, a field shown only for one projection, and a sky over the day: Core's gradient
// stops in bounded lists, which the page registers with the source as a gradient.
//
// Nothing registers here: a [GuiReflect] table is built on first use, and an effect is made by its
// table's creator.

public enum CameraProjection : byte
{
    Perspective,
    Orthographic,
}

[Flags]
public enum CameraLayers : uint
{
    None = 0,
    World = 1,
    Characters = 2,
    Effects = 4,
    Interface = 8,
}

/// A camera's lens: a value struct, a group of its fields on the rig's grid (named apart from the
/// rig's property, as CameraProjection is).
public struct CameraLens
{
    [GuiProperty]
    [Range(8.0f, 300.0f, 1.0f)]
    public float FocalLength = 35.0f;

    [GuiProperty]
    [Range(1.0f, 22.0f, 0.1f)]
    public float Aperture = 2.8f;

    [GuiProperty]
    public bool AutoFocus = true;

    /// Declared because C# runs a struct's field initialisers only from a constructor, which the
    /// Beef's `.()` did without one.
    public CameraLens()
    {
    }
}

/// The sky's colour over a day, 0 midnight to 1 the next: Core's stops in bounded lists (at most
/// six of each), as a particle effect's colour over life keeps them; the page registers it as a
/// gradient. Its holder owns the lists.
public struct SkyGradient
{
    [GuiProperty]
    [GuiList(6)]
    public List<GradientColorStop> Colors;

    [GuiProperty]
    [GuiList(6)]
    public List<GradientAlphaStop> Alphas;

    [GuiProperty]
    public GradientInterpolation Interpolation = GradientInterpolation.OkLab;

    public SkyGradient()
    {
        Colors = [];
        Alphas = [];
    }
}

/// An effect on a camera: the rig's list holds any of the types below.
[GuiReflect]
public partial class CameraEffect
{
    private float m_strength = 1.0f;

    [GuiProperty]
    [Range(0.0f, 1.0f, 0.05f)]
    public float Strength
    {
        get => m_strength;
        set => m_strength = value;
    }
}

[GuiReflect(true)]
[DisplayName("Bloom")]
public partial class BloomEffect : CameraEffect
{
    private float m_threshold = 0.8f;

    [GuiProperty]
    public float Threshold
    {
        get => m_threshold;
        set => m_threshold = value;
    }
}

[GuiReflect(true)]
[DisplayName("Vignette")]
public partial class VignetteEffect : CameraEffect
{
    private float m_radius = 0.75f;
    private Color m_tint = new Color(0.0f, 0.0f, 0.0f, 1.0f);

    [GuiProperty]
    public float Radius
    {
        get => m_radius;
        set => m_radius = value;
    }

    [GuiProperty("", GuiPropertyFlags.NoAlpha)]
    public Color Tint
    {
        get => m_tint;
        set => m_tint = value;
    }
}

/// A camera rig the reflected grid edits: an application's object, reflected for the GUI alone.
[GuiReflect(true)]
public partial class CameraRig
{
    private readonly List<float> m_exposureStops = [];
    private readonly List<CameraEffect> m_effects = [];
    private string m_name = "Camera";
    private bool m_enabled = true;
    private CameraProjection m_projection = CameraProjection.Perspective;
    private float m_fieldOfView = 60.0f;
    private float m_orthographicSize = 5.0f;
    private float m_nearPlane = 0.1f;
    private float m_farPlane = 500.0f;
    private CameraLayers m_layers = CameraLayers.World | CameraLayers.Characters
        | CameraLayers.Effects | CameraLayers.Interface;
    private Float3 m_position = new Float3(0.0f, 2.0f, -6.0f);
    private Quaternion m_rotation = Quaternion.Identity;
    private Color m_background = new Color(0.1f, 0.12f, 0.16f, 1.0f);

    /// An HDR colour: sRGB rgb, a linear intensity in w.
    private Float4 m_glow = new Float4(1.0f, 0.75f, 0.4f, 2.0f);
    private CameraLens m_lens = new CameraLens();
    private SkyGradient m_sky = new SkyGradient();
    private uint m_serial;
    private int m_priority;

    public CameraRig()
    {
        m_sky.Colors.Add(new GradientColorStop(0.0f, new Color(0.03f, 0.04f, 0.12f, 1.0f)));
        m_sky.Colors.Add(new GradientColorStop(0.25f, new Color(0.95f, 0.55f, 0.3f, 1.0f)));
        m_sky.Colors.Add(new GradientColorStop(0.5f, new Color(0.45f, 0.7f, 1.0f, 1.0f)));
        m_sky.Colors.Add(new GradientColorStop(0.75f, new Color(0.9f, 0.4f, 0.35f, 1.0f)));
        m_sky.Colors.Add(new GradientColorStop(1.0f, new Color(0.03f, 0.04f, 0.12f, 1.0f)));
        m_sky.Alphas.Add(new GradientAlphaStop(0.0f, 1.0f));
    }

    [GuiProperty]
    [Description("What the scene calls it")]
    public string Name
    {
        get => m_name;
        set => m_name = value;
    }

    [GuiProperty]
    public bool Enabled
    {
        get => m_enabled;
        set => m_enabled = value;
    }

    [GuiProperty]
    public CameraProjection Projection
    {
        get => m_projection;
        set => m_projection = value;
    }

    [GuiProperty]
    [Range(10.0f, 120.0f, 0.5f)]
    [VisibleWhen("Projection=0")]
    public float FieldOfView
    {
        get => m_fieldOfView;
        set => m_fieldOfView = value;
    }

    [GuiProperty]
    [VisibleWhen("Projection=1")]
    public float OrthographicSize
    {
        get => m_orthographicSize;
        set => m_orthographicSize = value;
    }

    [GuiProperty]
    [DisplayName("Near")]
    public float NearPlane
    {
        get => m_nearPlane;
        set => m_nearPlane = value;
    }

    [GuiProperty]
    [DisplayName("Far")]
    public float FarPlane
    {
        get => m_farPlane;
        set => m_farPlane = value;
    }

    [GuiProperty("", GuiPropertyFlags.BitFlags)]
    [Description("What it draws")]
    public CameraLayers Layers
    {
        get => m_layers;
        set => m_layers = value;
    }

    [GuiProperty]
    public Float3 Position
    {
        get => m_position;
        set => m_position = value;
    }

    [GuiProperty]
    [Description("A Quaternion, shown in Euler degrees")]
    public Quaternion Rotation
    {
        get => m_rotation;
        set => m_rotation = value;
    }

    [GuiProperty]
    [Description("A Color, its sRGB values")]
    public Color Background
    {
        get => m_background;
        set => m_background = value;
    }

    [GuiProperty("", GuiPropertyFlags.HdrColor)]
    [Description("An HDR colour: its colour, and its intensity in exposure stops")]
    public Float4 Glow
    {
        get => m_glow;
        set => m_glow = value;
    }

    [GuiProperty]
    public CameraLens Lens
    {
        get => m_lens;
        set => m_lens = value;
    }

    [GuiProperty]
    [Description("Its colour over a day: click for the gradient")]
    public SkyGradient Sky
    {
        get => m_sky;
        set => m_sky = value;
    }

    /// A list, changed in place: no setter.
    [GuiProperty]
    public List<float> ExposureStops => m_exposureStops;

    [GuiProperty]
    [GuiList(0, "BloomEffect, VignetteEffect")]
    public List<CameraEffect> Effects => m_effects;

    /// Given by the scene: read only (no setter, so the table has none).
    [GuiProperty]
    [Description("Given by the scene: read only")]
    public uint Serial => m_serial;

    [GuiProperty]
    public int Priority
    {
        get => m_priority;
        set => m_priority = value;
    }

    /// The scene's serial, which the grid only reads.
    public void SetSerial(uint serial) => m_serial = serial;
}

/// The engine's XmlSerializer as a source's text format (the reflected grid's changes and copies,
/// the graphs' copies).
public sealed class XmlTextFormat : IPropertyTextFormat
{
    public string Write(Action<ISerializer> write)
    {
        ArgumentNullException.ThrowIfNull(write);

        XmlSerializer ar = new XmlSerializer();
        write(ar);
        return ar.IsOk ? ar.GetOutput() : string.Empty;
    }

    public bool Read(ReadOnlySpan<char> text, Action<ISerializer> read)
    {
        ArgumentNullException.ThrowIfNull(read);

        XmlDocument document = new XmlDocument();
        if (document.Parse(text.ToString()) != XmlResult.Ok)
        {
            return false;
        }

        XmlSerializer ar = new XmlSerializer(document);
        read(ar);
        return ar.IsOk;
    }
}
