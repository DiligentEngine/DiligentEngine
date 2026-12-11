using System;
using System.Reflection;
using Diligent.Core;
using Xunit;

namespace Diligent.Engine.Render.Tests;

/// What the render components show a reader. A borrowed per frame field (a skinning palette, a
/// pose pool) is nothing a person can read or set, so the inspector and the MCP tools must not
/// offer it.
///
/// The Beef looked for POINTER fields, which is what it borrowed with. The port borrows with
/// `ReadOnlyMemory&lt;T&gt;`, so that is what this counts; the question asked is the same one.
public sealed class ComponentFieldsTests
{
    [Fact]
    public void AMeshComponentsBorrowedArraysAreHidden()
    {
        // A mesh reads its bone palette from its source when drawn: it holds no borrowed
        // arrays.
        BorrowedFields(typeof(MeshComponent), out int count, out int hidden);
        Assert.Equal(0, count);

        BorrowedFields(typeof(InstancedMeshComponent), out count, out hidden);

        // The pose pool and last frame's.
        Assert.Equal(2, count);
        Assert.Equal(count, hidden);
    }

    /// The public borrowed-array fields of `type`, and how many of them are [Hidden].
    private static void BorrowedFields(Type type, out int count, out int hidden)
    {
        count = 0;
        hidden = 0;
        foreach (FieldInfo field in type.GetFields(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!field.FieldType.IsGenericType
                || (field.FieldType.GetGenericTypeDefinition() != typeof(ReadOnlyMemory<>)))
            {
                continue;
            }

            count++;
            if (field.GetCustomAttribute<HiddenAttribute>() != null)
            {
                hidden++;
            }
        }
    }
}
