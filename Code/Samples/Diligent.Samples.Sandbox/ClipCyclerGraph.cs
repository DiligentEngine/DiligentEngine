using Diligent.Animation;
using Diligent.Models.Resource;

namespace Diligent.Samples.Sandbox;

/// A state machine over a model's own clips: one state per animation, and a "Next" trigger that
/// cross fades each to the following one, wrapping.
///
/// Built from whatever the model happens to carry rather than from authored data, so the graph
/// machinery (states, transitions, parameters, cross fades) can be exercised without a graph
/// asset existing yet.
public static class ClipCyclerGraph
{
    /// Null when the model has no clips to cycle.
    public static AnimationGraph? Build(ModelResource model)
    {
        System.ArgumentNullException.ThrowIfNull(model);

        int clipCount = model.Animations.Count;
        if (clipCount == 0)
        {
            return null;
        }

        AnimationGraph graph = new AnimationGraph();
        int nextParameter = graph.AddParameter("Next", AnimationParameterType.Trigger);

        AnimationLayer layer = new AnimationLayer("Base");
        for (int i = 0; i < clipCount; ++i)
        {
            AnimationClip? clip = model.Animations[i].Get;
            string name = (clip != null) ? clip.Name : "State";
            layer.AddState(new AnimationGraphState(name, new ClipStateNode(clip)));
        }

        for (int i = 0; i < clipCount; ++i)
        {
            AnimationGraphTransition transition = new AnimationGraphTransition
            {
                SourceStateIndex = i,
                DestStateIndex = (i + 1) % clipCount,
                Duration = 0.25f,
            };
            transition.AddBoolCondition(nextParameter, true);
            layer.AddTransition(transition);
        }

        graph.AddLayer(layer);
        return graph;
    }
}
