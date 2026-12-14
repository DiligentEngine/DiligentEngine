using System;
using System.Collections.Generic;
using System.Reflection;
using Diligent.Core;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Engine.Behavior;
using Diligent.Engine.Physics;
using Diligent.Engine.Render;
using Diligent.Render;
using Xunit;
using PropertyInfo = Diligent.GUI.PropertyInfo;

namespace Diligent.Editor.Scene.Tests;

/// The inspector's small helpers: the annotations the render components carry for the inspector,
/// and the field source showing and hiding their rows by them.
///
/// THE BEEF ALSO HAD A CASE for `PropertyCondition`, its own parser of a [VisibleWhen] spec
/// ("flag", "mode=1,2"). The port has no such type: the field source reads the spec itself
/// (FieldPropertySource.Holds), and Editor.App's suite covers the grammar, the malformed forms
/// among them. What is left here is what the engine's own components promise the inspector, which
/// is this module's to keep.
public class InspectorHelperTests
{
    [Fact]
    public void RenderComponentsCarryTheInspectorAnnotations()
    {
        PhysicsAsLoaded.Enable();
        Type light = typeof(LightComponent);
        FieldInfo? inner = light.GetField("InnerAngle");
        Assert.NotNull(inner);

        VisibleWhenAttribute? vis = inner.GetCustomAttribute<VisibleWhenAttribute>();
        Assert.NotNull(vis);
        Assert.Equal("Type=2", vis.Condition);

        FieldInfo? intensity = light.GetField("Intensity");
        Assert.NotNull(intensity);

        RangeAttribute? range = intensity.GetCustomAttribute<RangeAttribute>();
        Assert.NotNull(range);
        Assert.Equal(50.0f, range.Max);

        // The shadow controls have their ranges and show only while the light casts shadows.
        foreach (string name in (string[])["ShadowStrength", "ShadowNormalBias",
            "ShadowDepthBiasScale"])
        {
            FieldInfo? control = light.GetField(name);
            Assert.NotNull(control);
            Assert.NotNull(control.GetCustomAttribute<RangeAttribute>());

            VisibleWhenAttribute? shadowVis = control.GetCustomAttribute<VisibleWhenAttribute>();
            Assert.NotNull(shadowVis);
            Assert.Equal("CastsShadows", shadowVis.Condition);
        }

        Type env = typeof(EnvironmentSettings);
        FieldInfo? turbidity = env.GetField("Turbidity");
        Assert.NotNull(turbidity);
        Assert.NotNull(turbidity.GetCustomAttribute<RangeAttribute>());

        VisibleWhenAttribute? tvis = turbidity.GetCustomAttribute<VisibleWhenAttribute>();
        Assert.NotNull(tvis);

        // Analytic, not the HDR equirect.
        Assert.Equal($"SkyMode={(int)SkyMode.Analytic}", tvis.Condition);

        // The camera: the field of view shows for a perspective camera, the height for an
        // orthographic one.
        Type camera = typeof(CameraComponent);
        FieldInfo? fov = camera.GetField("FovYRadians");
        Assert.NotNull(fov);

        VisibleWhenAttribute? fovVis = fov.GetCustomAttribute<VisibleWhenAttribute>();
        Assert.NotNull(fovVis);
        Assert.Equal("Projection=0", fovVis.Condition);

        FieldInfo? height = camera.GetField("OrthoHeight");
        Assert.NotNull(height);

        VisibleWhenAttribute? heightVis = height.GetCustomAttribute<VisibleWhenAttribute>();
        Assert.NotNull(heightVis);
        Assert.Equal("Projection=1", heightVis.Condition);

        FieldInfo? zenith = env.GetField("SkyZenith");
        Assert.NotNull(zenith);

        DisplayNameAttribute? label = zenith.GetCustomAttribute<DisplayNameAttribute>();
        Assert.NotNull(label);
        Assert.Equal("Sky Zenith / Color", label.Name);
    }

    /// The inspector's source shows and hides the render components' rows by their conditions, read
    /// again from the values each time it lists them.
    [Fact]
    public void TheFieldSourceShowsAndHidesTheRenderComponentsRowsByTheirConditions()
    {
        PhysicsAsLoaded.Enable();
        // THE BEEF HANDED OVER THE ADDRESS of each value on the stack; here the box is the value,
        // so the box is what the case edits and what the source reads.
        LightComponent lamp = new LightComponent
        {
            Type = LightType.Directional,
            CastsShadows = false,
        };

        object lampBox = lamp;
        FieldPropertySource lights = new FieldPropertySource(typeof(LightComponent), 1,
            index => lampBox, apply => apply(0, lampBox));
        Assert.False(RowVisible(lights, "InnerAngle"));
        Assert.False(RowVisible(lights, "ShadowStrength"));

        lamp = (LightComponent)lampBox;
        lamp.Type = LightType.Spot;
        lamp.CastsShadows = true;
        lampBox = lamp;
        Assert.True(RowVisible(lights, "InnerAngle"));
        Assert.True(RowVisible(lights, "ShadowStrength"));

        lamp.Type = LightType.Point;
        lampBox = lamp;
        Assert.False(RowVisible(lights, "InnerAngle"));

        // Type=1,2.
        Assert.True(RowVisible(lights, "Range"));

        CameraComponent eye = new CameraComponent
        {
            Projection = CameraProjection.Perspective,
        };

        object eyeBox = eye;
        FieldPropertySource cameras = new FieldPropertySource(typeof(CameraComponent), 1,
            index => eyeBox, apply => apply(0, eyeBox));
        Assert.True(RowVisible(cameras, "FovYRadians"));
        Assert.False(RowVisible(cameras, "OrthoHeight"));

        eye = (CameraComponent)eyeBox;
        eye.Projection = CameraProjection.Orthographic;
        eyeBox = eye;
        Assert.False(RowVisible(cameras, "FovYRadians"));
        Assert.True(RowVisible(cameras, "OrthoHeight"));

        EnvironmentSettings settings = new EnvironmentSettings
        {
            SkyMode = SkyMode.Analytic,
        };

        FieldPropertySource environments = new FieldPropertySource(typeof(EnvironmentSettings), 1,
            index => settings, apply => apply(0, settings));
        Assert.True(RowVisible(environments, "Turbidity"));
        settings.SkyMode = SkyMode.HDREquirect;
        Assert.False(RowVisible(environments, "Turbidity"));

        List<PropertyInfo> rows = [];
        environments.GetProperties("", rows);
        bool named = false;
        foreach (PropertyInfo row in rows)
        {
            named = named || ((row.Name == "SkyZenith")
                && (row.DisplayName == "Sky Zenith / Color"));
        }

        Assert.True(named);
    }

    /// Every field of a settings block a scene inspector edits must be readable by reflection, not
    /// only the ones an attribute names.
    ///
    /// THE BEEF HAD TO ASK FOR IT: its rows were generated at comptime, where every field is
    /// visible, but the write went through Type.GetField at run time, and a field the reflection
    /// tables omitted rendered a row that silently refused every edit (SkyMode and AmbientColor
    /// were the two with no attribute above them to pull them in). C# reflects every field of a
    /// loaded type, so the case stands as the promise that these blocks still show their fields.
    [Fact]
    public void EverySettingsFieldIsReflectedAtRuntimeNotJustTheAnnotatedOnes()
    {
        PhysicsAsLoaded.Enable();
        foreach (Type type in (Type[])[typeof(EnvironmentSettings), typeof(PostProcessSettings),
            typeof(PhysicsSceneSettings), typeof(SceneBehaviorSettings)])
        {
            int reflected = 0;
            foreach (FieldInfo f in type.GetFields())
            {
                if (!f.IsStatic)
                {
                    reflected++;
                }
            }

            Assert.True(reflected > 0, $"{type.Name} reflects no field at all");
        }

        // The two that had none, by name: the dropdown and the colour the inspector writes.
        Type env = typeof(EnvironmentSettings);
        Assert.NotNull(env.GetField("SkyMode"));
        Assert.NotNull(env.GetField("AmbientColor"));
    }

    /// The dropdown's edit reaches the live settings and undoes, which is the whole path the
    /// inspector row drives: an enum write through the command stack.
    [Fact]
    public void TheSkyModeEditReachesTheEnvironmentAndUndoes()
    {
        PhysicsAsLoaded.Enable();
        using Diligent.Scenes.Scene scene = new Diligent.Scenes.Scene("s");
        EnvironmentSystem env = scene.AddSystem<EnvironmentSystem>();
        EditorCommandStack commands = new EditorCommandStack();
        SceneEditContext edit = new SceneEditContext(scene, commands);

        Assert.Equal(SkyMode.Procedural, env.Environment.SkyMode);
        edit.SetSceneSettingProperty(typeof(EnvironmentSettings), "SkyMode", SkyMode.Cubemap);
        Assert.Equal(SkyMode.Cubemap, env.Environment.SkyMode);
        commands.Undo();
        Assert.Equal(SkyMode.Procedural, env.Environment.SkyMode);
    }

    /// A settings block's profile reference, the environment's: set by identity through the
    /// reference command, undone and redone.
    [Fact]
    public void TheEnvironmentsProfileReferenceSetsAndUndoes()
    {
        PhysicsAsLoaded.Enable();
        using Diligent.Scenes.Scene scene = new Diligent.Scenes.Scene("s");
        EnvironmentSystem env = scene.AddSystem<EnvironmentSystem>();
        EditorCommandStack commands = new EditorCommandStack();
        SceneEditContext edit = new SceneEditContext(scene, commands);
        Guid profile = Guid.NewGuid();

        edit.SetSceneSettingResourceRef(typeof(EnvironmentSettings), "Profile", profile, null);
        Assert.Equal(profile, env.Environment.Profile.Id);
        commands.Undo();
        Assert.Equal(Guid.Empty, env.Environment.Profile.Id);
        commands.Redo();
        Assert.Equal(profile, env.Environment.Profile.Id);
    }

    /// Whether the row `name` of `source` shows now.
    private static bool RowVisible(FieldPropertySource source, string name)
    {
        List<PropertyInfo> rows = [];
        source.GetProperties("", rows);
        foreach (PropertyInfo row in rows)
        {
            if (row.Name == name)
            {
                return row.Visible;
            }
        }

        Assert.Fail("no such row");
        return false;
    }
}
