using System;
using System.Reflection;
using Diligent.Core.Reflection;
using Xunit;

namespace Diligent.Core.Generators.Tests;

/// The reference walks the generator writes: what they visit, that they compile and register as
/// their assembly loads, and that a visitor's change reaches the field it was given, a private one
/// included. The probe declares its own Ref and EntityRef, in the namespaces the generator knows
/// them by, since this project does not reference the modules that hold the real ones.
public class ReferenceWalkGeneratorTests
{
    private const string Preamble = """
        using System;
        using System.Collections.Generic;
        using Diligent.Core;

        namespace Diligent.Resource
        {
            public struct Ref<T>
            {
                public Guid Id;
            }

            public sealed class IdReferenceAttribute : Attribute
            {
            }

            [IdReference]
            public struct SceneRef
            {
                public Guid Id;
            }
        }

        namespace Diligent.Scenes
        {
            public struct EntityRef
            {
                public Guid Id;
            }
        }

        namespace Probe
        {
            public sealed class Mesh
            {
            }
        """;

    private const string Postamble = """
        }
        """;

    private static readonly Guid Template = new Guid("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Live = new Guid("22222222-2222-2222-2222-222222222222");

    [Fact]
    public void AWalkVisitsEveryReferenceItHoldsAndSkipsAHiddenList()
    {
        GeneratorRun run = Run("""
            public struct Animator
            {
                public Diligent.Resource.Ref<Mesh> Skeleton;
                public Diligent.Scenes.EntityRef Target;
                public List<Diligent.Scenes.EntityRef>? Meshes;
                public Diligent.Resource.SceneRef Next;
                public int Count;

                [Hidden]
                public List<Diligent.Scenes.EntityRef>? Cache;
            }

            public struct Plain
            {
                public int Width;
                public Guid Id;
            }
            """);

        Assert.Empty(run.Errors);
        Assert.Empty(run.Diagnostics);
        string text = run.Only();
        Assert.Contains("[assembly: global::Diligent.Core.Reflection.ReferenceWalked(typeof(global::Probe.Animator))]",
            text, StringComparison.Ordinal);
        Assert.Contains("visitor.Resource(ref value.@Skeleton.Id);", text, StringComparison.Ordinal);
        Assert.Contains("visitor.Entity(ref value.@Target.Id);", text, StringComparison.Ordinal);
        Assert.Contains("var list = value.@Meshes;", text, StringComparison.Ordinal);

        // An id reference names an asset nothing binds, visited as one.
        Assert.Contains("visitor.IdReference(ref value.@Next.Id);", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Cache", text, StringComparison.Ordinal);

        // A type that holds no references has no walk.
        Assert.DoesNotContain("Plain", text, StringComparison.Ordinal);
    }

    [Fact]
    public void AProjectWithNoReferencesWritesNothing()
    {
        GeneratorRun run = Run("""
            public struct Plain
            {
                public int Width;
            }
            """);

        Assert.Empty(run.Errors);
        Assert.Empty(run.Sources);
    }

    [Fact]
    public void AVisitorRemapsPrivateNestedListedAndInheritedReferencesInPlace()
    {
        Assembly probe = GeneratorHarness.Load(new ReferenceWalkGenerator(), Preamble + """
            public struct Row
            {
                public string Name;
                public Diligent.Scenes.EntityRef Entity;
            }

            public struct Rig
            {
                private Diligent.Scenes.EntityRef m_root;
                public readonly Diligent.Scenes.EntityRef Fixed;
                public Diligent.Resource.Ref<Mesh> Mesh;
                public Row Single;
                public List<Row> Rows;
                public List<Diligent.Scenes.EntityRef> Meshes;

                public Rig(Guid id)
                {
                    m_root = new Diligent.Scenes.EntityRef { Id = id };
                    Fixed = new Diligent.Scenes.EntityRef { Id = id };
                    Mesh = new Diligent.Resource.Ref<Mesh> { Id = id };
                    Single = new Row { Name = "single", Entity = new Diligent.Scenes.EntityRef { Id = id } };
                    Rows = [new Row { Name = "row", Entity = new Diligent.Scenes.EntityRef { Id = id } }];
                    Meshes = [new Diligent.Scenes.EntityRef { Id = id }];
                }

                public Guid[] Ids() =>
                    [m_root.Id, Fixed.Id, Single.Entity.Id, Rows[0].Entity.Id, Meshes[0].Id];

                public Guid MeshId => Mesh.Id;
            }

            public class Base
            {
                public Diligent.Scenes.EntityRef Owner;
            }

            public sealed class Derived : Base
            {
                public Diligent.Scenes.EntityRef Other;
            }

            public class Cast
            {
                public Diligent.Scenes.EntityRef Stage;
            }

            public sealed class Actor : Cast
            {
                public Diligent.Scenes.EntityRef Who;
            }

            public sealed class Sequence
            {
                public List<Cast?> Members = [];
            }
            """ + Postamble);

        Remap remap = new Remap();

        // A struct, walked in its box: private, readonly, nested, listed and listed-in-a-struct.
        object rig = Activator.CreateInstance(probe.GetType("Probe.Rig")!, Template)!;
        ReferenceWalk.WalkObject(rig, remap);
        Guid[] ids = (Guid[])rig.GetType().GetMethod("Ids")!.Invoke(rig, null)!;
        Assert.All(ids, id => Assert.Equal(Live, id));

        // A resource is visited as a resource, never remapped as an entity.
        Assert.Equal(Template, (Guid)rig.GetType().GetProperty("MeshId")!.GetValue(rig)!);
        Assert.Equal(1, remap.Resources);

        // A class walks its base's fields too.
        object derived = Activator.CreateInstance(probe.GetType("Probe.Derived")!)!;
        SetEntity(derived, "Owner", Template);
        SetEntity(derived, "Other", Template);
        ReferenceWalk.WalkObject(derived, remap);
        Assert.Equal(Live, GetEntity(derived, "Owner"));
        Assert.Equal(Live, GetEntity(derived, "Other"));

        // A list is walked by what each element is: a subclass's own references too.
        object sequence = Activator.CreateInstance(probe.GetType("Probe.Sequence")!)!;
        object actor = Activator.CreateInstance(probe.GetType("Probe.Actor")!)!;
        SetEntity(actor, "Who", Template);
        object members = sequence.GetType().GetField("Members")!.GetValue(sequence)!;
        _ = members.GetType().GetMethod("Add")!.Invoke(members, [actor]);
        ReferenceWalk.WalkObject(sequence, remap);
        Assert.Equal(Live, GetEntity(actor, "Who"));
    }

    [Fact]
    public void ATypeHoldingReferencesThatGeneratedCodeCannotNameIsReported()
    {
        GeneratorRun run = Run("""
            public sealed class Outer
            {
                private struct Hidden
                {
                    public Diligent.Scenes.EntityRef Target;
                }
            }
            """);

        Assert.Empty(run.Errors);
        Assert.True(run.HasDiagnostic("DLG0009"));
    }

    private static GeneratorRun Run(string body) =>
        GeneratorHarness.Run(new ReferenceWalkGenerator(), Preamble + body + Postamble);

    private static void SetEntity(object owner, string field, Guid id)
    {
        FieldInfo info = owner.GetType().GetField(field)!;
        object reference = info.GetValue(owner)!;
        reference.GetType().GetField("Id")!.SetValue(reference, id);
        info.SetValue(owner, reference);
    }

    private static Guid GetEntity(object owner, string field)
    {
        object reference = owner.GetType().GetField(field)!.GetValue(owner)!;
        return (Guid)reference.GetType().GetField("Id")!.GetValue(reference)!;
    }

    /// Remaps the template's entity to the live one and counts the resources it is shown.
    private sealed class Remap : IReferenceVisitor
    {
        public int Resources { get; private set; }

        public void Resource(ref Guid id) => Resources++;

        public void IdReference(ref Guid id)
        {
        }

        public void Entity(ref Guid id)
        {
            if (id == Template)
            {
                id = Live;
            }
        }
    }
}
