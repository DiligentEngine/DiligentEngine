namespace Navigation;

/// The tag that makes an agent's handle its own type.
///
/// An agent in a NavigationCrowd is named by a `NavigationAgentId`, the alias above: stale once
/// removed, so a kept copy never names the agent the crowd puts in its place next. A `global
/// using` where the Beef had a `typealias`, which is the same mechanism the RHI's handles use.
public struct NavigationAgentTag
{
}
