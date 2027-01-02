namespace Diligent.Editor.Audio.Tests;

using System.Runtime.CompilerServices;
using Diligent.Audio;

/// The backend this suite's audio engines play through, registered as its plugin's part would be.
internal static class SuiteAudioBackend
{
    [ModuleInitializer]
    internal static void Register() => MiniaudioAudioBackend.Register();
}
