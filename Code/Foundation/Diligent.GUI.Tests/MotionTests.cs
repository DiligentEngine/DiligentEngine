using System.Collections.Generic;
using Xunit;

namespace Diligent.GUI.Tests;

/// What `transition` and `animation` declare, the longhands they expand into, and the specs
/// composed back out of those longhands.
///
/// NOT PORTED FROM A BEEF SUITE. The Beef checks this through TransitionTests, whose fourteen
/// cases build a UIWidget against a StyleSheet and a StyleManager under a SceneRoot, all four of
/// them inside the module's cycle. The parsing and the expansion are pure text, and a sheet's
/// cascade depends on the longhands coming out right, so they are checked here directly.
public class MotionTests
{
    private static List<TransitionSpec> Transitions(string value)
    {
        List<TransitionSpec> specs = [];
        Motion.ParseTransitionList(value, specs);
        return specs;
    }

    private static List<AnimationSpec> Animations(string value)
    {
        List<AnimationSpec> specs = [];
        Motion.ParseAnimationList(value, specs);
        return specs;
    }

    [Fact]
    public void ATransitionTakesItsPartsInAnyOrderPastTheProperty()
    {
        List<TransitionSpec> specs = Transitions("opacity 0.3s ease-out 0.1s");
        TransitionSpec spec = Assert.Single(specs);
        Assert.Equal("opacity", spec.Property);
        Assert.Equal(0.3f, spec.Duration, 5);
        Assert.Equal(0.1f, spec.Delay, 5);
        Assert.Equal(EasingKind.CubicBezier, spec.Timing.Kind);

        // The first time is the duration and the second the delay, whatever order the rest come
        // in.
        List<TransitionSpec> shuffled = Transitions("ease-in 0.5s color 0.25s");
        TransitionSpec other = Assert.Single(shuffled);
        Assert.Equal("color", other.Property);
        Assert.Equal(0.5f, other.Duration, 5);
        Assert.Equal(0.25f, other.Delay, 5);
    }

    [Fact]
    public void ATransitionWithoutAPropertyIsAllAndWithoutAnEasingIsEase()
    {
        TransitionSpec spec = Assert.Single(Transitions("0.3s"));
        Assert.Equal("all", spec.Property);
        Assert.Equal(0.3f, spec.Duration, 5);
        Assert.Equal(0.0f, spec.Delay);

        // Ease is CSS's default, which is a bezier and not the linear curve.
        Assert.Equal(EasingKind.CubicBezier, spec.Timing.Kind);
        Assert.Equal(0.25f, spec.Timing.X1, 5);
        Assert.Equal(0.1f, spec.Timing.Y1, 5);
    }

    [Fact]
    public void NoneIsNoTransitionsAndACommaListIsSeveral()
    {
        Assert.Empty(Transitions("none"));
        Assert.Empty(Transitions("  none  "));

        List<TransitionSpec> two = Transitions("opacity 0.2s, transform 0.4s linear");
        Assert.Equal(2, two.Count);
        Assert.Equal("opacity", two[0].Property);
        Assert.Equal(0.2f, two[0].Duration, 5);
        Assert.Equal("transform", two[1].Property);
        Assert.Equal(EasingKind.Linear, two[1].Timing.Kind);
    }

    [Fact]
    public void AnAnimationTakesItsKeywordsInAnyOrder()
    {
        AnimationSpec spec = Assert.Single(
            Animations("fade 1s ease-in 0.5s 3 alternate forwards paused"));

        Assert.Equal("fade", spec.Name);
        Assert.Equal(1.0f, spec.Duration, 5);
        Assert.Equal(0.5f, spec.Delay, 5);
        Assert.Equal(3.0f, spec.Iterations, 5);
        Assert.Equal(AnimationDirection.Alternate, spec.Direction);
        Assert.Equal(AnimationFill.Forwards, spec.Fill);
        Assert.True(spec.Paused);

        // Infinite is a count of its own, and running is the other play state.
        AnimationSpec forever = Assert.Single(Animations("spin 2s infinite running"));
        Assert.Equal(-1.0f, forever.Iterations);
        Assert.False(forever.Paused);
    }

    [Fact]
    public void AnAnimationWithoutANameIsNotOne()
    {
        // The Beef deleted the spec here rather than adding it; nothing is added here.
        Assert.Empty(Animations("1s ease-in"));
        Assert.Empty(Animations("none"));

        // And the ones that do have names survive beside it.
        List<AnimationSpec> mixed = Animations("1s, fade 2s");
        AnimationSpec spec = Assert.Single(mixed);
        Assert.Equal("fade", spec.Name);
    }

    [Fact]
    public void TransitionExpandsIntoItsFourLonghands()
    {
        List<string> names = [];
        List<string> values = [];
        Motion.ExpandTransition("opacity 0.3s linear 0.1s", names, values);

        Assert.Equal(
            ["transition-property", "transition-duration", "transition-timing-function",
             "transition-delay"],
            names);
        Assert.Equal(["opacity", "0.3s", "linear", "0.1s"], values);

        // Two entries make two items in each longhand, so every one cascades on its own.
        names.Clear();
        values.Clear();
        Motion.ExpandTransition("opacity 0.2s, color 0.4s", names, values);
        Assert.Equal("opacity, color", values[0]);
        Assert.Equal("0.2s, 0.4s", values[1]);
    }

    [Fact]
    public void NoTransitionsExpandsToNoneAndZeroes()
    {
        List<string> names = [];
        List<string> values = [];
        Motion.ExpandTransition("none", names, values);

        Assert.Equal(["none", "0s", "0s", "0s"], values);
    }

    [Fact]
    public void AnimationExpandsIntoItsEightLonghandsWithCssDefaults()
    {
        List<string> names = [];
        List<string> values = [];
        Motion.ExpandAnimation("none", names, values);

        Assert.Equal(
            ["animation-name", "animation-duration", "animation-timing-function",
             "animation-delay", "animation-iteration-count", "animation-direction",
             "animation-fill-mode", "animation-play-state"],
            names);
        Assert.Equal(["none", "0s", "ease", "0s", "1", "normal", "none", "running"], values);

        names.Clear();
        values.Clear();
        Motion.ExpandAnimation("fade 1s linear 0.5s infinite reverse both paused", names, values);
        Assert.Equal("fade", values[0]);
        Assert.Equal("1s", values[1]);
        Assert.Equal("linear", values[2]);
        Assert.Equal("0.5s", values[3]);
        Assert.Equal("infinite", values[4]);
        Assert.Equal("reverse", values[5]);
        Assert.Equal("both", values[6]);
        Assert.Equal("paused", values[7]);
    }

    [Fact]
    public void AnEasingWrittenBackReadsAsTheSameCurve()
    {
        List<string> names = [];
        List<string> values = [];
        Motion.ExpandTransition("opacity 1s steps(4, jump-both)", names, values);

        // A steps easing comes back as a steps function, and a bezier as a bezier.
        Assert.Equal("steps(4, jump-both)", values[2]);

        names.Clear();
        values.Clear();
        Motion.ExpandTransition("opacity 1s ease-out", names, values);
        Assert.Equal("cubic-bezier(0, 0, 0.58, 1)", values[2]);

        // And a named curve past CSS's by its name.
        names.Clear();
        values.Clear();
        Motion.ExpandTransition("opacity 1s ease-in-out-back", names, values);
        Assert.Equal("ease-in-out-back", values[2]);
    }

    [Fact]
    public void TransitionsComposeBackFromTheLonghandsAShortListRepeating()
    {
        List<TransitionSpec> specs = [];
        Motion.ComposeTransitions("opacity, color, transform", "0.3s", "linear, ease-in", "0s",
            specs);

        // One per property, the other lists cycling to its length, which is CSS's rule.
        Assert.Equal(3, specs.Count);
        Assert.Equal("opacity", specs[0].Property);
        Assert.Equal("color", specs[1].Property);
        Assert.Equal("transform", specs[2].Property);
        Assert.Equal(0.3f, specs[2].Duration, 5);
        Assert.Equal(EasingKind.Linear, specs[0].Timing.Kind);
        Assert.Equal(EasingKind.CubicBezier, specs[1].Timing.Kind);
        Assert.Equal(EasingKind.Linear, specs[2].Timing.Kind);

        // None, or nothing at all, is no transitions.
        List<TransitionSpec> none = [];
        Motion.ComposeTransitions("none", "1s", "linear", "0s", none);
        Assert.Empty(none);
        Motion.ComposeTransitions(string.Empty, "1s", "linear", "0s", none);
        Assert.Empty(none);
    }

    [Fact]
    public void AnItemThatDoesNotParseTakesTheLonghandsInitialValue()
    {
        List<TransitionSpec> specs = [];
        Motion.ComposeTransitions("opacity", "wobble", "nonsense", "rubbish", specs);

        TransitionSpec spec = Assert.Single(specs);
        Assert.Equal("opacity", spec.Property);
        Assert.Equal(0.0f, spec.Duration);
        Assert.Equal(0.0f, spec.Delay);

        // Ease, which is the initial timing function, rather than nothing.
        Assert.Equal(EasingKind.CubicBezier, spec.Timing.Kind);
        Assert.Equal(0.25f, spec.Timing.X1, 5);
    }

    [Fact]
    public void AnimationsComposeBackFromTheirEightLonghands()
    {
        List<AnimationSpec> specs = [];
        Motion.ComposeAnimations("fade, spin", "1s, 2s", "linear", "0s, 0.5s", "infinite, 3",
            "reverse", "both", "paused, running", specs);

        Assert.Equal(2, specs.Count);

        Assert.Equal("fade", specs[0].Name);
        Assert.Equal(1.0f, specs[0].Duration, 5);
        Assert.Equal(-1.0f, specs[0].Iterations);
        Assert.True(specs[0].Paused);

        Assert.Equal("spin", specs[1].Name);
        Assert.Equal(2.0f, specs[1].Duration, 5);
        Assert.Equal(0.5f, specs[1].Delay, 5);
        Assert.Equal(3.0f, specs[1].Iterations, 5);
        Assert.False(specs[1].Paused);

        // The single item lists cycle to both.
        Assert.Equal(AnimationDirection.Reverse, specs[0].Direction);
        Assert.Equal(AnimationDirection.Reverse, specs[1].Direction);
        Assert.Equal(AnimationFill.Both, specs[1].Fill);
        Assert.Equal(EasingKind.Linear, specs[1].Timing.Kind);

        // A name of `none` among them is not an animation.
        List<AnimationSpec> skipped = [];
        Motion.ComposeAnimations("fade, none", "1s", "linear", "0s", "1", "normal", "none",
            "running", skipped);
        Assert.Single(skipped);
    }

    [Fact]
    public void ASpecCopiesFromAnother()
    {
        TransitionSpec source = new TransitionSpec
        {
            Property = "opacity",
            Duration = 0.5f,
            Delay = 0.25f,
            Timing = Easing.Linear(),
        };

        TransitionSpec copy = new TransitionSpec();
        copy.Set(source);
        Assert.Equal("opacity", copy.Property);
        Assert.Equal(0.5f, copy.Duration);
        Assert.Equal(EasingKind.Linear, copy.Timing.Kind);

        // Copying from itself leaves it as it was rather than clearing it.
        source.Set(source);
        Assert.Equal("opacity", source.Property);

        AnimationSpec from = new AnimationSpec
        {
            Name = "fade",
            Iterations = -1.0f,
            Fill = AnimationFill.Both,
        };
        AnimationSpec into = new AnimationSpec();
        into.Set(from);
        Assert.Equal("fade", into.Name);
        Assert.Equal(-1.0f, into.Iterations);
        Assert.Equal(AnimationFill.Both, into.Fill);
    }
}
