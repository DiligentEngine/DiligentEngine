// NOT `using Diligent.RHI`: its ShaderStage is a different type from this module's, and a
// blanket using makes every mention of the name ambiguous. The RHI types are qualified
// instead, which is also what marks this file as the seam between the two.

namespace Diligent.Shaders;

using global::System;
using global::System.Collections.Generic;
using global::System.Globalization;
using global::System.Text;
using Diligent.Core;

/// Compile on demand, then cache, per shader variant.
///
/// The layer above the stateless compiler that the material and pipeline layers build on. It
/// needs an RHI device to create modules, which is why it lives apart from the RHI free
/// shader module.
///
/// Two modes, and the SAME canonicalization in both:
///   development  a compiler and a source provider, compiling a variant on first request
///   shipped      a cooked pack, serving prebuilt blobs with no compiler at all
///
/// Dev and shipped must canonicalize identically or a build behaves differently from what was
/// tested, which is the whole reason the declared mask is carried in the pack.
///
/// IDisposable where the Beef had a destructor: it owns GPU modules, and a finalizer must not
/// call into a device from another thread.
public sealed class ShaderSystem : IDisposable
{
    private readonly ShaderCompiler? m_compiler;

    private readonly Diligent.RHI.IDevice m_device;

    /// Name and stage to HLSL and entry point.
    private readonly Dictionary<ulong, Source> m_sources = [];

    /// The declared mask per PROVIDER FETCHED source, which is the development half of the
    /// canonicalization contract. An explicitly registered source has no entry and compiles
    /// the raw flags.
    private readonly Dictionary<ulong, ShaderFlags> m_declaredMasks = [];

    /// Keys already complained about, so a per frame retry does not drown the log.
    private readonly HashSet<ulong> m_loggedFailures = [];

    /// Variants that compiled and failed (see GetVariant); forgotten when the source changes.
    private readonly HashSet<ShaderVariantKey> m_failedVariants = [];

    /// Registered shaders whose source includes anything: a change to an include rebuilds
    /// them from the text kept here, since a registered source cannot be fetched again.
    private readonly List<string> m_includingRegistered = [];

    /// Variant to the GPU module it owns.
    private readonly Dictionary<ShaderVariantKey, ShaderModuleHandle> m_cache = [];

    private readonly Dictionary<ulong, ulong> m_versions = [];

    /// Development: the effects parsed from the provider's includes (Effects), read lazily.
    private readonly ShaderEffectLibrary m_sourceEffects = new ShaderEffectLibrary();

    private IShaderSourceProvider? m_provider;

    private CookedShaderPack? m_pack;

    /// BORROWED from whoever set it, usually the file provider.
    private IShaderIncludeResolver? m_includeResolver;

    private bool m_effectsScanned;

    /// The compiler and the device are BORROWED and must outlive this.
    public ShaderSystem(ShaderCompiler compiler, Diligent.RHI.IDevice device)
    {
        m_compiler = compiler;
        m_device = device;
    }

    /// Compiler free construction, for a shipped build serving a pack.
    ///
    /// The on demand compile path is then unavailable, and a registered source cannot be
    /// served: that is what "no compiler ships" means.
    public ShaderSystem(Diligent.RHI.IDevice device)
    {
        m_compiler = null;
        m_device = device;
    }

    /// The DXC optimization level every on demand compile asks for. Three is what a build
    /// wants.
    ///
    /// A test suite is the reason this is settable: optimization is most of what DXC spends
    /// its time on, and a test that only needs a module back gets it nearly three times
    /// sooner at zero. Nothing downstream of here reads the bytecode's quality.
    public int OptimizationLevel { get; set; } = 3;

    public IShaderSourceProvider? SourceProvider => m_provider;

    /// How many variants failed and wait for their source to change.
    public int FailedVariantCount => m_failedVariants.Count;

    public CookedShaderPack? CookedPack => m_pack;

    /// The effects the engine's shaders declare ("effect" blocks in the corpus's includes):
    /// the cooked pack's tables when a pack is set, else parsed from the provider's includes,
    /// read through the include resolver, on the first ask and again after a reload. What a
    /// material whose shader declares an effect's flag takes its effect group from. The
    /// library, and what it holds, stay valid until the next reload, pack, provider or
    /// resolver change.
    public ShaderEffectLibrary Effects
    {
        get
        {
            if (m_pack != null)
            {
                return m_pack.Effects;
            }

            if (!m_effectsScanned)
            {
                ScanSourceEffects();
            }

            return m_sourceEffects;
        }
    }

    /// Maps the RHI's shader format onto the pack's.
    ///
    /// The two enums are parallel but distinct, because the pack layer is RHI free. Pure, so
    /// the mapping is testable without a live device.
    public static CookedShaderFormat SelectCookedFormat(Diligent.RHI.ShaderFormat format) =>
        format switch
        {
            Diligent.RHI.ShaderFormat.DXIL => CookedShaderFormat.Dxil,
            Diligent.RHI.ShaderFormat.WGSL => CookedShaderFormat.Wgsl,
            _ => CookedShaderFormat.SpirV,
        };

    /// Registers a stage's HLSL, taking a copy, and the entry point that stage's function is
    /// called in it (one file may serve both stages as VSMain and PSMain).
    ///
    /// With a declared variant mask (a cooked shader asset's lattice) requests canonicalize
    /// onto it, as the corpus's do; without one the RAW requested flags compile, every
    /// requested define applied. Registering forgets the shader's failed variants.
    public void RegisterSource(string name, ShaderStage stage, string hlsl, string entryPoint,
        ShaderFlags? declaredMask = null)
    {
        ArgumentNullException.ThrowIfNull(hlsl);

        ulong key = SourceKey(name, stage);
        Changes++;
        m_sources[key] = new Source { Hlsl = hlsl, EntryPoint = entryPoint };

        // Explicit registration overrides whatever a provider fetch had decided.
        if (declaredMask.HasValue)
        {
            m_declaredMasks[key] = declaredMask.Value;
        }
        else
        {
            m_declaredMasks.Remove(key);
        }

        ForgetFailures(ShaderFlagNames.ShaderNameHash(name));
        if (hlsl.Contains("#include", StringComparison.Ordinal))
        {
            bool known = false;
            foreach (string including in m_includingRegistered)
            {
                known = known || string.Equals(including, name, StringComparison.Ordinal);
            }

            if (!known)
            {
                m_includingRegistered.Add(name);
            }
        }
    }

    /// The provider is BORROWED and may be null.
    public void SetSourceProvider(IShaderSourceProvider? provider)
    {
        m_provider = provider;
        Changes++;
        m_effectsScanned = false;
    }

    /// The cooked pack is BORROWED. Setting it puts this into shipped mode, where a request
    /// is canonicalized against the stage's declared mask and looked up rather than compiled,
    /// and a miss is a loud cook coverage bug.
    public void SetCookedPack(CookedShaderPack? pack)
    {
        m_pack = pack;
        Changes++;
        m_effectsScanned = false;
    }

    /// Where a shared .hlsli is resolved from, BORROWED.
    ///
    /// This replaces a list of native directories: the compiler asks the resolver rather than
    /// opening a path, so a corpus behind a mount or a pak serves includes the same way a
    /// directory does.
    public void SetIncludeResolver(IShaderIncludeResolver? resolver)
    {
        m_includeResolver = resolver;
        m_effectsScanned = false;
    }

    /// An effect by its name ("Wind"); null when no include declares it.
    public ShaderEffect? FindEffect(string name) => Effects.Find(name);

    /// The effect a variant flag turns on (one flag, Wind); null when none.
    public ShaderEffect? EffectForFlag(ShaderFlags flag) => Effects.ForFlag(flag);

    /// Asks the provider what changed, drops those sources and their variants, and bumps
    /// their versions so a pipeline cache rebuilds.
    ///
    /// Call once per frame. Returns how many shaders reloaded.
    public int PumpReloads()
    {
        if (m_provider == null)
        {
            return 0;
        }

        List<string> changed = [];
        if (!m_provider.PollChanges(changed))
        {
            return 0;
        }

        int reloaded = 0;
        bool includeChanged = false;
        foreach (string name in changed)
        {
            if (name.EndsWith(".hlsli", StringComparison.Ordinal))
            {
                includeChanged = true;
                continue;
            }

            // Dropped rather than refetched here: the next request pulls it, so a shader
            // nothing asks for costs nothing to reload.
            RemoveSource(name);
            InvalidateShader(name);
            reloaded++;
        }

        if (includeChanged)
        {
            // The provider's own shaders are named above; a registered shader that includes
            // anything may include the changed file, and keeps its text.
            foreach (string name in m_includingRegistered)
            {
                InvalidateShader(name);
                reloaded++;
            }
        }

        // A registered shader (a project's) may include a changed library file; the provider
        // cannot say which, so every remembered failure gets another compile.
        m_failedVariants.Clear();

        // An include may have changed an effect block; they are read again on the next ask.
        m_effectsScanned = false;
        return reloaded;
    }

    /// Drops the cached source text for every stage of a shader.
    public void RemoveSource(string name)
    {
        Changes++;
        ShaderStage[] stages =
            [ShaderStage.Vertex, ShaderStage.Fragment, ShaderStage.Compute];
        foreach (ShaderStage stage in stages)
        {
            ulong key = SourceKey(name, stage);
            m_sources.Remove(key);
            m_declaredMasks.Remove(key);
        }
    }

    /// The GPU module for a variant, compiled or looked up on first request and cached.
    ///
    /// Invalid when the source is unknown or the compile failed. A failed variant is
    /// remembered until its source changes (RegisterSource, InvalidateShader, a reload), so a
    /// broken shader is compiled and reported once, not every frame the renderer asks for it;
    /// fixing it and saving still works.
    public ShaderModuleHandle GetVariant(string name, ShaderStage stage,
        ShaderFlags flags)
    {
        if (m_pack == null)
        {
            return GetCompiledVariant(name, stage, flags);
        }

        // A registered source (a project's shader, a bespoke inline one) compiles while a
        // compiler is here: the editor's source is newer than any pack. Without one (a
        // shipped build), or when the source is empty (an export stripped it and cooked the
        // shader into the pack instead: a dist's player can still carry a compiler, a dev
        // build does), the pack serves it like the corpus, with its entry points and
        // lattices, and only a variant it lacks is a loud miss.
        if ((m_compiler != null)
            && m_sources.TryGetValue(SourceKey(name, stage), out Source? registered)
            && (registered.Hlsl.Length != 0))
        {
            return GetCompiledVariant(name, stage, flags);
        }

        return GetCookedVariant(name, stage, flags);
    }

    /// The variant flags name's stage declares (its "// variants" line, or the lattice a
    /// cooked shader was registered or packed with): what a material on the shader may turn
    /// on, so which effect groups it carries. Served the way GetVariant would serve the stage:
    /// a registered source's mask, else the pack's, else the provider's source, fetched and
    /// remembered as a compile would. None when unknown.
    public ShaderFlags DeclaredVariants(string name, ShaderStage stage)
    {
        ulong key = SourceKey(name, stage);
        m_sources.TryGetValue(key, out Source? registered);
        bool compiles = (m_compiler != null) && (registered != null)
            && (registered.Hlsl.Length != 0);
        if ((m_pack != null) && !compiles)
        {
            return m_pack.DeclaredMask(ShaderFlagNames.ShaderNameHash(name), stage);
        }

        if (m_declaredMasks.TryGetValue(key, out ShaderFlags mask))
        {
            return mask;
        }

        if (registered != null)
        {
            // Registered without a lattice: the raw flags compile, so its directive says what
            // its code reads.
            VariantDirective directive =
                ShaderVariants.ParseStageVariantDirective(registered.Hlsl, stage);
            return directive.Present ? directive.Mask : ShaderFlags.None;
        }

        if (FetchFromProvider(name, stage, key))
        {
            return m_declaredMasks.TryGetValue(key, out ShaderFlags fetched)
                ? fetched
                : ShaderFlags.None;
        }

        return ShaderFlags.None;
    }

    /// Destroys every cached variant of a shader and bumps its version, which is the reload
    /// signal a pipeline cache polls. Returns how many were dropped.
    public int InvalidateShader(string name)
    {
        ulong nameHash = ShaderFlagNames.ShaderNameHash(name);
        ForgetFailures(nameHash);

        List<ShaderVariantKey> toRemove = [];
        foreach (KeyValuePair<ShaderVariantKey, ShaderModuleHandle> pair
            in m_cache)
        {
            if (pair.Key.NameHash != nameHash)
            {
                continue;
            }

            if (pair.Value.IsValid)
            {
                ShaderModuleHandle module = pair.Value;
                m_device.DestroyShaderModule(ref module);
            }

            toRemove.Add(pair.Key);
        }

        foreach (ShaderVariantKey key in toRemove)
        {
            m_cache.Remove(key);
        }

        BumpVersion(nameHash);
        return toRemove.Count;
    }

    /// A shader's monotonic version, bumped on each invalidation.
    ///
    /// A pipeline cache stamps its pipelines with this and rebuilds when it changes. Zero for
    /// a shader never registered or invalidated.
    public ulong Version(string name) =>
        m_versions.TryGetValue(ShaderFlagNames.ShaderNameHash(name), out ulong version)
            ? version
            : 0;

    /// Moves when any shader is registered or reloaded: what was kept of their declared variants
    /// is to be asked again.
    public ulong Changes { get; private set; }

    public void Dispose() => DestroyAll();

    /// Development: parses the effect blocks of every include the provider serves. A
    /// malformed block or a second effect for a name or flag is logged and left out (the
    /// compile that includes it fails naming the line; the cook refuses it).
    private void ScanSourceEffects()
    {
        m_sourceEffects.Clear();
        m_effectsScanned = true;
        if ((m_provider == null) || (m_includeResolver == null))
        {
            return;
        }

        List<string> includes = [];
        m_provider.CollectIncludeNames(includes);
        foreach (string include in includes)
        {
            StringBuilder text = new StringBuilder();
            if (!m_includeResolver.LoadInclude(include, text))
            {
                continue;
            }

            string source = text.ToString();
            if (!ShaderProperties.HasEffect(source))
            {
                continue;
            }

            List<ShaderEffectBlock> blocks = [];
            ShaderProperties.ParseEffects(source, blocks);
            foreach (ShaderEffectBlock block in blocks)
            {
                if (!block.IsOk)
                {
                    foreach (ShaderPropertyError error in block.Errors)
                    {
                        Console.Error.WriteLine(string.Create(CultureInfo.InvariantCulture,
                            $"Diligent.Shaders: shader effect in '{include}' line {error.Line}: {error.Message}"));
                    }

                    continue;
                }

                if (!m_sourceEffects.Add(block.Effect, out string clash))
                {
                    Console.Error.WriteLine(string.Create(CultureInfo.InvariantCulture,
                        $"Diligent.Shaders: shader effect in '{include}': {clash}"));
                }
            }
        }
    }

    /// The blob format this device consumes.
    private CookedShaderFormat FormatForDevice() =>
        SelectCookedFormat(m_device.PreferredShaderFormat);

    /// The development path: resolve the source, canonicalize, compile, cache.
    ///
    /// A provider fetched source is canonicalized against its declared mask EXACTLY as the
    /// cooked path does. That is what makes development and a shipped build agree, and it
    /// dedupes variants: a pixel shader that ignores SKINNED stops recompiling per skin.
    private ShaderModuleHandle GetCompiledVariant(string name, ShaderStage stage,
        ShaderFlags flags)
    {
        ulong sourceKey = SourceKey(name, stage);
        if (!m_sources.ContainsKey(sourceKey)
            && !FetchFromProvider(name, stage, sourceKey))
        {
            return ShaderModuleHandle.Invalid;
        }

        ShaderFlags canonical = flags;
        if (m_declaredMasks.TryGetValue(sourceKey, out ShaderFlags mask))
        {
            canonical = ShaderVariants.CanonicalizeFlags(flags, mask);
        }

        ShaderVariantKey key = new ShaderVariantKey(ShaderFlagNames.ShaderNameHash(name),
            stage, canonical);
        if (m_cache.TryGetValue(key, out ShaderModuleHandle cached))
        {
            return cached;
        }

        // A variant that failed waits for its source to change: compiled and reported once,
        // not every frame the renderer asks for it.
        if (m_failedVariants.Contains(key))
        {
            return ShaderModuleHandle.Invalid;
        }

        Source source = m_sources[sourceKey];
        ShaderModuleHandle module =
            Compile(source.Hlsl, source.EntryPoint, stage, canonical);
        if (!module.IsValid)
        {
            m_failedVariants.Add(key);
            return ShaderModuleHandle.Invalid;
        }

        m_cache[key] = module;
        return module;
    }

    private bool FetchFromProvider(string name, ShaderStage stage, ulong sourceKey)
    {
        if (m_provider == null)
        {
            return false;
        }

        StringBuilder hlsl = new StringBuilder();
        StringBuilder entryPoint = new StringBuilder();
        if (!m_provider.FetchSource(name, stage, hlsl, entryPoint))
        {
            return false;
        }

        Source fetched = new Source
        {
            Hlsl = hlsl.ToString(),
            EntryPoint = entryPoint.ToString(),
        };
        m_sources[sourceKey] = fetched;

        // A corpus source carries the variant directive; absent means single variant, the
        // same rule the cook applies.
        VariantDirective directive = ShaderVariants.ParseVariantDirective(fetched.Hlsl);
        m_declaredMasks[sourceKey] =
            directive.Present ? directive.Mask : ShaderFlags.None;
        return true;
    }

    /// The shipped path: canonicalize, look up the prebuilt blob, create the module.
    ///
    /// Cached under the CANONICAL key, so requests differing only in ignored flags share one
    /// module.
    private ShaderModuleHandle GetCookedVariant(string name, ShaderStage stage,
        ShaderFlags flags)
    {
        ulong nameHash = ShaderFlagNames.ShaderNameHash(name);
        ShaderFlags canonical = ShaderVariants.CanonicalizeFlags(flags,
            m_pack!.DeclaredMask(nameHash, stage));

        ShaderVariantKey key = new ShaderVariantKey(nameHash, stage, canonical);
        if (m_cache.TryGetValue(key, out ShaderModuleHandle cached))
        {
            return cached;
        }

        CookedShaderFormat format = FormatForDevice();
        if (!m_pack.Find(nameHash, stage, canonical, format)
            .TryGetValue(out ReadOnlyMemory<byte> blob))
        {
            ReportCookMiss(name, nameHash, stage, flags, canonical, format);
            return ShaderModuleHandle.Invalid;
        }

        // The entry the cook compiled this stage for; a pack without one predates entry names
        // (format 3; the reader takes 4 alone) and is refused at load, so empty here is a cook
        // bug.
        string entryPoint = m_pack.EntryPoint(nameHash, stage);
        if (entryPoint.Length == 0)
        {
            Console.Error.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"Diligent.Shaders: cooked shader '{name}' stage {stage} has no entry point in the pack"));
            return ShaderModuleHandle.Invalid;
        }

        Diligent.RHI.ShaderModuleDesc desc = new Diligent.RHI.ShaderModuleDesc();
        desc.Code = blob;
        desc.EntryPoint = entryPoint;
        if (!m_device.CreateShaderModule(desc)
            .TryGetValue(out ShaderModuleHandle module))
        {
            return ShaderModuleHandle.Invalid;
        }

        m_cache[key] = module;
        return module;
    }

    private ShaderModuleHandle Compile(string source, string entryPoint,
        ShaderStage stage, ShaderFlags flags)
    {
        // Compiler free pack mode: on demand compilation is simply unavailable.
        if (m_compiler == null)
        {
            return ShaderModuleHandle.Invalid;
        }

        bool isDX12 = m_device.Type == Diligent.RHI.DeviceType.DX12;
        ShaderTarget target = isDX12 ? ShaderTarget.DXIL : ShaderTarget.SPIRV;

        List<ShaderDefine> defines = [];
        ShaderFlagNames.AppendDefines(flags, defines);

        CompileOptions options = new CompileOptions();
        options.ShaderModel = "6_0";
        options.OptimizationLevel = OptimizationLevel;
        options.Defines = [.. defines];
        options.IncludeResolver = m_includeResolver;
        options.PreserveInterface = ShaderVariants.ParsePreserveInterfaceDirective(source);
        if (!isDX12)
        {
            // Vulkan and WebGPU: shift the register spaces so HLSL b, t, u and s registers do
            // not collide in SPIR-V.
            options.BindingShifts = BindingShifts.Standard;
            options.BindingShiftSets = 4;
            if (m_device.Type == Diligent.RHI.DeviceType.WebGPU)
            {
                // naga rejects the SPIR-V 1.4 and later instructions a vulkan1.3 compile
                // emits.
                options.SpirvTargetEnvironment = "vulkan1.1";
            }
        }

        CompileResult compiled = m_compiler.Compile(Encoding.UTF8.GetBytes(source), stage,
            entryPoint, target, options);

        if (!compiled.Success)
        {
            if (!string.IsNullOrEmpty(compiled.Messages))
            {
                Console.Error.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"Diligent.Shaders: variant compile failed: {compiled.Messages}"));
            }

            return ShaderModuleHandle.Invalid;
        }

        Diligent.RHI.ShaderModuleDesc desc = new Diligent.RHI.ShaderModuleDesc();
        desc.Code = compiled.Bytecode;
        desc.EntryPoint = entryPoint;
        return m_device.CreateShaderModule(desc)
            .TryGetValue(out ShaderModuleHandle module)
            ? module
            : ShaderModuleHandle.Invalid;
    }

    /// Loud, but ONCE per variant: a pipeline layer retries every frame, and a full pack dump
    /// per frame would drown the log.
    private void ReportCookMiss(string name, ulong nameHash, ShaderStage stage,
        ShaderFlags requested, ShaderFlags canonical, CookedShaderFormat format)
    {
        ulong missKey = unchecked(SourceKey(name, stage) * Hashing.FnvPrime)
            ^ ((ulong)canonical << 32);
        if (!m_loggedFailures.Add(missKey))
        {
            return;
        }

        ShaderFlags mask = m_pack!.DeclaredMask(nameHash, stage);
        Console.Error.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Diligent.Shaders: cooked variant missing from the pack, which is a cook coverage bug: '{name}' stage {stage} canonical flags {(uint)canonical} (requested {(uint)requested}, declared mask {(uint)mask}, format {format})"));

        // What the pack DID cook for this stage, so the gap shows its shape rather than only
        // its absence.
        m_pack.ForEachVariant(nameHash, stage, (flags, cookedFormat) =>
            Console.Error.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"    the pack has: flags {(uint)flags} format {cookedFormat}")));
    }

    private void DestroyAll()
    {
        foreach (KeyValuePair<ShaderVariantKey, ShaderModuleHandle> pair
            in m_cache)
        {
            if (pair.Value.IsValid)
            {
                ShaderModuleHandle module = pair.Value;
                m_device.DestroyShaderModule(ref module);
            }
        }

        m_cache.Clear();
    }

    /// Drops the remembered failures of a shader's variants: its source changed.
    private void ForgetFailures(ulong nameHash)
    {
        List<ShaderVariantKey> forget = [];
        foreach (ShaderVariantKey key in m_failedVariants)
        {
            if (key.NameHash == nameHash)
            {
                forget.Add(key);
            }
        }

        foreach (ShaderVariantKey key in forget)
        {
            m_failedVariants.Remove(key);
        }
    }

    private static ulong SourceKey(string name, ShaderStage stage) =>
        unchecked(ShaderFlagNames.ShaderNameHash(name) * Hashing.FnvPrime) ^ (ulong)stage;

    private void BumpVersion(ulong nameHash)
    {
        Changes++;
        m_versions[nameHash] =
            m_versions.TryGetValue(nameHash, out ulong version) ? version + 1 : 1;
    }

    /// A stage's source and the name of its function in it.
    private sealed class Source
    {
        public string Hlsl { get; init; } = string.Empty;

        public string EntryPoint { get; init; } = string.Empty;
    }
}
