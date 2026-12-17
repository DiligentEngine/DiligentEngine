using System;
using System.Linq;
using Diligent.Core;
using Diligent.Resource;
using Diligent.Scenes;
using Xunit;

namespace Diligent.Behavior.Tests;

/// A behaviour's [BehaviorProperty] fields: every type one may be, read and written where it is
/// through generated code, beside what a class declares in code.
public sealed class BehaviorPropertyFieldTests
{
    [Fact]
    public void EveryMarkedFieldIsAPropertyOfItsKindInOrderABasesFirst()
    {
        FieldProbe probe = new FieldProbe();

        Assert.Equal(
            [
                ("worth", BehaviorValueKind.Float), ("armed", BehaviorValueKind.Bool),
                ("lives", BehaviorValueKind.Int), ("score", BehaviorValueKind.Int),
                ("label", BehaviorValueKind.Text), ("mode", BehaviorValueKind.Int),
                ("offset", BehaviorValueKind.Float3), ("plane", BehaviorValueKind.Float4),
                ("tint", BehaviorValueKind.Float4), ("friend", BehaviorValueKind.Entity),
                ("clip", BehaviorValueKind.Asset), ("prefab", BehaviorValueKind.Asset),
                ("computed", BehaviorValueKind.Float),
            ],
            probe.Properties.Bindings.Select(b => (b.Name, b.Kind)));

        // Only the one that asks for it travels, and an override finds each by its name's hash.
        Assert.Equal(["lives"],
            probe.Properties.Bindings.Where(b => b.Replicated).Select(b => b.Name));
        Assert.Same(probe.Properties.Find("lives"),
            probe.Properties.FindByHash(BehaviorPropertyNames.HashOf("lives")));
    }

    [Fact]
    public void AValueReadsFromTheFieldAndWritesToIt()
    {
        FieldProbe probe = new FieldProbe();
        Guid prefab = Guid.NewGuid();
        Guid clip = Guid.NewGuid();
        EntityHandle friend = new EntityHandle(7, 3);

        // What the field was initialised with is the default.
        Assert.Equal(5.0f, Read(probe, "worth").AsFloat());
        Assert.Equal((long)Mode.Slow, Read(probe, "mode").AsInt());

        Write(probe, "worth", BehaviorValue.FromFloat(8.0f));
        Write(probe, "armed", BehaviorValue.FromBool(true));
        Write(probe, "lives", BehaviorValue.FromInt(-2));
        Write(probe, "score", BehaviorValue.FromInt(1L << 40));
        Write(probe, "label", BehaviorValue.FromText("north"));
        Write(probe, "mode", BehaviorValue.FromInt((long)Mode.Fast));
        Write(probe, "offset", BehaviorValue.FromFloat3(new Float3(1.0f, 2.0f, 3.0f)));
        Write(probe, "plane", BehaviorValue.FromFloat4(new Float4(4.0f, 5.0f, 6.0f, 7.0f)));
        Write(probe, "tint", BehaviorValue.FromFloat4(new Float4(0.1f, 0.2f, 0.3f, 0.4f)));
        Write(probe, "friend", BehaviorValue.FromEntity(friend));
        Write(probe, "clip", BehaviorValue.FromAsset(clip));
        Write(probe, "prefab", BehaviorValue.FromAsset(prefab));

        Assert.Equal(
            (8.0f, true, -2, 1L << 40, "north", Mode.Fast), probe.Plain);
        Assert.Equal(new Float3(1.0f, 2.0f, 3.0f), probe.Offset);
        Assert.Equal(new Float4(4.0f, 5.0f, 6.0f, 7.0f), probe.Plane);
        Assert.Equal(new Color(0.1f, 0.2f, 0.3f, 0.4f), probe.Tint);
        Assert.Equal(friend, probe.Friend);
        Assert.Equal(clip, probe.Clip.Id);
        Assert.Equal(prefab, probe.Prefab);

        // And each reads back as it was written.
        Assert.Equal((long)Mode.Fast, Read(probe, "mode").AsInt());
        Assert.Equal(0.3f, Read(probe, "tint").AsFloat4().Z);
        Assert.Equal(clip, Read(probe, "clip").AsAsset());

        // Another behaviour of the class keeps its own.
        Assert.Equal(5.0f, Read(new FieldProbe(), "worth").AsFloat());
    }

    /// A reference pointed at another asset lets go of the one it had; written the same, it keeps
    /// what it is bound to.
    [Fact]
    public void AReferenceLetsGoOfItsAssetWhenItNamesAnother()
    {
        FieldProbe probe = new FieldProbe();
        Guid id = Guid.NewGuid();
        object bound = new object();
        Write(probe, "clip", BehaviorValue.FromAsset(id));
        probe.Clip.SetDirect(bound);

        Write(probe, "clip", BehaviorValue.FromAsset(id));
        Assert.Same(bound, probe.Clip.Get);

        Write(probe, "clip", BehaviorValue.FromAsset(Guid.NewGuid()));
        Assert.Null(probe.Clip.Get);
    }

    /// Declared in code under a field's name, a property takes the field's place.
    [Fact]
    public void APropertyDeclaredInCodeReplacesTheFieldOfItsName()
    {
        FieldProbe probe = new FieldProbe();
        int count = probe.Properties.Count;
        probe.Properties.Bind("worth", () => 99.0f, _ => { });

        Assert.Equal(count, probe.Properties.Count);
        Assert.Equal(99.0f, Read(probe, "worth").AsFloat());
        Assert.Null(probe.Properties.Find("worth")!.Field);
        Assert.Equal("m_lives", probe.Properties.Find("lives")!.Field!.FieldName);
    }

    private static BehaviorValue Read(Behavior behavior, string name)
    {
        Assert.True(behavior.Properties.TryRead(name, out BehaviorValue value), name);
        return value;
    }

    private static void Write(Behavior behavior, string name, BehaviorValue value) =>
        Assert.True(behavior.Properties.TryWrite(name, value), name);

    internal enum Mode : byte
    {
        Slow = 2,
        Fast = 200,
    }

    internal abstract class ProbeBase : EntityBehavior
    {
        [BehaviorProperty]
        private float m_worth = 5.0f;

        protected float Worth => m_worth;
    }

    internal sealed class FieldProbe : ProbeBase
    {
        [BehaviorProperty]
        private bool m_armed;

        [BehaviorProperty(Replicated = true)]
        private int m_lives = 3;

        [BehaviorProperty]
        private long m_score;

        [BehaviorProperty("label")]
        private string m_title = string.Empty;

        [BehaviorProperty]
        private Mode m_mode = Mode.Slow;

        [BehaviorProperty]
        public Float3 Offset;

        [BehaviorProperty]
        public Float4 Plane;

        [BehaviorProperty]
        public Color Tint;

        [BehaviorProperty]
        public EntityHandle Friend = EntityHandle.Invalid;

        [BehaviorProperty]
        public Ref<object> Clip;

        [BehaviorProperty, References("Diligent.Scenes.Resource.Prefab")]
        public Guid Prefab;

        /// Not a property.
        public float Spin = 1.0f;

        public FieldProbe()
        {
            Properties.Bind("computed", () => Spin * 2.0f, value => Spin = value / 2.0f);
        }

        public (float, bool, int, long, string, Mode) Plain =>
            (Worth, m_armed, m_lives, m_score, m_title, m_mode);
    }
}
