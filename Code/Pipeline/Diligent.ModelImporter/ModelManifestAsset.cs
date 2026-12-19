using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Models.Resource;
using Diligent.Pipeline.Core;
using Diligent.Pipeline.Importer;
using static Diligent.Core.IO.FileSystem;

namespace Diligent.ModelImporter;

/// The source asset an import writes for the model as a whole: the manifest it produced, plus the
/// decisions that produced it.
///
/// The identities inside are SOURCE identities, and the cook writes the manifest through unchanged,
/// so a source identity and its product's are the same one. That is what lets a material written at
/// import already name the textures written beside it.
[DisplayName("Model")]
[Serialized]
public sealed partial class ModelManifestAsset : Asset
{
    /// The manifest the cook writes out verbatim. The file name beside it is the model file the
    /// import read, which is also the seed a re-import starts from.
    public ModelManifestSource Manifest = new ModelManifestSource();

    /// Re-import memory: the review dialog's decisions from the import that wrote this, which a
    /// re-import merges onto the fresh plan instead of asking again.
    public ImportPlan ImportSelection = new ImportPlan();

    /// What the import that wrote this made in the model's folder, by identity: its meshes,
    /// materials, textures, skeleton, clips and contributions. A re-import removes what the one
    /// before it made and it no longer does, so parts a changed file dropped do not pile up.
    [Appended]
    public List<Guid> Imported = [];

    /// Parallel to the manifest's materials: a hash of each material's file as the import wrote
    /// it, nought for none. A re-import keeps a material whose file no longer matches, which is
    /// one the user has changed since (its shader, its values), and refreshes one that does.
    [Appended]
    public List<ulong> MaterialWritten = [];

    /// A .gltf's sidecars, which sit beside it and move with it; a .glb holds its own.
    public override void CompanionFiles(string fileOnDisk, List<string> outFiles)
    {
        if (!string.Equals(ImportPaths.ExtensionLower(fileOnDisk), "gltf",
            StringComparison.Ordinal))
        {
            return;
        }

        List<byte> bytes = [];
        if (!ReadFile(fileOnDisk, bytes).IsOk)
        {
            return;
        }

        GltfSidecars.Uris(Encoding.UTF8.GetString(CollectionsMarshal.AsSpan(bytes)), outFiles);
    }
}
