using System;
using System.Linq;
using Diligent.Behavior.Resource;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Resource;
using Xunit;

namespace Diligent.Behavior.Pipeline.Tests;

/// How a [BehaviorProperty] field shows, read from its attributes as the class is described and
/// carried through the cooked class. This suite's own assembly is the one described, compiled with
/// the generator as a game's is.
public sealed class PropertyDisplayTests
{
    [Fact]
    public void AFieldsAttributesSayHowItsPropertyShows()
    {
        BehaviorClassDescription shown = Described();
        Assert.Equal(
            ["speed", "mode", "marks", "aim", "clip", "prefab", "tint", "plane", "secret", "coded"],
            shown.Properties.Select(p => p.Name));

        BehaviorPropertyDescription speed = Find(shown, "speed");
        Assert.Equal(4.0f, speed.Default.AsFloat());
        Assert.Equal("How fast it goes", speed.Description);
        Assert.Equal("Top Speed", speed.Display.DisplayName);
        Assert.True(speed.Display.HasRange);
        Assert.Equal((1.0f, 9.0f, 0.5f), (speed.Display.Min, speed.Display.Max, speed.Display.Step));

        // An enum's choices by the names the code gives them.
        BehaviorPropertyDescription mode = Find(shown, "mode");
        Assert.Equal(["Idle", "Hunting"], mode.Display.ChoiceNames);
        Assert.Equal([0L, 5L], mode.Display.ChoiceValues);
        Assert.Equal(5L, mode.Default.AsInt());
        Assert.False(mode.Display.ChoicesAreFlags);
        Assert.True(Find(shown, "marks").Display.ChoicesAreFlags);

        Assert.Equal("mode=5", Find(shown, "aim").Display.VisibleWhen);
        Assert.True(Find(shown, "aim").Display.ReadOnly);
        Assert.True(Find(shown, "secret").Display.Hidden);

        // What a reference may be filled with.
        Assert.Equal(typeof(BehaviorClass).FullName, Find(shown, "clip").AssetType);
        Assert.Equal("Diligent.Scenes.Resource.Prefab", Find(shown, "prefab").AssetType);

        Assert.True(Find(shown, "tint").Display.IsColor);
        Assert.False(Find(shown, "tint").Display.ShowsAlpha);
        Assert.False(Find(shown, "plane").Display.IsColor);

        // One declared in code says nothing of how it shows.
        BehaviorPropertyDescription coded = Find(shown, "coded");
        Assert.Equal(string.Empty, coded.Display.DisplayName);
        Assert.True(coded.Display.IsColor);
    }

    [Fact]
    public void WhatACookedPropertyShowsReadsBackAsWritten()
    {
        BehaviorPropertyDescription speed = Find(Described(), "speed");
        BehaviorPropertyDescription mode = Find(Described(), "mode");
        BehaviorClassSource written = new BehaviorClassSource { ClassName = "Shown" };
        foreach (BehaviorPropertyDescription property in new[] { speed, mode })
        {
            written.Properties.Add(new BehaviorPropertyDescriptor
            {
                Name = property.Name,
                Kind = property.Kind,
                Default = property.Default,
                Display = property.Display,
            });
        }

        MemoryStream buffer = new MemoryStream();
        BinarySerializer writer = new BinarySerializer(buffer, SerializeMode.Write);
        ((ISerializable)written).Serialize(writer);
        Assert.True(writer.IsOk);
        _ = buffer.Seek(0, System.IO.SeekOrigin.Begin);
        BehaviorClassSource read = new BehaviorClassSource();
        BinarySerializer reader = new BinarySerializer(buffer, SerializeMode.Read);
        ((ISerializable)read).Serialize(reader);
        Assert.True(reader.IsOk);

        // And the class the engine reads carries it on.
        BehaviorClass built = new BehaviorClass();
        built.From(read);
        Assert.Equal("Top Speed", built.FindProperty("speed")!.Display.DisplayName);
        Assert.Equal(9.0f, built.FindProperty("speed")!.Display.Max);
        Assert.Equal(["Idle", "Hunting"], built.FindProperty("mode")!.Display.ChoiceNames);
        Assert.Equal([0L, 5L], built.FindProperty("mode")!.Display.ChoiceValues);
    }

    private static BehaviorClassDescription Described()
    {
        BehaviorAssemblyDescription description =
            BehaviorAssemblyDescriber.Describe(typeof(PropertyDisplayTests).Assembly.Location);
        Assert.False(description.IsFaulted, description.Fault);
        return Assert.Single(description.Classes, c => c.ClassName == nameof(Shown));
    }

    private static BehaviorPropertyDescription Find(BehaviorClassDescription description,
        string name) => Assert.Single(description.Properties, p => p.Name == name);
}

internal enum ShownMode : ushort
{
    Idle,
    Hunting = 5,
}

[Flags]
internal enum ShownMarks
{
    None = 0,
    Left = 1,
    Right = 2,
}

internal sealed class Shown : EntityBehavior
{
    [BehaviorProperty, Range(1.0f, 9.0f, 0.5f), DisplayName("Top Speed"),
        Description("How fast it goes")]
    private float m_speed = 4.0f;

    [BehaviorProperty]
    private ShownMode m_mode = ShownMode.Hunting;

    [BehaviorProperty]
    private ShownMarks m_marks = ShownMarks.Left;

    [BehaviorProperty, VisibleWhen("mode=5"), ReadOnly]
    private float m_aim = 1.0f;

    [BehaviorProperty]
    private Ref<BehaviorClass> m_clip;

    [BehaviorProperty, References("Diligent.Scenes.Resource.Prefab")]
    private Guid m_prefab;

    [BehaviorProperty, AsColor(showsAlpha: false)]
    private Float4 m_tint;

    [BehaviorProperty]
    private Float4 m_plane;

    [BehaviorProperty, Hidden]
    private bool m_secret;

    public Shown()
    {
        Properties.Bind("coded", BehaviorValueKind.Float4,
            () => BehaviorValue.FromFloat4(m_plane), _ => { });
    }
}
