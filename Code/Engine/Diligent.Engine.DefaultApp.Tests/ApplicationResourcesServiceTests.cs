using Diligent.Resource;
using Xunit;

namespace Diligent.Engine.DefaultApp.Tests;

/// The application offers its subsystems its current resource manager (the audio subsystem reads
/// the project's bus layout through it), from Configure until it shuts down.
[Collection("DefaultApp")]
public sealed class ApplicationResourcesServiceTests
{
    [Fact]
    public void TheApplicationOffersItsResourcesUntilItShutsDown()
    {
        using StubHost host = new StubHost();
        using DefaultApplication app = new DefaultApplication();
        app.Configure(host);
        host.Subsystems.Startup();
        app.OnStartup(host);
        ApplicationResources? service = host.Subsystems.GetService<ApplicationResources>();
        Assert.NotNull(service);
        Assert.Same(app.Resources, service.Get());
        host.Subsystems.Shutdown();
        app.OnShutdown(host);
        Assert.Null(host.Subsystems.GetService<ApplicationResources>());
    }
}
