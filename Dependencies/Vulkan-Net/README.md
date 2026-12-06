# Vulkan-Net

C# bindings for Vulkan, generated from `KhronosRegistry/vk.xml`. A fork of
`EvergineTeam/Vulkan.NET`.

Read `PROVENANCE.md` first: it records where this came from, the two changes the fork makes to
upstream's generator, and the one C# hazard the first of those introduces.

## Layout

| | |
|---|---|
| `KhronosRegistry/vk.xml` | the spec, vendored, so a bump is a deliberate commit |
| `Generator/` | upstream's generator with the fork's changes; a tool, nothing links it |
| `src/Generated/` | written by the generator and by nothing else |
| `src/` | the few hand-written types upstream keeps beside the generated ones |
| `LICENSE` | MIT, upstream's |

## Regenerating

```
cd Dependencies/Vulkan-Net
dotnet run --project Generator/VulkanGen.csproj KhronosRegistry/vk.xml src/Generated
```

Then build: `dotnet build src/Vulkan.Net.csproj`. The build is the first check and
`Code/Foundation/Diligent.RHI.Vulkan.Tests` is the second, since a wrong structure size or a
missing `sType` compiles and then fails inside the driver.
