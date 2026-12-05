using System;
using System.Text;
using Diligent.Core.Serialization;
using Xunit;

namespace Diligent.Core.Tests;

/// The type id hash. Every stored object is keyed by one of these, so the function is part of the
/// FORMAT: changing it does not break a build, it silently orphans every asset already written.
public class TypeIdTests
{
    /// Pinned literals rather than a self consistent round trip. A test that only checks
    /// TypeId.Of(x) == TypeId.Of(x) passes just as happily after the hash has changed, which is
    /// the one thing worth catching here.
    ///
    /// The names are the Beef's own vectors, left as they stand, which makes this a test that the
    /// two implementations are the same function and not merely two self-consistent ones. The
    /// names the engine will actually feed it move with the namespaces, and whether that matters
    /// is open question 5.
    [Fact]
    public void TheHashIsPinnedToKnownValues()
    {
        Assert.Equal(0xE60C13FA3470374EUL, TypeId.Of("Sedulous.Core.Tests.SerializableSample"));
        Assert.Equal(0x76F881636413C3F1UL, TypeId.Of("Sedulous.Geometry.StaticMeshSource"));
        Assert.Equal(0xA28470900CAE793DUL, TypeId.Of("Sedulous.Geometry.SkinnedMeshSource"));

        // The empty name is the FNV offset basis, untouched.
        Assert.Equal(0xCBF29CE484222325UL, TypeId.Of(string.Empty));
    }

    /// FNV depends on the multiply WRAPPING. Long names are what push it around the full 64 bits
    /// repeatedly, so this is where a checked multiply would trap.
    [Fact]
    public void ALongNameHashesWithoutTrapping()
    {
        StringBuilder wide = new StringBuilder();
        for (int i = 0; i < 512; i++)
        {
            _ = wide.Append("Diligent.Some.Deeply.Nested.Namespace.TypeName.");
        }

        ulong hash = TypeId.Of(wide.ToString());
        Assert.NotEqual(0UL, hash);
        Assert.NotEqual(0xCBF29CE484222325UL, hash);
    }

    /// Distinct names give distinct ids, including names that differ only in case or by a
    /// namespace separator. A collision here means two types share storage.
    [Fact]
    public void DistinctNamesGiveDistinctIds()
    {
        string[] names =
        [
            "Diligent.Geometry.StaticMeshSource",
            "Diligent.Geometry.SkinnedMeshSource",
            "Diligent.Geometry.staticMeshSource",
            "Diligent.GeometryStaticMeshSource",
            "Diligent.Geometry.StaticMeshSourc",
            "Diligent.Geometry.StaticMeshSourcee",
        ];

        for (int i = 0; i < names.Length; i++)
        {
            for (int j = i + 1; j < names.Length; j++)
            {
                Assert.NotEqual(TypeId.Of(names[i]), TypeId.Of(names[j]));
            }
        }
    }
}
