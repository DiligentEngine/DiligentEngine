using System;
using System.Collections.Generic;
using Diligent.Engine.Animation;
using Diligent.Engine.Render;
using Diligent.GUI;
using Xunit;
using PropertyInfo = Diligent.GUI.PropertyInfo;

namespace Diligent.Editor.App.Tests;

/// What a component's inspector lists: its authored fields, never the runtime state the engine
/// keeps on it. A lazily made player, the resources it was built for or a borrowed GPU handle has no
/// editor, so each one showed as a "No editor for" row an author could do nothing with.
public sealed class ComponentRuntimeFieldsTests
{
    [Theory]
    [InlineData(typeof(AnimationGraphComponent), new[] { "Player", "PlayerSkeleton", "PlayerGraph" },
        new[] { "Skeleton", "Graph", "Active" })]
    [InlineData(typeof(SkeletalAnimationComponent), new[] { "Player", "PlayerClip", "PlayerSkeleton" },
        new[] { "Skeleton", "Clip" })]
    [InlineData(typeof(DecalComponent), new[] { "Texture" }, new[] { "TextureAsset" })]
    [InlineData(typeof(SpriteComponent), new[] { "Texture" }, new[] { "TextureAsset" })]
    public void AComponentsInspectorListsItsAuthoredFieldsAndNoneOfItsRuntimeState(Type type,
        string[] runtime, string[] authored)
    {
        List<string> names = RowNames(type);
        foreach (string name in runtime)
        {
            Assert.DoesNotContain(name, names);
        }

        foreach (string name in authored)
        {
            Assert.Contains(name, names);
        }
    }

    internal static List<string> RowNames(Type type)
    {
        object owner = Activator.CreateInstance(type)!;
        FieldPropertySource source =
            new FieldPropertySource(type, 1, _ => owner, apply => apply(0, owner));
        List<PropertyInfo> rows = [];
        source.GetProperties(string.Empty, rows);
        List<string> names = [];
        foreach (PropertyInfo row in rows)
        {
            names.Add(row.Name);
        }

        return names;
    }
}
