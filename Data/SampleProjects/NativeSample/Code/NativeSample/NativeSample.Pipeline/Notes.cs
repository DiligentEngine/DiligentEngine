using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Pipeline.Core;
using Diligent.Pipeline.Importer;

namespace NativeSample.Notes;

/// A note as the editor authors it: a line of text, the game's own asset type.
[Category("Native Sample")]
[DisplayName("Note")]
[Serialized]
public sealed partial class NoteAsset : Asset
{
    public string Text = "A note from the game's own code";
}

/// A note as the game reads it, cooked.
[Serialized]
public sealed partial class NoteProduct
{
    public string Text = string.Empty;
}

/// Cooks a note: its text, as written.
public sealed class NoteBuilder : IAssetBuilder
{
    public Type AssetType => typeof(NoteAsset);

    public Type ProductType => typeof(NoteProduct);

    public Result Build(Asset asset, AssetBuildContext context)
    {
        ArgumentNullException.ThrowIfNull(asset);
        ArgumentNullException.ThrowIfNull(context);

        if (context.Output == null)
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        NoteProduct product = new NoteProduct { Text = ((NoteAsset)asset).Text };
        return context.Output.WriteObject(product);
    }
}

/// The note types' registration, which the Pipeline part's load runs (recorded and reversed).
[SerializableRegistry]
public static partial class NoteTypes
{
}

/// File > New's creator, and the walk over a project's notes the Tooling and Editor parts share.
public static class ProjectNotes
{
    /// The creator's label, as File > New and asset_create name it.
    public const string Creator = "Native Sample Note";

    /// The note type's name, as instances record it.
    public static string TypeName => typeof(NoteAsset).FullName!;

    /// Adds the creator to the host's pipeline registries.
    public static void AddCreator(PipelinePluginServices services)
    {
        ArgumentNullException.ThrowIfNull(services);

        _ = services.AddCreator(new AssetCreator(Creator, "Native Sample", typeof(NoteAsset),
            Create).Under("Notes"));
    }

    /// Every note under `group`, its subgroups included, into `outNotes`.
    public static void Collect(Group group, List<Instance> outNotes)
    {
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(outNotes);

        string typeName = TypeName;
        foreach (Instance instance in group.Instances)
        {
            if (instance.TypeName == typeName)
            {
                outNotes.Add(instance);
            }
        }

        foreach (Group child in group.Groups)
        {
            Collect(child, outNotes);
        }
    }

    /// A new note with the default text in the target group, under the next free name.
    private static Instance? Create(AssetCreationContext context)
    {
        Group? target = context.Target;
        if (target == null)
        {
            return null;
        }

        Instance? instance = target.CreateInstance(
            target.UniqueInstanceName(context.NameOr("Note")), TypeName);
        if (instance == null)
        {
            return null;
        }

        return instance.WriteObject(new NoteAsset()).IsOk ? instance : null;
    }
}
