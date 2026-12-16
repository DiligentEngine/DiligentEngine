using System;
using Diligent.RHI;
using Diligent.Shaders;
using Diligent.VFS;

namespace Diligent.GUI;

// The VG shaders a host draws the GUI with.
//
// VgShaderSet names them (the vertex and fragment shaders every draw needs, and those of the
// gradients, the distance field text, box shadows, analytic boxes, layers and blurs, each
// optional: a missing one leaves its draws to a fallback, as VG's renderer has it).
// VgShaderLibrary resolves them from an application's data mount through the shared shader host:
// cooked from the shader pack in a build that ships, compiled from sources in development. A test
// hands GuiHost a set of its own instead.

/// The modules are borrowed: whoever made them (a VgShaderLibrary, a test) outlives every host
/// that draws with them.
public struct VgShaderSet
{
    public ShaderModuleHandle Vertex = ShaderModuleHandle.Invalid;
    public ShaderModuleHandle Fragment = ShaderModuleHandle.Invalid;
    public ShaderModuleHandle GradientRadial = ShaderModuleHandle.Invalid;
    public ShaderModuleHandle GradientConic = ShaderModuleHandle.Invalid;
    public ShaderModuleHandle DistanceField = ShaderModuleHandle.Invalid;
    public ShaderModuleHandle BoxShadow = ShaderModuleHandle.Invalid;
    public ShaderModuleHandle BoxVertex = ShaderModuleHandle.Invalid;
    public ShaderModuleHandle BoxFragment = ShaderModuleHandle.Invalid;
    public ShaderModuleHandle Layer = ShaderModuleHandle.Invalid;
    public ShaderModuleHandle BlurVertex = ShaderModuleHandle.Invalid;
    public ShaderModuleHandle BlurFragment = ShaderModuleHandle.Invalid;

    /// Draws runs of shapes, text, images, boxes and shadows at once (UnifiedBatch).
    public ShaderModuleHandle UnifiedVertex = ShaderModuleHandle.Invalid;
    public ShaderModuleHandle UnifiedFragment = ShaderModuleHandle.Invalid;

    /// Declared so the field initializers above run: `new VgShaderSet()` is every handle invalid,
    /// which `default` is too here, since Invalid is the zero handle. It is written out because
    /// the Beef wrote it, and because a handle whose Invalid moved would silently change what a
    /// defaulted set means.
    public VgShaderSet()
    {
    }

    /// Whether anything can be drawn: the two every draw needs are there.
    public readonly bool IsUsable => Vertex.IsValid && Fragment.IsValid;
}

// The two ShaderStages are different types, the RHI's and the shader system's, so the one the
// host resolves variants by is written out: the module that owns GetVariant says the same in its
// own header.

/// The VG shaders from an application's data mount. Owns them (its shader host does): it outlives
/// the hosts that draw with them.
public sealed class VgShaderLibrary : IDisposable
{
    /// Owns the modules the set names.
    private readonly ShaderSystemHost m_host = new ShaderSystemHost();

    private VgShaderSet m_set = new VgShaderSet();

    public VgShaderSet Set => m_set;

    /// Resolves the set for `device` from `data` (borrowed while the library lives); false when
    /// neither a compiler with sources nor a cooked pack is there, or the two needed are not.
    public bool Load(IDevice device, IFileSystem data)
    {
        if (m_host.Initialize(device, data).IsError)
        {
            return false;
        }

        m_set.Vertex = m_host.GetVariant("vg", Diligent.Shaders.ShaderStage.Vertex, ShaderFlags.None);
        m_set.Fragment = m_host.GetVariant("vg", Diligent.Shaders.ShaderStage.Fragment, ShaderFlags.None);
        m_set.GradientRadial =
            m_host.GetVariant("vg_grad_radial", Diligent.Shaders.ShaderStage.Fragment, ShaderFlags.None);
        m_set.GradientConic =
            m_host.GetVariant("vg_grad_conic", Diligent.Shaders.ShaderStage.Fragment, ShaderFlags.None);
        m_set.DistanceField = m_host.GetVariant("vg_df", Diligent.Shaders.ShaderStage.Fragment, ShaderFlags.None);
        m_set.BoxShadow = m_host.GetVariant("vg_shadow", Diligent.Shaders.ShaderStage.Fragment, ShaderFlags.None);
        m_set.BoxVertex = m_host.GetVariant("vg_box", Diligent.Shaders.ShaderStage.Vertex, ShaderFlags.None);
        m_set.BoxFragment = m_host.GetVariant("vg_box", Diligent.Shaders.ShaderStage.Fragment, ShaderFlags.None);
        m_set.Layer = m_host.GetVariant("vg_layer", Diligent.Shaders.ShaderStage.Fragment, ShaderFlags.None);
        m_set.BlurVertex = m_host.GetVariant("vg_blur", Diligent.Shaders.ShaderStage.Vertex, ShaderFlags.None);
        m_set.BlurFragment = m_host.GetVariant("vg_blur", Diligent.Shaders.ShaderStage.Fragment, ShaderFlags.None);
        m_set.UnifiedVertex = m_host.GetVariant("vg_unified", Diligent.Shaders.ShaderStage.Vertex, ShaderFlags.None);
        m_set.UnifiedFragment = m_host.GetVariant("vg_unified", Diligent.Shaders.ShaderStage.Fragment, ShaderFlags.None);
        return m_set.IsUsable;
    }

    public void Dispose() => m_host.Dispose();
}
