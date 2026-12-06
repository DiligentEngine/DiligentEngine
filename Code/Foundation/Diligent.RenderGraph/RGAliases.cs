// The graph's handle alias, global so every file sees it, as the Beef's typealias was visible
// across its namespace.
//
// Its own file rather than RGHandle.cs, which declares the tag: a consumer LINKS this file, the
// way the RHI's consumers link Aliases.cs, and a linked file that also declared a type would
// define it twice.

// A handle to a graph resource, either a texture or a buffer: stale once the graph recycles the
// resource, so a handle kept from an earlier frame never reaches what took its slot, and another
// graph's fails here.
global using RGHandle = Diligent.Core.Handle<global::Diligent.RenderGraph.RGResourceTag>;
