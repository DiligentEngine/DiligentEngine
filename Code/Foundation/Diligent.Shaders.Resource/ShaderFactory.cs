namespace Diligent.Shaders.Resource;

using global::System;
using global::System.Collections.Generic;
using Diligent.Content;
using Diligent.Core.Serialization;
using Diligent.Resource;

/// Builds a ShaderResource from an authored ShaderSource.
///
/// The build REGISTERS the sources with the shader system and invalidates the shader, so a reload
/// propagates on its own: stale variants are destroyed, the version moves, and any pipeline cache
/// watching that version rebuilds. A material depending on the shader is then just an ordinary
/// resource to resource edge.
public sealed class ShaderFactory : IResourceFactory
{
    private readonly ShaderSystem m_system;

    /// The system is BORROWED and must outlive this.
    public ShaderFactory(ShaderSystem system)
    {
        ArgumentNullException.ThrowIfNull(system);
        m_system = system;
    }

    public ulong ProductTypeId => ResourceManager.ProductTypeIdOf<ShaderResource>();

    public Type CookedType => typeof(ShaderSource);

    /// NOT async: registering sources and invalidating mutate the shared shader system, and the
    /// variants themselves compile lazily on the thread that asks for them anyway, so there is
    /// nothing here worth moving to a worker.
    public bool SupportsAsync => false;

    public object? Create(ResourceManager manager, Instance instance)
    {
        ArgumentNullException.ThrowIfNull(instance);

        ISerializable? stored = instance.ReadObject();
        if (stored is not ShaderSource source)
        {
            return null;
        }

        if (source.Name.Length == 0)
        {
            return null;
        }

        // Each program, each stage with its entry point and the variant lattice the cook compiled,
        // so a request canonicalizes onto a variant the cook proved, as the corpus's do.
        List<ShaderProgram> programs = [];
        source.GetPrograms(programs);
        foreach (ShaderProgram program in programs)
        {
            m_system.RegisterSource(program.Name, ShaderStage.Vertex, program.VertexSource,
                program.VertexEntryPoint, program.VertexVariantMask);
            m_system.RegisterSource(program.Name, ShaderStage.Fragment, program.FragmentSource,
                program.FragmentEntryPoint, program.FragmentVariantMask);

            // Drops variants compiled from the PREVIOUS source and bumps the version, which is
            // what makes a reload observable rather than silently serving stale modules.
            _ = m_system.InvalidateShader(program.Name);
        }

        ShaderResource product = new ShaderResource();
        product.Initialize(m_system, source.Name);
        product.SetDepthPrograms(source.HasProgram(ShaderSource.DepthProgramSuffix),
            source.HasProgram(ShaderSource.PickProgramSuffix), source.DepthProgramsAlways);
        product.SetVertexVariants((ShaderFlags)source.VertexVariantMask);
        product.SetDistortionSurface(source.DistortionSurface);
        return product;
    }
}
