using System;
using Diligent.Content;
using Diligent.Core.Logging;
using Diligent.Materials.Resource;
using Diligent.Pipeline.Core;

namespace Diligent.Materials.Pipeline;

/// The materials domain's New Asset creators, from the runtime presets: a material on each built-in
/// ("PBR Material" on "forward", "Unlit Material", "Phong Material"). Under Materials/ unless a
/// group was picked.
public static class MaterialCreators
{
    public static void Register(AssetCreatorRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);

        foreach (BuiltinShadingInfo builtin in MaterialPresets.BuiltinShadings)
        {
            BuiltinShading shading = builtin.Shading;
            _ = registry.Register(new AssetCreator($"{builtin.Label} Material", "Materials",
                typeof(MaterialAsset),
                context => CreateMaterial(context, shading)).Under("Materials"));
        }
    }

    private static Instance? CreateMaterial(AssetCreationContext context, BuiltinShading shading)
    {
        Group? target = context.Target;
        if (target == null)
        {
            return null;
        }

        string name = target.UniqueInstanceName(context.NameOr("Material"));
        Instance? instance = target.CreateInstance(name, typeof(MaterialAsset).FullName!);
        if (instance == null)
        {
            return null;
        }

        Material built = MaterialPresets.CreateBuiltin(shading, name);
        MaterialAsset asset = new MaterialAsset();
        MaterialSource.FromMaterial(built, default, asset.Source);
        if (!instance.WriteObject(asset).IsOk)
        {
            return null;
        }

        string label = MaterialPresets.BuiltinShadingOf(shading).Label;
        string path = instance.GetPath();
        GlobalLogger.Log(LogLevel.Information,
            $"Pipeline: created {label} material '{path}'");
        return instance;
    }
}
