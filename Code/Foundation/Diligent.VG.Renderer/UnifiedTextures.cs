namespace Diligent.VG.Renderer;

/// The textures one unified draw samples, by index into the texture list: its slots, filled from
/// the first. -1 is an unused one.
internal struct UnifiedTextures
{
    public const int SlotCount = 4;

    public int Slot0 = -1;
    public int Slot1 = -1;
    public int Slot2 = -1;
    public int Slot3 = -1;

    public UnifiedTextures()
    {
    }

    public readonly int this[int slot] => slot switch
    {
        0 => Slot0,
        1 => Slot1,
        2 => Slot2,
        _ => Slot3,
    };

    /// The slot `texture` has, taking a free one if it has none; false when every slot is another's.
    public bool TryAdd(int texture, out uint slot)
    {
        for (slot = 0; slot < SlotCount; slot++)
        {
            int held = this[(int)slot];
            if (held == texture)
            {
                return true;
            }

            if (held < 0)
            {
                Set(slot, texture);
                return true;
            }
        }

        return false;
    }

    /// The same textures in a list that has `by` others ahead of them.
    public readonly UnifiedTextures Offset(int by) => new UnifiedTextures
    {
        Slot0 = (Slot0 < 0) ? -1 : (Slot0 + by),
        Slot1 = (Slot1 < 0) ? -1 : (Slot1 + by),
        Slot2 = (Slot2 < 0) ? -1 : (Slot2 + by),
        Slot3 = (Slot3 < 0) ? -1 : (Slot3 + by),
    };

    private void Set(uint slot, int texture)
    {
        switch (slot)
        {
            case 0:
                Slot0 = texture;
                break;

            case 1:
                Slot1 = texture;
                break;

            case 2:
                Slot2 = texture;
                break;

            default:
                Slot3 = texture;
                break;
        }
    }
}
