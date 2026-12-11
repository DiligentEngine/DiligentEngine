using System;
using System.Reflection;
using Diligent.Core;
using Xunit;

namespace Diligent.Engine.Physics.Tests;

/// What the physics components show a reader. The body, character and joint handles are the physics
/// world's, made when simulation starts: nothing a person can read or set, so the inspector and the
/// MCP tools must not offer them.
[Collection("EnginePhysics")]
public sealed class ComponentFieldsTests
{
    [Fact]
    public void ThePhysicsWorldsHandlesAreHidden()
    {
        Assert.True(Hidden(typeof(RigidBodyComponent), "Body"));
        Assert.True(Hidden(typeof(CharacterComponent), "Character"));
        Assert.True(Hidden(typeof(JointComponent), "Joint"));
    }

    private static bool Hidden(Type type, string name)
    {
        FieldInfo? field = type.GetField(name);
        return (field != null) && (field.GetCustomAttribute<HiddenAttribute>() != null);
    }
}
