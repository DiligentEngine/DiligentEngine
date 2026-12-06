namespace Diligent.Shaders;

/// Everything about a compile except the source and what it is for.
///
/// The Beef held its two sequences as spans. A C# struct cannot hold a Span without being a
/// ref struct, and a ref struct cannot be a field, boxed or captured, which this is all
/// three of: they are arrays here, and a caller that had a span of its own passes
/// ToArray or an array it already has.
public struct CompileOptions
{
    public CompileOptions()
    {
    }

    public string ShaderModel = "6_0";

    /// The SPIR-V target environment, passed as -fspv-target-env.
    ///
    /// vulkan1.3 for the Vulkan backend. WebGPU compiles must ask for vulkan1.1: naga's
    /// SPIR-V frontend rejects the 1.4 and later instructions DXC emits above 1.1,
    /// OpCopyLogical among them.
    public string SpirvTargetEnvironment = "vulkan1.3";

    public int OptimizationLevel = 3;

    public bool EnableDebugInfo = false;

    public bool RowMajorMatrices = false;

    public ShaderDefine[]? Defines = null;

    /// Native include directories, passed as -I to the default disk handler. IGNORED when
    /// IncludeResolver is set.
    public string[]? IncludePaths = null;

    /// Where #include is resolved from, when it is not the native filesystem. A mount, a
    /// pak or memory: the compiler asks this rather than opening a path.
    public IShaderIncludeResolver? IncludeResolver = null;

    public BindingShifts BindingShifts = new BindingShifts();

    /// How many descriptor sets the shifts are applied to.
    ///
    /// DXC takes a shift per set, so a shader using set 3 needs the shift declared for set 3
    /// or its bindings land unshifted.
    public uint BindingShiftSets = 1;

    /// SPIR-V only: keeps unused stage interface variables rather than stripping them, which
    /// is what makes a declared but unread input still occupy its location. Set from a
    /// stage's "// preserve-interface" directive.
    public bool PreserveInterface = false;

    /// The source's file name as its author knows it (Toon.hlsl): DXC's messages name it
    /// (Toon.hlsl:12:5: error: ...) instead of a placeholder. Empty is DXC's default.
    public string SourceName = string.Empty;

    /// The options a shader the RHI binds directly takes for target (an RHI sample's):
    /// optimized, SPIR-V with the standard binding shifts over four sets, and, for native
    /// WebGPU, SPIR-V at vulkan1.1, which naga reads. One definition, so a sample compiled
    /// as it runs and the same sample's shader cooked into a pack are the same bytes.
    public static CompileOptions Direct(ShaderTarget target, string shaderModel,
        bool forWebGpu = false)
    {
        CompileOptions options = new CompileOptions();
        options.ShaderModel = shaderModel;
        options.OptimizationLevel = 3;
        if (target == ShaderTarget.SPIRV)
        {
            options.BindingShifts = Shaders.BindingShifts.Standard;
            options.BindingShiftSets = 4;
            if (forWebGpu)
            {
                // naga rejects SPIR-V 1.4 and later.
                options.SpirvTargetEnvironment = "vulkan1.1";
            }
        }

        return options;
    }
}
