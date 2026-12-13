using System;
using Diligent.Pipeline.Core;

namespace Diligent.Behavior.Pipeline;

/// The behaviour domain's New Asset creator: a class asset at its defaults.
///
/// WITHOUT THIS AN AUTHOR CANNOT MAKE ONE. Found by making a project and trying: asset_create
/// refused with "no single creator makes 'Diligent.Behavior.Pipeline.BehaviorClassAsset'", which
/// is the same refusal the editor's File > New would have had, since both read this registry. The
/// cook could run and nothing could ask it to.
///
/// THE CLASS IS LEFT EMPTY on purpose. A fresh asset cannot know which class in a game's project
/// it stands for, and guessing from the asset's name would cook the wrong class quietly; empty is
/// refused by the cook with a message naming what the project does have, which is the better
/// first experience.
public static class BehaviorCreators
{
    public static void Register(AssetCreatorRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);

        _ = registry.Register(new AssetCreator("Behavior Class", "Behavior",
            typeof(BehaviorClassAsset),
            context => AssetCreator.CreateWritten(context.Target, context.NameOr("Behavior"),
                typeof(BehaviorClassAsset), new BehaviorClassAsset())));
    }
}
