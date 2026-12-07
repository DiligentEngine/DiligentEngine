namespace Diligent.Scenes.Resource;

/// How a scene stream is encoded on disk.
///
/// A SOURCE is text, because a source is diffed and merged by people. A staged or cooked
/// product, and an in memory snapshot, is binary. One serialization path feeds both, so
/// the two encodings cannot describe different worlds.
public enum SceneStreamEncoding : byte
{
    Binary,
    Text,
}
