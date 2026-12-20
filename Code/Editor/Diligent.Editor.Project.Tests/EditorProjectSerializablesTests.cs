using System;
using System.Collections.Generic;
using Diligent.Core.Serialization;
using Xunit;

namespace Diligent.Editor.Project.Tests;

/// The headless project half's registry: every type it registers is instantiable, and its sections
/// are among them.
public sealed class EditorProjectSerializablesTests
{
    /// A section the store cannot make aborts every later load at it and drops the sections after,
    /// which is the empty project list incident.
    [Fact]
    public void EveryRegisteredSectionTypeIsInstantiable()
    {
        SerializableRegistry registry = new SerializableRegistry();
        EditorProjectSerializables.RegisterAll(registry);
        List<ulong> ids = [];
        registry.CopyIds(ids);
        Assert.NotEmpty(ids);
        foreach (ulong id in ids)
        {
            Assert.NotNull(registry.Create(id));
        }

        foreach (Type type in (Type[])[typeof(McpFolderAnswers), typeof(ExportPresetSet)])
        {
            Assert.True(registry.IsRegistered(TypeId.Of(type.FullName!)), type.Name);
        }
    }
}
