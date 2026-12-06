using Diligent.Core;
using Diligent.RHI;
using Xunit;

namespace Diligent.RHI.Null.Tests;

/// Shaders, layouts, bind groups, pipelines, caches and query sets by handle: stale at once when
/// destroyed, and what was asked of the object itself (a group's layout, a layout's entries, a
/// module's entry point, a query set's description) is a device call.
///
/// The sink the stale-use cases install is global to the process, so this class runs alone.
[Collection("RhiLogSink")]
public class ObjectLifetimeTests
{
    [Fact]
    public void ABindGroupNamesItsLayoutAndALayoutItsEntriesUntilTheyAreDestroyed()
    {
        using NullHost host = new NullHost();
        IDevice device = host.Device;
        BindGroupLayoutHandle layout = MakeLayout(device);
        BindGroupHandle group = MakeGroup(device, layout);
        Assert.Equal(layout, device.LayoutOf(group));
        Assert.Equal(2, device.LayoutEntries(layout).Length);
        Assert.Equal(BindingType.Sampler, device.LayoutEntries(layout)[1].Type);

        BindGroupHandle keptGroup = group;
        BindGroupLayoutHandle keptLayout = layout;
        device.DestroyBindGroup(ref group);
        device.DestroyBindGroupLayout(ref layout);
        Assert.False(group.IsValid); // the caller's own copies are cleared
        Assert.False(layout.IsValid);
        Assert.False(device.LayoutOf(keptGroup).IsValid);
        Assert.True(device.LayoutEntries(keptLayout).IsEmpty);

        // A group made against a destroyed layout is refused.
        BindGroupDesc desc = new BindGroupDesc
        {
            Layout = keptLayout,
        };

        Assert.True(device.CreateBindGroup(desc).IsError);

        // A new group in the freed slot is another handle.
        BindGroupLayoutHandle nextLayout = MakeLayout(device);
        BindGroupHandle next = MakeGroup(device, nextLayout);
        Assert.Equal(keptGroup.Index, next.Index);
        Assert.NotEqual(keptGroup, next);
        Assert.False(device.LayoutOf(keptGroup).IsValid);
        device.DestroyBindGroup(ref next);
        device.DestroyBindGroupLayout(ref nextLayout);
    }

    [Fact]
    public void ShadersPipelinesCachesAndQuerySetsAreStaleAtOnceWhenDestroyed()
    {
        using NullHost host = new NullHost();
        IDevice device = host.Device;

        ShaderModuleDesc moduleDesc = new ShaderModuleDesc
        {
            Code = new byte[] { 1, 2, 3, 4 },
            EntryPoint = "VSMain",
        };

        ShaderModuleHandle module = device.CreateShaderModule(moduleDesc).Value;
        Assert.Equal("VSMain", device.EntryPointOf(module));

        PipelineLayoutHandle pipelineLayout =
            device.CreatePipelineLayout(new PipelineLayoutDesc()).Value;
        RenderPipelineDesc renderDesc = new RenderPipelineDesc
        {
            Layout = pipelineLayout,
        };

        renderDesc.Vertex.Shader = new ProgrammableStage(module, ShaderStage.Vertex);
        RenderPipelineHandle pipeline = device.CreateRenderPipeline(renderDesc).Value;
        PipelineCacheHandle cache = device.CreatePipelineCache(new PipelineCacheDesc()).Value;

        QuerySetDesc queryDesc = new QuerySetDesc
        {
            Type = QueryType.Occlusion,
            Count = 8,
        };

        QuerySetHandle queries = device.CreateQuerySet(queryDesc).Value;
        Assert.NotNull(device.Describe(queries));
        Assert.Equal(QueryType.Occlusion, device.Describe(queries)!.Value.Type);
        Assert.Equal(8u, device.Describe(queries)!.Value.Count);
        Assert.True(device.PipelineCacheData(cache, default).IsOk);

        ShaderModuleHandle keptModule = module;
        QuerySetHandle keptQueries = queries;
        PipelineCacheHandle keptCache = cache;
        device.DestroyRenderPipeline(ref pipeline);
        device.DestroyPipelineLayout(ref pipelineLayout);
        device.DestroyShaderModule(ref module);
        device.DestroyPipelineCache(ref cache);
        device.DestroyQuerySet(ref queries);
        Assert.False(pipeline.IsValid);
        Assert.False(pipelineLayout.IsValid);
        Assert.True(string.IsNullOrEmpty(device.EntryPointOf(keptModule)));
        Assert.Null(device.Describe(keptQueries));
        Assert.True(device.PipelineCacheData(keptCache, default).IsError);
    }

    [Fact]
    public void ABindGroupHandleFromOneDeviceIsRefusedByAnother()
    {
        using NullHost host = new NullHost();
        IDevice a = host.Device;
        IDevice b = host.MakeDevice();
        BindGroupHandle fromA = MakeGroup(a, MakeLayout(a));
        BindGroupHandle fromB = MakeGroup(b, MakeLayout(b));
        Assert.Equal(fromB.Index, fromA.Index); // the same slot in each device's table
        Assert.False(b.LayoutOf(fromA).IsValid);
        Assert.False(a.LayoutOf(fromB).IsValid);
        Assert.True(a.LayoutOf(fromA).IsValid);
        a.DestroyBindGroup(ref fromA);
        b.DestroyBindGroup(ref fromB);
    }

    /// Binding a destroyed pipeline is reported, as every GPU backend reports it: the pass looks
    /// the handle up in the device's table, which says so once, by the label it had.
    [Fact]
    public void BindingADestroyedPipelineIsReportedOnceByItsLabel()
    {
        using NullHost host = new NullHost();
        IDevice device = host.Device;

        ShaderModuleDesc moduleDesc = new ShaderModuleDesc
        {
            Code = new byte[] { 1, 2, 3, 4 },
            EntryPoint = "VSMain",
        };

        ShaderModuleHandle module = device.CreateShaderModule(moduleDesc).Value;
        PipelineLayoutHandle pipelineLayout =
            device.CreatePipelineLayout(new PipelineLayoutDesc()).Value;
        RenderPipelineDesc renderDesc = new RenderPipelineDesc
        {
            Layout = pipelineLayout,
            Label = "probe.pipeline",
        };

        renderDesc.Vertex.Shader = new ProgrammableStage(module, ShaderStage.Vertex);
        RenderPipelineHandle pipeline = device.CreateRenderPipeline(renderDesc).Value;
        RenderPipelineHandle kept = pipeline;
        device.DestroyRenderPipeline(ref pipeline);
        device.DestroyPipelineLayout(ref pipelineLayout);
        device.DestroyShaderModule(ref module);

        ICommandPool? pool = device.CreateCommandPool(QueueType.Graphics).Value;
        ICommandEncoder? encoder = pool.CreateEncoder().Value;

        StaleLines lines = new StaleLines
        {
            Needle = "probe.pipeline",
        };

        RhiLog.SetSink(lines.Take);
        try
        {
            IRenderPassEncoder pass = encoder.BeginRenderPass(new RenderPassDesc());
            pass.SetPipeline(kept);
            pass.SetPipeline(kept);
            pass.End();
        }
        finally
        {
            RhiLog.SetSink(null);
        }

        Assert.Equal(1, lines.Count); // reported once

        pool.DestroyEncoder(ref encoder);
        device.DestroyCommandPool(ref pool);
    }

    private static BindGroupLayoutHandle MakeLayout(IDevice device)
    {
        BindGroupLayoutEntry[] entries =
        [
            BindGroupLayoutEntry.UniformBuffer(0, ShaderStage.Vertex),
            BindGroupLayoutEntry.Sampler(0, ShaderStage.Fragment),
        ];

        BindGroupLayoutDesc desc = new BindGroupLayoutDesc
        {
            Entries = entries,
        };

        return device.CreateBindGroupLayout(desc).Value;
    }

    private static BindGroupHandle MakeGroup(IDevice device, BindGroupLayoutHandle layout)
    {
        BindGroupDesc desc = new BindGroupDesc
        {
            Layout = layout,
        };

        return device.CreateBindGroup(desc).Value;
    }
}
