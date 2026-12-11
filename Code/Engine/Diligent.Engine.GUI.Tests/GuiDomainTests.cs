using Diligent.Engine.Domain;
using Diligent.GUI.Resources;
using Diligent.Resource;
using Xunit;

namespace Diligent.Engine.GUI.Tests;

/// The gui domain as the engine composition reads it.
public sealed class GuiDomainTests
{
    [Fact]
    public void TheDomainBringsTheDocumentsAndSheetsResourceModule()
    {
        DomainModule domain = GuiDomain.Module;
        Assert.Equal("gui", domain.Id);
        bool documents = false;
        foreach (ResourceModule library in domain.Resources)
        {
            documents = documents || ReferenceEquals(library, GuiResources.Module);
        }

        Assert.True(documents);
        Assert.True(domain.HasScene, "its components");
    }
}
