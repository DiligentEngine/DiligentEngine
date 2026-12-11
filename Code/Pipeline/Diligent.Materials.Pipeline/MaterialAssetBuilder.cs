using System;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Logging;
using Diligent.Core.Serialization;
using Diligent.Materials.Resource;
using Diligent.Pipeline.Core;
using Diligent.Shaders.Resource;

namespace Diligent.Materials.Pipeline;

/// Cooks the authored material into its product. A material on a built-in shader (a nil shader id)
/// is its authored source; one on a custom shader is laid out by that shader's cooked property
/// table, so it always matches what the shader reads.
public sealed class MaterialAssetBuilder : IAssetBuilder
{
    public Type AssetType => typeof(MaterialAsset);

    public Type ProductType => typeof(MaterialSource);

    /// Its scan reads only the asset, so the cook keeps it while the asset is unchanged.
    public bool ScanReadsOnlyTheAsset => true;

    /// Two: the property arrays carry full names now, and the reader REFUSES a product cooked under
    /// the older record version, so the recipe hash has to change to re-cook it. Three: a material
    /// on a custom shader is laid out by the shader's property table. Four: MaterialSource four, the
    /// effect groups, and PBR's wind lanes migrated into one.
    public int Version => 4;

    /// A bound texture is a runtime REFERENCE: its product has to exist, but editing the texture
    /// never re-cooks the material, since the factory re-binds when it loads. A custom shader is
    /// READ: its property table lays the product out, so a shader edit (a property added, removed or
    /// retyped) re-cooks the material.
    public void ScanDependencies(Asset asset, AssetBuildContext context,
        AssetDependencies outDeps)
    {
        ArgumentNullException.ThrowIfNull(outDeps);

        MaterialAsset material = (MaterialAsset)asset;
        foreach (Guid id in material.Source.TextureIds)
        {
            if (id != Guid.Empty)
            {
                outDeps.References.Add(id);
            }
        }

        if (material.Source.ShaderId != Guid.Empty)
        {
            outDeps.Reads.Add(material.Source.ShaderId);
        }
    }

    public Result Build(Asset asset, AssetBuildContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Output == null)
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        MaterialAsset material = (MaterialAsset)asset;

        // A built-in shader: the authored source is the runtime source.
        if (material.Source.ShaderId == Guid.Empty)
        {
            return context.Output.WriteObject(material.Source);
        }

        // A custom shader: its cooked property table is the layout, the asset the values.
        Instance? instance = context.Database?.GetInstance(material.Source.ShaderId);
        ISerializable? read = instance?.ReadObject();
        if (read is not ShaderSource shader)
        {
            string name = material.Source.Name;
            GlobalLogger.Log(LogLevel.Error,
                $"Materials: material '{name}': its shader has not cooked - cook failed");
            return Result.Fail(ErrorCode.NotFound);
        }

        MaterialSource product = new MaterialSource();
        MaterialShaderLayout.LayOut(material.Source, shader, product);
        return context.Output.WriteObject(product);
    }
}
