using Xunit;

namespace Diligent.Engine.Audio.Tests;

/// Every case here stands up a real audio engine, headless, and the serializable registries are
/// process wide, so these cases do not overlap.
[CollectionDefinition("EngineAudio", DisableParallelization = true)]
public sealed class EngineAudioCollection;
