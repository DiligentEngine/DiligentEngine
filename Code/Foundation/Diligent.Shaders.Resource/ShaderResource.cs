namespace Diligent.Shaders.Resource;

using Diligent.RHI;
using ShaderStage = Diligent.Shaders.ShaderStage;

/// The runtime handle for a shader: its name, and the system its variants live in.
///
/// It holds NO variants of its own. Those belong to the shared shader system, which is what lets
/// two materials referring to the same shader share compiled modules rather than each compiling
/// their own.
public sealed class ShaderResource
{
    private ShaderSystem? m_system;
    private ShaderFlags m_vertexVariants = ShaderFlags.None;
    private bool m_distortionSurface;
    private string m_name = string.Empty;
    private string m_depthName = string.Empty;
    private string m_pickName = string.Empty;
    private bool m_depthProgramsAlways;

    public string Name => m_name;

    /// The variant flags the shader's main vertex stage declares (its cooked lattice): what a
    /// material on it may turn on, so which effect groups it carries (an effect's flag here, WIND,
    /// gives the material the effect's group).
    public ShaderFlags VertexVariants => m_vertexVariants;

    /// The shader system the shader lives in (borrowed; null for a handle never initialised):
    /// where the effects' tables are served.
    public ShaderSystem? System => m_system;

    /// The reload signal, bumped whenever the shader is rebuilt.
    ///
    /// A pipeline cache stamps its pipelines with this and rebuilds when it moves, which is how an
    /// edit to a shader reaches a pipeline that was built from it.
    public ulong Version => (m_system != null) ? m_system.Version(m_name) : 0;

    /// The system is BORROWED and must outlive this. Null is allowed and is what a handle whose
    /// system has gone looks like: every accessor answers rather than faulting.
    public void Initialize(ShaderSystem? system, string name)
    {
        m_system = system;
        m_name = name;
    }

    public void SetVertexVariants(ShaderFlags mask) => m_vertexVariants = mask;

    /// Whether the shader is a distortion surface, which only a Distortion blend material may
    /// draw with, and which such a material needs.
    public bool IsDistortionSurface => m_distortionSurface;

    public void SetDistortionSurface(bool distortion) => m_distortionSurface = distortion;

    /// Records the shader's own depth like programs (a ShaderSource's .depth and .pick), and
    /// whether they replace the built-ins for every material or only for a masked one.
    public void SetDepthPrograms(bool depth, bool pick, bool always)
    {
        m_depthName = depth ? (m_name + ShaderSource.DepthProgramSuffix) : string.Empty;
        m_pickName = pick ? (m_name + ShaderSource.PickProgramSuffix) : string.Empty;
        m_depthProgramsAlways = always;
    }

    /// The program a material on this shader draws the depth prepass and shadows with: the
    /// shader's own when it has one and needs it (it moves its vertices, or the material is masked
    /// and cuts out with the shader's alpha); empty is the built-in.
    public string DepthProgram(bool masked) =>
        (m_depthProgramsAlways || masked) ? m_depthName : string.Empty;

    /// The program its pick draws with, chosen as DepthProgram is.
    public string PickProgram(bool masked) =>
        (m_depthProgramsAlways || masked) ? m_pickName : string.Empty;

    public ShaderModuleHandle GetVariant(ShaderStage stage, ShaderFlags flags) =>
        (m_system == null) ? ShaderModuleHandle.Invalid : m_system.GetVariant(m_name, stage, flags);
}
