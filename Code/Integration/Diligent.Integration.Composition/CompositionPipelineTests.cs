using System.Collections.Generic;
using Diligent.Core.Serialization;
using Diligent.Engine.Composition;
using Diligent.Pipeline.Core;
using Diligent.Pipeline.Registration;
using Diligent.Resource;
using Diligent.VFS;
using Xunit;

namespace Diligent.Integration.Composition;

/// The engine's resource factories joined to the pipeline's builders: a cross collection
/// join, so it lives here rather than in an engine suite, which has no business linking the
/// pipeline.
public class CompositionPipelineTests
{
    /// Every cooked form a factory description the composition carries names is a
    /// registered serializable some builder produces: the runtime to asset link the scene
    /// format reference joins, read from the descriptions. The exception is a factory that reads
    /// an AUTHORED record (a prefab document), which no cook builds: that one is asked by its
    /// description rather than constructed.
    [Fact]
    public void EveryFactoryDescriptionsCookedFormIsRegisteredAndSomeBuilderProducesIt()
    {
        // NO TEARDOWN, where the Beef unregistered the pipeline's types at the end of the case:
        // registration is idempotent and the registry is global here, as the pipeline's own
        // registration suite relies on, so what is registered stays.
        EngineComposition.RegisterResourceTypes();
        PipelineRegistration.RegisterPipelineTypes();
        {
            BuilderRegistry builders = new BuilderRegistry();
            PipelineRegistration.RegisterAllBuilders(builders, DataRoot.FindDataRoot());
            Assert.Equal(PipelineRegistration.BuilderCount, builders.Count);

            List<ResourceFactoryDesc> descriptions = [];
            EngineComposition.FactoryDescriptions(descriptions);

            // The Beef's twenty nine less the script project assembly's, which goes with the
            // scripting: the scene's prefabs, the quality levels, the sequences and the GUI's
            // documents and sheets; the particle effect's and the terrain's are their plugins'.
            Assert.Equal(28, descriptions.Count);

            int forms = 0;
            int authored = 0;
            List<string> unbuilt = [];
            foreach (ResourceFactoryDesc desc in descriptions)
            {
                // An authored record is read as it was written, so no builder makes it. The
                // Beef constructed every description that needs no service to ask the factory
                // itself; a description SAYS so here (ResourceFactoryDesc.AuthoredRecord), so
                // nothing is made to find out.
                bool readsAuthored = desc.AuthoredRecord;
                if (readsAuthored)
                {
                    authored++;
                }

                // Every cooked form a description names, not only the first (a texture's factory
                // reads a render texture's record too).
                desc.ForEachCooked(cooked =>
                {
                    forms++;
                    string name = cooked.FullName!;

                    // The cooked form is what the cook stamped and ReadObject reconstructs:
                    // registered.
                    Assert.True(GlobalSerializableRegistry.Current.IsRegistered(
                        TypeId.Of(name)), $"{name} is not registered");
                    if (readsAuthored)
                    {
                        return;
                    }

                    // And some builder produces exactly it: the link from the runtime type to
                    // the asset.
                    bool produced = false;
                    builders.ForEach(builder => produced |= builder.ProductType == cooked);
                    if (!produced)
                    {
                        unbuilt.Add(name);
                    }
                });
            }

            // ONE cooked form has no builder, and the port says why: the behaviour class is
            // cooked from a game's own C# project, which is the greenfield Editor.Behavior row
            // and the one piece of the editor still owed. When that cook lands, this list is
            // empty and the exception goes with it.
            Assert.Equal(["Diligent.Behavior.Resource.BehaviorClassSource"], unbuilt);

            // The Beef's thirty less the script project assembly's.
            Assert.Equal(29, forms);
            Assert.Equal(1, authored);
        }
    }
}
