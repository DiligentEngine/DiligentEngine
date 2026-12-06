using System;
using Diligent.Core.Serialization;
using Xunit;

namespace Diligent.Content.Tests;

/// A database resolves stored type names through the registry it was GIVEN, not through a global.
///
/// Reaching for the global directly would quietly remove the ability to run two databases with
/// different registrations in one process, which the Settings and Core IO suites both depend on:
/// the capability is load bearing rather than theoretical.
[Collection("Content")]
public class InjectedRegistryTests
{
    /// Two databases over the same files, one able to construct the stored type and one not.
    /// Nothing global changes, and neither affects the other.
    [Fact]
    public void TwoDatabasesCanCarryDifferentRegistrations()
    {
        using ContentFixture fixture = new ContentFixture("scratch_content_registry", false);

        SerializableRegistry knowing = new SerializableRegistry();
        knowing.Register(TestAsset.StableTypeId, () => new TestAsset());

        // Deliberately empty: this is the build that has never heard of the type.
        SerializableRegistry ignorant = new SerializableRegistry();

        Guid id;
        {
            ContentDatabase database = fixture.Open(knowing);
            Instance? instance = database.RootGroup.CreateInstance("thing",
                "Diligent.Content.Tests.TestAsset");
            Assert.NotNull(instance);
            id = instance.Id;

            TestAsset asset = new TestAsset { Width = 7 };
            Assert.True(instance.WriteObject(asset).IsOk);
        }

        {
            ContentDatabase database = fixture.Open(knowing);
            ISerializable? read = database.GetInstance(id)!.ReadObject();
            Assert.NotNull(read); // the registry that knows the type builds it
            Assert.Equal(7, ((TestAsset)read).Width);
        }

        {
            ContentDatabase database = fixture.Open(ignorant);

            // Null is the ordinary answer for a payload whose type this build does not have, and
            // it must not be affected by the other database having it.
            Assert.Null(database.GetInstance(id)!.ReadObject());
        }
    }

    /// The database exposes what it was given, so a caller can register into the same table the
    /// database will resolve through.
    [Fact]
    public void ADatabaseExposesItsRegistry()
    {
        using ContentFixture fixture = new ContentFixture("scratch_content_registry_expose",
            false);

        SerializableRegistry own = new SerializableRegistry();
        ContentDatabase database = fixture.Open(own);
        Assert.Same(own, database.Serializables);

        ContentDatabase byDefault = fixture.Open();

        // The global is the default, which the Beef reached for as a namespace-scope accessor and
        // C# reaches through Current.
        Assert.Same(GlobalSerializableRegistry.Current, byDefault.Serializables);
    }
}
