using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;

namespace Diligent.Animation;

/// Runs a graph for ONE skeleton instance: the state machines, one per layer, and the blend that
/// combines them.
///
/// The graph and the skeleton are BORROWED. The parameters are COPIED, because every instance
/// drives its own: two characters running one graph must not share a speed.
public sealed class AnimationGraphPlayer
{
    private readonly AnimationGraph m_graph;
    private readonly Skeleton m_skeleton;

    private readonly List<AnimationGraphLayerRuntime> m_layerRuntimes = [];
    private readonly List<AnimationGraphParameter> m_parameters = [];

    private readonly List<BoneTransform> m_finalPoses = [];

    /// ARRAYS, for the reason AnimationPlayer's are: a consumer holds them as
    /// `ReadOnlyMemory` (a scene's skinning palette), and the length is the bone count.
    private readonly Float4x4[] m_skinningMatrices;
    private readonly Float4x4[] m_prevSkinningMatrices;

    private readonly List<Link1D> m_links1D = [];
    private readonly List<Link2D> m_links2D = [];

    /// Since the last ConsumeOneShotEnded.
    private bool m_oneShotEnded;

    /// The base layer's, since the last ConsumeRootMotion.
    private RootMotionDelta m_rootMotion;

    private bool m_matricesDirty = true;

    private AnimationEventHandler? m_eventHandler;

    public AnimationGraphPlayer(AnimationGraph graph, Skeleton skeleton)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(skeleton);

        m_graph = graph;
        m_skeleton = skeleton;

        int boneCount = skeleton.BoneCount;
        m_skinningMatrices = new Float4x4[boneCount];
        m_prevSkinningMatrices = new Float4x4[boneCount];
        for (int i = 0; i < boneCount; i++)
        {
            // Before the first Update the pose is the rig's rest pose, as a clip player's is.
            Bone? bone = skeleton.GetBone(i);
            m_finalPoses.Add((bone != null) ? bone.LocalBindPose : new BoneTransform());
            m_skinningMatrices[i] = Float4x4.Identity();
            m_prevSkinningMatrices[i] = Float4x4.Identity();
        }

        // Each player's OWN parameter values, index aligned with the graph's so a condition's
        // index means the same thing in both.
        foreach (AnimationGraphParameter parameter in graph.Parameters)
        {
            AnimationGraphParameter copy = new AnimationGraphParameter();
            copy.CopyFrom(parameter);
            m_parameters.Add(copy);
        }

        foreach (AnimationLayer layer in graph.Layers)
        {
            AnimationGraphLayerRuntime runtime = new AnimationGraphLayerRuntime();
            runtime.Init(boneCount);
            runtime.Reset(layer.DefaultStateIndex);
            m_layerRuntimes.Add(runtime);
        }

        // The blend trees are linked to their parameters once, here.
        foreach (AnimationLayer layer in graph.Layers)
        {
            foreach (AnimationGraphState state in layer.States)
            {
                switch (state.Node)
                {
                    case BlendTree1D tree when tree.ParameterIndex >= 0:
                        m_links1D.Add(new Link1D(tree, tree.ParameterIndex));
                        break;

                    case BlendTree2D tree
                        when (tree.ParameterIndexX >= 0) || (tree.ParameterIndexY >= 0):
                        m_links2D.Add(new Link2D(tree, tree.ParameterIndexX,
                            tree.ParameterIndexY));
                        break;

                    default:
                        break;
                }
            }
        }

        ResetToBind();
    }

    public Skeleton GetSkeleton => m_skeleton;

    public AnimationGraph GetGraph => m_graph;

    /// What plays over the graph's pose: one-shots (a wave over whatever state it is in).
    public PoseOverlay Overlay { get; } = new PoseOverlay();

    /// The modifiers run after the layers combine and before the palette, BORROWED.
    public PoseModifierStack Modifiers { get; } = new PoseModifierStack();

    /// The matrices as last computed, without computing them: what drawing reads.
    public Span<Float4x4> EvaluatedSkinningMatrices => m_skinningMatrices;

    /// The same matrices as MEMORY, for a consumer that holds them past the call: a scene's
    /// skinning palette (SkinningPalette.Current), as a clip player's.
    public ReadOnlyMemory<Float4x4> EvaluatedSkinningMemory => m_skinningMatrices;

    /// Last frame's, as memory (SkinningPalette.Previous).
    public ReadOnlyMemory<Float4x4> PrevSkinningMemory => m_prevSkinningMatrices;

    // ==================== parameters ====================

    public void SetFloat(int index, float value)
    {
        if (Valid(index))
        {
            m_parameters[index].FloatValue = value;
        }
    }

    public void SetFloat(string name, float value) =>
        SetFloat(m_graph.FindParameter(name), value);

    public float GetFloat(int index) => Valid(index) ? m_parameters[index].FloatValue : 0.0f;

    public void SetInt(int index, int value)
    {
        if (Valid(index))
        {
            m_parameters[index].IntValue = value;
        }
    }

    public void SetInt(string name, int value) => SetInt(m_graph.FindParameter(name), value);

    public int GetInt(int index) => Valid(index) ? m_parameters[index].IntValue : 0;

    public void SetBool(int index, bool value)
    {
        if (Valid(index))
        {
            m_parameters[index].BoolValue = value;
        }
    }

    public void SetBool(string name, bool value) => SetBool(m_graph.FindParameter(name), value);

    public bool GetBool(int index) => Valid(index) && m_parameters[index].BoolValue;

    /// Sets a trigger, which stays set until a transition that tests it fires.
    public void SetTrigger(int index)
    {
        if (Valid(index))
        {
            m_parameters[index].BoolValue = true;
        }
    }

    public void SetTrigger(string name) => SetTrigger(m_graph.FindParameter(name));

    /// Replaces whatever was there.
    public void SetEventHandler(AnimationEventHandler? handler) => m_eventHandler = handler;

    // ==================== the frame ====================

    public void Update(float deltaTime)
    {
        // This frame's matrices become last frame's before anything moves.
        for (int i = 0; i < m_skinningMatrices.Length; i++)
        {
            m_prevSkinningMatrices[i] = m_skinningMatrices[i];
        }

        SyncBlendTreeParameters();

        for (int i = 0; (i < m_graph.Layers.Count) && (i < m_layerRuntimes.Count); i++)
        {
            // Only the base layer moves the character: an override or additive layer moves bones.
            UpdateLayer(m_graph.Layers[i], m_layerRuntimes[i], deltaTime, i == 0);
        }

        // A trigger stays set until a transition that tests it fires (EvaluateTransitions): one
        // set while a layer crossfades, when no transition is looked at, waits for the fade.
        CombineLayers();

        // One-shots and crossfades over the combined pose, then the pose modifiers (inverse
        // kinematics), before the palette.
        Span<BoneTransform> final = CollectionsMarshal.AsSpan(m_finalPoses);
        if (Overlay.Active)
        {
            m_oneShotEnded = Overlay.Update(deltaTime, m_eventHandler) || m_oneShotEnded;
            Overlay.Apply(m_skeleton, final);
        }

        Modifiers.Apply(m_skeleton, final);
        m_matricesDirty = true;
    }

    /// Whether a one-shot ended since the last call. Reading it resets it.
    public bool ConsumeOneShotEnded()
    {
        bool ended = m_oneShotEnded;
        m_oneShotEnded = false;
        return ended;
    }

    public Span<Float4x4> GetSkinningMatrices()
    {
        if (m_matricesDirty)
        {
            m_skeleton.ComputeSkinningMatrices(CollectionsMarshal.AsSpan(m_finalPoses),
                m_skinningMatrices);
            m_matricesDirty = false;
        }

        return m_skinningMatrices;
    }

    public Span<Float4x4> GetPrevSkinningMatrices() => m_prevSkinningMatrices;

    public Span<BoneTransform> GetLocalPoses() => CollectionsMarshal.AsSpan(m_finalPoses);

    /// The root motion the base layer carried since the last call: its state's, or during a
    /// crossfade both states' blended by the fade, composed over every Update between. Reading it
    /// resets it.
    public RootMotionDelta ConsumeRootMotion()
    {
        RootMotionDelta delta = m_rootMotion;
        m_rootMotion = default;
        return delta;
    }

    // ==================== state ====================

    public int GetCurrentStateIndex(int layerIndex = 0) =>
        ((layerIndex >= 0) && (layerIndex < m_layerRuntimes.Count))
            ? m_layerRuntimes[layerIndex].CurrentStateIndex
            : -1;

    public bool IsTransitioning(int layerIndex = 0) =>
        (layerIndex >= 0) && (layerIndex < m_layerRuntimes.Count)
        && m_layerRuntimes[layerIndex].IsTransitioning;

    public float GetCurrentNormalizedTime(int layerIndex = 0) =>
        ((layerIndex >= 0) && (layerIndex < m_layerRuntimes.Count))
            ? m_layerRuntimes[layerIndex].CurrentTime
            : 0.0f;

    public void ResetToBind()
    {
        Span<BoneTransform> final = CollectionsMarshal.AsSpan(m_finalPoses);
        for (int i = 0; (i < m_skeleton.BoneCount) && (i < final.Length); i++)
        {
            Bone? bone = m_skeleton.GetBone(i);
            final[i] = (bone != null) ? bone.LocalBindPose : new BoneTransform();
        }

        m_matricesDirty = true;
    }

    /// Jumps straight to a state, cancelling any fade in flight. What a respawn uses.
    public void ForceState(int stateIndex, int layerIndex = 0)
    {
        if ((layerIndex < 0) || (layerIndex >= m_layerRuntimes.Count))
        {
            return;
        }

        AnimationGraphLayerRuntime runtime = m_layerRuntimes[layerIndex];
        runtime.CurrentStateIndex = stateIndex;
        runtime.CurrentTime = 0.0f;
        runtime.IsTransitioning = false;
        runtime.PreviousStateIndex = -1;
        runtime.Interruptible = false;
        runtime.FadeFromFrozen = false;
    }

    // ==================== the machinery ====================

    /// The root motion a state carries over the step AdvanceStateTime is about to take (zero off
    /// the base layer): from its time to the unwrapped time the step reaches.
    private static RootMotionDelta StepRootMotion(AnimationGraphState? state, float normalizedTime,
        float deltaTime, bool isBase)
    {
        if (!isBase || (state?.Node == null) || (state.Duration <= 0.0f))
        {
            return default;
        }

        float to = normalizedTime + ((deltaTime * state.Speed) / state.Duration);
        if (!state.Loop)
        {
            to = Core.Math.Clamp(to, 0.0f, 1.0f);
        }

        return state.Node.RootMotion(normalizedTime, to, state.Loop);
    }

    /// Advances a state's NORMALISED clock. A state with no duration does not move at all, rather
    /// than dividing by nothing.
    private static void AdvanceStateTime(AnimationGraphState state, ref float normalizedTime,
        float deltaTime)
    {
        if (state.Duration <= 0.0f)
        {
            return;
        }

        normalizedTime += (deltaTime * state.Speed) / state.Duration;
        if (state.Loop)
        {
            while (normalizedTime >= 1.0f)
            {
                normalizedTime -= 1.0f;
            }

            while (normalizedTime < 0.0f)
            {
                normalizedTime += 1.0f;
            }
        }
        else
        {
            normalizedTime = Core.Math.Clamp(normalizedTime, 0.0f, 1.0f);
        }
    }

    private bool Valid(int index) => (index >= 0) && (index < m_parameters.Count);

    private void UpdateLayer(AnimationLayer layer, AnimationGraphLayerRuntime runtime,
        float deltaTime, bool isBase)
    {
        if ((runtime.CurrentStateIndex < 0) || (runtime.CurrentStateIndex >= layer.States.Count))
        {
            return;
        }

        // A transition is only looked for while not already in one, unless the running fade's
        // transition is interruptible: otherwise a fade runs to its end rather than being cut
        // short by the next condition to come true.
        if (!runtime.IsTransitioning || runtime.Interruptible)
        {
            EvaluateTransitions(layer, runtime);
        }

        AnimationGraphState? currentState = layer.GetState(runtime.CurrentStateIndex);
        float prevNorm = runtime.CurrentTime;

        if (runtime.IsTransitioning)
        {
            RootMotionDelta into = StepRootMotion(currentState, runtime.CurrentTime, deltaTime,
                isBase);
            RootMotionDelta outOf = default;

            float currentTime = runtime.CurrentTime;
            if (currentState != null)
            {
                AdvanceStateTime(currentState, ref currentTime, deltaTime);
                runtime.CurrentTime = currentTime;
            }

            // The state being faded OUT keeps playing, so a walk does not freeze mid stride while
            // the run fades in over it.
            AnimationGraphState? previousState = layer.GetState(runtime.PreviousStateIndex);
            if (previousState != null)
            {
                outOf = StepRootMotion(previousState, runtime.PreviousTime, deltaTime, isBase);
                float previousTime = runtime.PreviousTime;
                AdvanceStateTime(previousState, ref previousTime, deltaTime);
                runtime.PreviousTime = previousTime;
            }

            currentState = layer.GetState(runtime.CurrentStateIndex);
            if ((m_eventHandler != null) && (currentState?.Node != null))
            {
                currentState.Node.FireEvents(prevNorm, runtime.CurrentTime, currentState.Loop,
                    m_eventHandler);
            }

            runtime.TransitionElapsed += deltaTime;
            if (isBase)
            {
                // The fade blends the motion as it blends the poses.
                float fade = Core.Math.Clamp(
                    runtime.TransitionElapsed / runtime.TransitionDuration, 0.0f, 1.0f);
                m_rootMotion = RootMotion.Compose(m_rootMotion,
                    RootMotion.Blend(outOf, into, fade));
            }

            if (runtime.TransitionElapsed >= runtime.TransitionDuration)
            {
                runtime.IsTransitioning = false;
                runtime.PreviousStateIndex = -1;
                runtime.Interruptible = false;
                runtime.FadeFromFrozen = false;
            }
        }
        else if (currentState != null)
        {
            if (isBase)
            {
                m_rootMotion = RootMotion.Compose(m_rootMotion,
                    StepRootMotion(currentState, runtime.CurrentTime, deltaTime, true));
            }

            float currentTime = runtime.CurrentTime;
            AdvanceStateTime(currentState, ref currentTime, deltaTime);
            runtime.CurrentTime = currentTime;
            if ((m_eventHandler != null) && (currentState.Node != null))
            {
                currentState.Node.FireEvents(prevNorm, runtime.CurrentTime, currentState.Loop,
                    m_eventHandler);
            }
        }

        SampleLayerPoses(layer, runtime);
    }

    private void EvaluateTransitions(AnimationLayer layer, AnimationGraphLayerRuntime runtime)
    {
        AnimationGraphTransition? best = null;
        int bestPriority = int.MaxValue;

        foreach (AnimationGraphTransition transition in layer.Transitions)
        {
            // Minus one is any state.
            if ((transition.SourceStateIndex != -1)
                && (transition.SourceStateIndex != runtime.CurrentStateIndex))
            {
                continue;
            }

            // A transition to where it already is would restart the state every frame.
            if (transition.DestStateIndex == runtime.CurrentStateIndex)
            {
                continue;
            }

            if (transition.HasExitTime && (runtime.CurrentTime < transition.ExitTime))
            {
                continue;
            }

            if (!transition.EvaluateConditions(m_parameters))
            {
                continue;
            }

            if (transition.Priority < bestPriority)
            {
                bestPriority = transition.Priority;
                best = transition;
            }
        }

        if (best == null)
        {
            return;
        }

        // The triggers this transition tested are spent; others wait for theirs.
        foreach (AnimationGraphCondition condition in best.Conditions)
        {
            if ((condition.ParameterIndex >= 0)
                && (condition.ParameterIndex < m_parameters.Count))
            {
                m_parameters[condition.ParameterIndex].ConsumeTrigger();
            }
        }

        if (runtime.IsTransitioning)
        {
            // Interrupting a fade: the new one starts from the pose the layer showed last (Poses,
            // the blend of the fade so far), held still.
            Span<BoneTransform> poses = runtime.Poses;
            Span<BoneTransform> prev = runtime.PrevPoses;
            for (int i = 0; (i < prev.Length) && (i < poses.Length); i++)
            {
                prev[i] = poses[i];
            }

            runtime.PreviousStateIndex = -1;
            runtime.FadeFromFrozen = true;
        }
        else
        {
            runtime.PreviousStateIndex = runtime.CurrentStateIndex;
            runtime.PreviousTime = runtime.CurrentTime;
            runtime.FadeFromFrozen = false;
        }

        runtime.Interruptible = best.Interruptible;
        runtime.CurrentStateIndex = best.DestStateIndex;
        runtime.CurrentTime = 0.0f;
        runtime.TransitionElapsed = 0.0f;

        // A floor on the duration, so an instant transition is still a division.
        runtime.TransitionDuration = float.Max(best.Duration, 0.001f);
        runtime.IsTransitioning = true;
    }

    private void SampleLayerPoses(AnimationLayer layer, AnimationGraphLayerRuntime runtime)
    {
        if (runtime.CurrentStateIndex < 0)
        {
            return;
        }

        AnimationGraphState? currentState = layer.GetState(runtime.CurrentStateIndex);
        if (currentState?.Node == null)
        {
            return;
        }

        if (runtime.IsTransitioning && runtime.FadeFromFrozen)
        {
            currentState.Node.Evaluate(m_skeleton, runtime.CurrentTime, runtime.Poses);
            float blend = Core.Math.Clamp(
                runtime.TransitionElapsed / runtime.TransitionDuration, 0.0f, 1.0f);
            AnimationSampler.BlendPoses(runtime.PrevPoses, runtime.Poses, blend, runtime.Poses);
            return;
        }

        if (runtime.IsTransitioning && (runtime.PreviousStateIndex >= 0))
        {
            AnimationGraphState? previousState = layer.GetState(runtime.PreviousStateIndex);
            if (previousState?.Node != null)
            {
                previousState.Node.Evaluate(m_skeleton, runtime.PreviousTime, runtime.PrevPoses);
                currentState.Node.Evaluate(m_skeleton, runtime.CurrentTime, runtime.Poses);
                float blend = Core.Math.Clamp(
                    runtime.TransitionElapsed / runtime.TransitionDuration, 0.0f, 1.0f);
                AnimationSampler.BlendPoses(runtime.PrevPoses, runtime.Poses, blend,
                    runtime.Poses);
                return;
            }
        }

        currentState.Node.Evaluate(m_skeleton, runtime.CurrentTime, runtime.Poses);
    }

    private void SyncBlendTreeParameters()
    {
        foreach (Link1D link in m_links1D)
        {
            if (Valid(link.ParamIndex))
            {
                link.Tree.Parameter = m_parameters[link.ParamIndex].FloatValue;
            }
        }

        foreach (Link2D link in m_links2D)
        {
            if (Valid(link.ParamIndexX))
            {
                link.Tree.ParameterX = m_parameters[link.ParamIndexX].FloatValue;
            }

            if (Valid(link.ParamIndexY))
            {
                link.Tree.ParameterY = m_parameters[link.ParamIndexY].FloatValue;
            }
        }
    }

    private void CombineLayers()
    {
        if (m_layerRuntimes.Count == 0)
        {
            // No layers: the bind pose, each update (an overlay lays over it, and must not leave
            // its last pose behind).
            ResetToBind();
            return;
        }

        Span<BoneTransform> final = CollectionsMarshal.AsSpan(m_finalPoses);

        // The base layer WRITES rather than blends: there is nothing underneath it.
        Span<BoneTransform> basePoses = m_layerRuntimes[0].Poses;
        for (int i = 0; (i < final.Length) && (i < basePoses.Length); i++)
        {
            final[i] = basePoses[i];
        }

        for (int layerIndex = 1;
            (layerIndex < m_layerRuntimes.Count) && (layerIndex < m_graph.Layers.Count);
            layerIndex++)
        {
            AnimationLayer layer = m_graph.Layers[layerIndex];
            AnimationGraphLayerRuntime runtime = m_layerRuntimes[layerIndex];
            if (layer.Weight <= 0.0f)
            {
                continue;
            }

            BoneMask? mask = layer.Mask;
            Span<BoneTransform> poses = runtime.Poses;

            if (layer.BlendMode == LayerBlendMode.Override)
            {
                for (int b = 0; (b < final.Length) && (b < poses.Length); b++)
                {
                    float weight = layer.Weight * (mask?.GetWeight(b) ?? 1.0f);
                    if (weight > 0.0f)
                    {
                        final[b] = BoneTransform.Lerp(final[b], poses[b], weight);
                    }
                }

                continue;
            }

            // Additive: what the layer's pose DIFFERS from the bind pose by, applied on top.
            for (int b = 0; (b < final.Length) && (b < poses.Length); b++)
            {
                float weight = layer.Weight * (mask?.GetWeight(b) ?? 1.0f);
                if (weight <= 0.0f)
                {
                    continue;
                }

                Bone? bone = m_skeleton.GetBone(b);
                BoneTransform bind = (bone != null) ? bone.LocalBindPose : new BoneTransform();

                Float3 deltaPosition = poses[b].Position - bind.Position;
                Quaternion deltaRotation =
                    poses[b].Rotation * Core.Math.Inverse(bind.Rotation);
                Float3 deltaScale = poses[b].Scale / bind.Scale;

                final[b].Position += deltaPosition * weight;
                final[b].Rotation =
                    Core.Math.Slerp(Quaternion.Identity, deltaRotation, weight)
                    * final[b].Rotation;
                final[b].Scale *= Core.Math.Lerp(Float3.One, deltaScale, weight);
            }
        }
    }

    /// A blend tree and the parameter that drives it, resolved ONCE at construction so the per
    /// frame sync is a walk of a flat list rather than a search of every state.
    private readonly struct Link1D
    {
        public Link1D(BlendTree1D tree, int paramIndex)
        {
            Tree = tree;
            ParamIndex = paramIndex;
        }

        public BlendTree1D Tree { get; }

        public int ParamIndex { get; }
    }

    private readonly struct Link2D
    {
        public Link2D(BlendTree2D tree, int paramIndexX, int paramIndexY)
        {
            Tree = tree;
            ParamIndexX = paramIndexX;
            ParamIndexY = paramIndexY;
        }

        public BlendTree2D Tree { get; }

        public int ParamIndexX { get; }

        public int ParamIndexY { get; }
    }
}
