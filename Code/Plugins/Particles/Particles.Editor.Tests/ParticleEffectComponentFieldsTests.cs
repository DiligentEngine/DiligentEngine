using System.Collections.Generic;
using Diligent.Editor.App;
using Xunit;
using PropertyInfo = Diligent.GUI.PropertyInfo;

namespace Particles.Tests;

/// What the particle effect's inspector lists: its authored fields, not the effect the manager
/// cloned, the instance it simulates, what the clone was made from or a borrowed atlas handle. The
/// three objects showed as groups of runtime state and the handle as a "No editor for" row.
public sealed class ParticleEffectComponentFieldsTests
{
    [Fact]
    public void TheInspectorListsTheAuthoredFieldsAndNoneOfTheRuntimeState()
    {
        object owner = new ParticleEffectComponent();
        FieldPropertySource source = new FieldPropertySource(typeof(ParticleEffectComponent), 1,
            _ => owner, apply => apply(0, owner));
        List<PropertyInfo> rows = [];
        source.GetProperties(string.Empty, rows);
        List<string> names = [];
        foreach (PropertyInfo row in rows)
        {
            names.Add(row.Name);
        }

        foreach (string runtime in new[] { "Effect", "Instance", "Texture", "OwnedEffect",
            "AttachedResource" })
        {
            Assert.DoesNotContain(runtime, names);
        }

        foreach (string authored in new[] { "EffectAsset", "Mesh", "Material", "Visible" })
        {
            Assert.Contains(authored, names);
        }
    }
}
