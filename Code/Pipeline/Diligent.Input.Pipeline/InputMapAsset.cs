using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Pipeline.Core;

namespace Diligent.Input.Pipeline;

/// The authored input map. Authored in the editor, so the file name a plain asset carries goes
/// unused.
[Category("Input")]
[DisplayName("Input Map")]
[Serialized]
public sealed partial class InputMapAsset : Asset
{
    public InputMap Map = new InputMap();

    /// Seeds the conventional starter set, so the editor page never opens on a void: one gameplay
    /// set with the four actions nearly every game has, their bindings left empty.
    public void SeedDefaultContent()
    {
        ActionSet gameplay = new ActionSet
        {
            Name = "Gameplay",
        };

        string[] names = ["Move", "Look", "Jump", "Fire"];
        ActionKind[] kinds =
        [
            ActionKind.Axis2D, ActionKind.Axis2D, ActionKind.Button, ActionKind.Button,
        ];
        for (int i = 0; i < 4; i++)
        {
            gameplay.Actions.Add(new InputAction
            {
                Name = names[i],
                Kind = kinds[i],
            });
        }

        Map.Sets.Add(gameplay);
    }
}
