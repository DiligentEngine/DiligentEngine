using Diligent.Core.Reflection;

namespace Diligent.Audio.Pipeline;

/// The generated catalog of this module's reflected types: the audio import options, which is
/// what an agent reads before writing an importer setting and what the importer's own inspector
/// lays out.
///
/// ADDED WITH THE COMPOSITION: the options carried [Reflect] with no catalog in the project to
/// collect them, which made `type_info AudioImportOptions` answer "no such type" about a type
/// every audio import names. One catalog class per project is the whole mechanism.
[ReflectCatalog]
public static partial class AudioPipelineReflection
{
}
