global using NavigationAgentId = Diligent.Core.Handle<Navigation.NavigationAgentTag>;

// The agent handle's name, where the Beef had a `typealias`.
//
// ITS OWN FILE because a `global using` is PER COMPILATION: it does not flow through a
// project reference, so every project that names a NavigationAgentId links this file,
// exactly as the RHI's own handle aliases are linked (Diligent.RHI/Aliases.cs). The tag it
// names lives in NavigationAgentId.cs, beside the Beef file it came from.
