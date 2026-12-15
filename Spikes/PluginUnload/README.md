# PluginUnload

Phase S0 of the shipping spec (`Documentation/Specs/shipping.md`): does a plugin part loaded
into a collectible context leave nothing behind once its plugin and its context unload?

`PluginUnload.Part` is a part that registers what a real part does (a subsystem, a serializable
type and a type description). `PluginUnload.Host` loads it into a collectible context, enables
and disables its plugin through the real `PluginHost`, unloads the context and checks whether it
is collected, in three cases and then twenty cycles.

    dotnet build PluginUnload.Part && dotnet build PluginUnload.Host
    dotnet PluginUnload.Host/bin/Debug/net11.0/PluginUnload.Host.dll \
        PluginUnload.Part/bin/Debug/net11.0/PluginUnload.Part.dll

Measured 2026-12-14: collected in the clean case; kept alive by `PluginRegistry` holding the
part, and by one pass of the part's type through `ReferenceIds`' per type cache. The spec
records what that means for the editor.
