using System.Collections.Generic;
using Diligent.Core;
using Diligent.Materials;
using Diligent.PropertyAnimation;
using Diligent.Scenes;
using Xunit;

namespace Diligent.Engine.Render.Tests;

/// Property tracks on an entity's mesh material: the `material` source finds a property by the
/// name its material declares, writes it for that mesh alone, and clears it when the material's
/// own value comes back.
public sealed class MaterialTrackTests
{
    private static Material MakeMaterial() =>
        new MaterialBuilder("shield")
            .Shader("forward")
            .Float("Roughness", 0.5f)
            .Float2("UvOffset", new Float2(0.1f, 0.2f))
            .Color("BaseColor", new Float4(1.0f, 1.0f, 1.0f, 1.0f))
            .ColorHdr("EmissiveColor", new Float4(0.0f, 0.5f, 1.0f, 2.0f))
            .Texture("Albedo")
            .Build();

    private sealed class Stage
    {
        public Stage()
        {
            RenderPropertyTargets.Register();
            Scene = new Scene("material-tracks");
            Meshes = Scene.AddSystem<MeshComponentManager>();
            Entity = Scene.CreateEntity("dome");
            Meshes.Add(Entity);
            Meshes.Edit(Entity).SetMaterial(Material);
        }

        public Scene Scene { get; }

        public MeshComponentManager Meshes { get; }

        public EntityHandle Entity { get; }

        public Material Material { get; } = MakeMaterial();

        public TrackTarget Bind(string target, string path, TrackValueKind kind)
        {
            PropertyTrack track = new PropertyTrack
            {
                Source = MaterialTargetSource.SourceId,
                Target = target,
                PropertyPath = path,
                Kind = kind,
            };
            TrackTarget bound = new TrackTarget();
            TrackTargets.Resolve(Scene, track, bound);
            return bound;
        }
    }

    private static bool Near(float a, float b) => System.MathF.Abs(a - b) < 1e-5f;

    [Fact]
    public void AWriteSetsTheMeshsOwnValueAndTheMaterialsOwnClearsIt()
    {
        Stage stage = new Stage();
        TrackTarget roughness = stage.Bind("0", "Roughness", TrackValueKind.Float);
        Assert.True(roughness.IsResolved);
        Assert.True(Near(TrackTargets.Read(stage.Scene, roughness, stage.Entity).Scalar, 0.5f));

        Assert.True(TrackTargets.Write(stage.Scene, roughness, stage.Entity,
            PropertyValue.FromFloat(0.25f)));
        Assert.True(stage.Meshes.Get(stage.Entity).FindMaterialProperty(0, "Roughness",
            out Float4 set));
        Assert.True(Near(set.X, 0.25f));
        Assert.True(Near(TrackTargets.Read(stage.Scene, roughness, stage.Entity).Scalar, 0.25f));

        // The shared material stays as authored.
        Assert.True(stage.Material.FindUniformDefault("Roughness", out _, out Float4 own));
        Assert.True(Near(own.X, 0.5f));

        // Its own value back (a restoring finish) leaves no override.
        Assert.True(TrackTargets.Write(stage.Scene, roughness, stage.Entity,
            PropertyValue.FromFloat(0.5f)));
        Assert.False(stage.Meshes.Get(stage.Entity).FindMaterialProperty(0, "Roughness", out _));
    }

    [Fact]
    public void APropertysKindComesFromItsDeclaration()
    {
        Stage stage = new Stage();

        // A Float2 animates as a Float3 in x and y.
        TrackTarget offset = stage.Bind("0", "UvOffset", TrackValueKind.Float3);
        PropertyValue read = TrackTargets.Read(stage.Scene, offset, stage.Entity);
        Assert.Equal(TrackValueKind.Float3, read.Kind);
        Assert.True(Near(read.Vector.X, 0.1f) && Near(read.Vector.Y, 0.2f));
        Assert.True(TrackTargets.Write(stage.Scene, offset, stage.Entity,
            PropertyValue.FromFloat3(new Float3(0.5f, 0.0f, 0.0f))));
        Assert.True(stage.Meshes.Get(stage.Entity).FindMaterialProperty(0, "UvOffset",
            out Float4 moved));
        Assert.True(Near(moved.X, 0.5f));

        // An HDR colour animates as a colour, its intensity in alpha.
        TrackTarget glow = stage.Bind("0", "EmissiveColor", TrackValueKind.Color);
        Assert.True(Near(TrackTargets.Read(stage.Scene, glow, stage.Entity).Color.A, 2.0f));

        // A value of another kind writes nothing.
        TrackTarget wrong = stage.Bind("0", "Roughness", TrackValueKind.Color);
        Assert.False(TrackTargets.Write(stage.Scene, wrong, stage.Entity,
            PropertyValue.FromColor(new Color(1.0f, 0.0f, 0.0f, 1.0f))));
        Assert.False(stage.Meshes.Get(stage.Entity).FindMaterialProperty(0, "Roughness", out _));
    }

    [Fact]
    public void WhatTheMaterialLacksReadsEmptyAndWritesNothing()
    {
        Stage stage = new Stage();
        EntityHandle bare = stage.Scene.CreateEntity("bare");

        TrackTarget missing = stage.Bind("0", "Nothing", TrackValueKind.Float);
        Assert.False(TrackTargets.Read(stage.Scene, missing, stage.Entity).HasValue);
        Assert.False(TrackTargets.Write(stage.Scene, missing, stage.Entity,
            PropertyValue.FromFloat(1.0f)));

        TrackTarget texture = stage.Bind("0", "Albedo", TrackValueKind.Float);
        Assert.False(TrackTargets.Read(stage.Scene, texture, stage.Entity).HasValue);

        TrackTarget otherSlot = stage.Bind("3", "Roughness", TrackValueKind.Float);
        Assert.False(TrackTargets.Read(stage.Scene, otherSlot, stage.Entity).HasValue);

        TrackTarget roughness = stage.Bind("0", "Roughness", TrackValueKind.Float);
        Assert.False(TrackTargets.Read(stage.Scene, roughness, bare).HasValue);
        Assert.False(TrackTargets.Write(stage.Scene, roughness, bare,
            PropertyValue.FromFloat(1.0f)));

        Assert.Equal(TrackTargetStatus.UnknownTarget,
            stage.Bind("first", "Roughness", TrackValueKind.Float).Status);
        Assert.Equal(TrackTargetStatus.UnknownProperty,
            stage.Bind("0", string.Empty, TrackValueKind.Float).Status);
    }

    [Fact]
    public void ATrackPlaysTheMaterialAlongItsKeys()
    {
        Stage stage = new Stage();
        PropertyTrack track = new PropertyTrack
        {
            Source = MaterialTargetSource.SourceId,
            Target = "0",
            PropertyPath = "Roughness",
            Kind = TrackValueKind.Float,
        };
        track.Channels[0].AddKey(new CurveKey(0.0f, 0.0f));
        track.Channels[0].AddKey(new CurveKey(1.0f, 1.0f));
        TrackTarget target = new TrackTarget();
        TrackTargets.Resolve(stage.Scene, track, target);

        Assert.True(TrackTargets.Apply(stage.Scene, target, stage.Entity, track, 0.25f));
        Assert.True(stage.Meshes.Get(stage.Entity).FindMaterialProperty(0, "Roughness",
            out Float4 quarter));
        Assert.True(Near(quarter.X, 0.25f));
    }

    [Fact]
    public void TheEditorsAreOfferedEachSlotsAnimatableProperties()
    {
        Stage stage = new Stage();
        List<PropertyTargetInfo> targets = [];
        PropertyTargetSources.Find(MaterialTargetSource.SourceId)!
            .Targets(stage.Scene, stage.Entity, targets);

        PropertyTargetInfo slot = Assert.Single(targets);
        Assert.Equal("0", slot.Name);
        Assert.NotNull(slot.Properties);
        Dictionary<string, TrackValueKind> offered = [];
        foreach (AnimatablePropertyInfo property in slot.Properties!)
        {
            Assert.Equal(MaterialTargetSource.SourceId, property.Source);
            Assert.Equal("0", property.Target);
            offered[property.PropertyPath] = property.Kind;
        }

        Assert.Equal(TrackValueKind.Float, offered["Roughness"]);
        Assert.Equal(TrackValueKind.Float3, offered["UvOffset"]);
        Assert.Equal(TrackValueKind.Color, offered["BaseColor"]);
        Assert.Equal(TrackValueKind.Color, offered["EmissiveColor"]);
        Assert.False(offered.ContainsKey("Albedo"), "a texture is not animated");
    }

    [Fact]
    public void GameCodeSetsAFloatOrAColourWithoutASize()
    {
        Stage stage = new Stage();
        Assert.True(stage.Meshes.SetMaterialFloat(stage.Entity, 0, "Roughness", 0.75f));
        Assert.True(stage.Meshes.SetMaterialFloat4(stage.Entity, 0, "BaseColor",
            new Float4(1.0f, 0.0f, 0.0f, 0.5f)));
        Assert.True(stage.Meshes.Get(stage.Entity).FindMaterialProperty(0, "Roughness",
            out Float4 roughness));
        Assert.True(Near(roughness.X, 0.75f));
        Assert.True(stage.Meshes.Get(stage.Entity).FindMaterialProperty(0, "BaseColor",
            out Float4 tint));
        Assert.True(Near(tint.W, 0.5f));
        Assert.False(stage.Meshes.SetMaterialFloat(stage.Scene.CreateEntity("bare"), 0,
            "Roughness", 1.0f));
        Assert.Same(stage.Material, stage.Meshes.MaterialIn(stage.Entity, 0));
        Assert.Null(stage.Meshes.MaterialIn(stage.Entity, 1));
    }
}
