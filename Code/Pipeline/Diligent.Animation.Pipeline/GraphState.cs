using System;
using System.Collections.Generic;
using Diligent.Core;

namespace Diligent.Animation.Pipeline;

/// One state in the edit model with its node: a clip, or a blend tree whose entries are kept as
/// parallel lists so a 1D and a 2D tree share the shape.
public sealed class GraphState
{
    public string Name = string.Empty;

    public float Speed = 1.0f;

    public bool Loop = true;

    /// 0 clip, 1 one dimensional blend tree, 2 two dimensional.
    public byte NodeKind;

    public Guid ClipRef;

    public int ParamIndex = -1;

    public int ParamIndexX = -1;

    public int ParamIndexY = -1;

    public List<Guid> EntryClips = [];

    public List<float> EntryThresholds = [];

    public List<Float2> EntryPositions = [];

    /// Pads the threshold and position lists to the clip list, so a row exists for each.
    public void NormalizeEntries()
    {
        while (EntryThresholds.Count < EntryClips.Count)
        {
            EntryThresholds.Add(0.0f);
        }

        while (EntryPositions.Count < EntryClips.Count)
        {
            EntryPositions.Add(new Float2(0.0f, 0.0f));
        }
    }

    public void AddEntry()
    {
        NormalizeEntries();
        EntryClips.Add(default);
        EntryThresholds.Add(0.0f);
        EntryPositions.Add(new Float2(0.0f, 0.0f));
    }

    public bool RemoveEntry(int index)
    {
        NormalizeEntries();
        if ((index < 0) || (index >= EntryClips.Count))
        {
            return false;
        }

        EntryClips.RemoveAt(index);
        EntryThresholds.RemoveAt(index);
        EntryPositions.RemoveAt(index);
        return true;
    }
}
