using System;
using Diligent.Audio;
using Xunit;

namespace Diligent.Engine.DefaultApp.Tests;

/// The application plays audio through the active backend, and registers miniaudio for itself when
/// nothing registered one, taking it out again as it shuts down; one registered before it stays.
[Collection("DefaultApp")]
public sealed class AudioBackendRegistrationTests
{
    [Fact]
    public void WithNoBackendTheApplicationRegistersMiniaudioUntilItShutsDown()
    {
        // The suite's backend, out of the way.
        Assert.True(MiniaudioAudioBackend.Unregister());
        try
        {
            Assert.Null(AudioBackends.Active);
            RunApplication(() =>
            {
                // The application registered one.
                Assert.NotNull(AudioBackends.Active);
                Assert.Equal(MiniaudioAudioBackend.Id, AudioBackends.Active.Id);
            });

            // And took it out again.
            Assert.Null(AudioBackends.Active);
        }
        finally
        {
            MiniaudioAudioBackend.Register();
        }
    }

    [Fact]
    public void ABackendRegisteredBeforeTheApplicationStays()
    {
        Assert.Equal(MiniaudioAudioBackend.Id, AudioBackends.Active?.Id); // the suite's
        RunApplication(() => Assert.Equal(MiniaudioAudioBackend.Id, AudioBackends.Active?.Id));

        // Not the application's to take out.
        Assert.NotNull(AudioBackends.Active);
        Assert.Equal(MiniaudioAudioBackend.Id, AudioBackends.Active.Id);
    }

    private static void RunApplication(Action whileRunning)
    {
        using StubHost host = new StubHost();
        using DefaultApplication app = new DefaultApplication();
        app.Configure(host);
        host.Subsystems.Startup();
        app.OnStartup(host);
        whileRunning();
        host.Subsystems.Shutdown();
        app.OnShutdown(host);
    }
}
