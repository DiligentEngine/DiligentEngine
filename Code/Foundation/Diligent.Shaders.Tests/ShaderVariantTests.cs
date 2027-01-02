namespace Diligent.Shaders.Tests;

using global::System.Collections.Generic;
using Xunit;

/// The variant model: what a stage declares, what a request collapses to, and what the cook
/// must build.
public class ShaderVariantTests
{
    /// The directive names flags; anything it did not name stays out of the mask.
    /// One file, two stages, two lattices: each stage takes its tagged line; a stage with none
    /// takes the untagged form (the corpus's), else no variants.
    [Fact]
    public void AOneFileShaderDeclaresEachStagesVariants()
    {
        const string OneFile =
            "// variants(vertex): SKINNED INSTANCED\n// variants(fragment): GBUFFER ALPHA_TEST\n";
        Assert.Equal(ShaderFlags.Skinned | ShaderFlags.Instanced,
            ShaderVariants.ParseStageVariantDirective(OneFile, ShaderStage.Vertex).Mask);
        Assert.Equal(ShaderFlags.GBuffer | ShaderFlags.AlphaTest,
            ShaderVariants.ParseStageVariantDirective(OneFile, ShaderStage.Fragment).Mask);
        Assert.False(
            ShaderVariants.ParseStageVariantDirective(OneFile, ShaderStage.Compute).Present);

        // The untagged corpus form is not mistaken for a tagged one, and serves every stage.
        Assert.False(ShaderVariants.ParseVariantDirective(OneFile).Present);

        const string Corpus = "// variants: WIND\n";
        Assert.Equal(ShaderFlags.Wind,
            ShaderVariants.ParseStageVariantDirective(Corpus, ShaderStage.Vertex).Mask);
        Assert.Equal(ShaderFlags.Wind,
            ShaderVariants.ParseStageVariantDirective(Corpus, ShaderStage.Fragment).Mask);
    }

    [Fact]
    public void TheDirectiveMapsNamesToAMask()
    {
        VariantDirective directive = ShaderVariants.ParseVariantDirective("""
            // variants: SKINNED INSTANCED
            float4 main(){}
            """);

        Assert.True(directive.Present, "the directive was found");
        Assert.True(directive.Mask.HasFlag(ShaderFlags.Skinned));
        Assert.True(directive.Mask.HasFlag(ShaderFlags.Instanced));
        Assert.False(directive.Mask.HasFlag(ShaderFlags.GBuffer));

        VariantDirective absent =
            ShaderVariants.ParseVariantDirective("float4 main(){ return 0; }\n");
        Assert.False(absent.Present, "a shader without one declares nothing");
        Assert.Equal(ShaderFlags.None, absent.Mask);
    }

    /// The preserve interface directive is its own per stage flag, independent of the mask.
    [Fact]
    public void ThePreserveInterfaceDirectiveIsItsOwnFlag()
    {
        Assert.True(ShaderVariants.ParsePreserveInterfaceDirective("""
            // variants: HOLES
            // preserve-interface
            void main(){}
            """));
        Assert.False(ShaderVariants.ParsePreserveInterfaceDirective("""
            // variants: HOLES
            void main(){}
            """));
    }

    /// A token that is not a known flag is ignored rather than failing, so a shader may name a
    /// flag that does not exist yet.
    [Fact]
    public void AnUnknownTokenIsIgnored()
    {
        VariantDirective directive = ShaderVariants.ParseVariantDirective(
            "// variants: SKINNED NOT_A_REAL_FLAG GBUFFER\n");

        Assert.True(directive.Present);
        Assert.True(directive.Mask.HasFlag(ShaderFlags.Skinned));
        Assert.True(directive.Mask.HasFlag(ShaderFlags.GBuffer));
        Assert.Equal(ShaderFlags.Skinned | ShaderFlags.GBuffer, directive.Mask);
    }

    /// Canonicalization keeps only the declared bits, which is what makes a request for a flag
    /// the stage ignores land on a variant that exists.
    [Fact]
    public void CanonicalizeKeepsOnlyDeclaredBits()
    {
        ShaderFlags requested = ShaderFlags.Skinned | ShaderFlags.GBuffer;

        // A vertex shader that branches only on SKINNED.
        Assert.Equal(ShaderFlags.Skinned,
            ShaderVariants.CanonicalizeFlags(requested, ShaderFlags.Skinned));
        Assert.Equal(ShaderFlags.None,
            ShaderVariants.CanonicalizeFlags(requested, ShaderFlags.None));
    }

    /// The power set: a mask with k bits yields 2^k variants, and None is always among them.
    [Fact]
    public void ThePowerSetEnumeratesEveryVariant()
    {
        List<ShaderFlags> variants = [];
        ShaderVariants.EnumerateVariants(ShaderFlags.Skinned | ShaderFlags.Instanced, variants);
        Assert.Equal(4, variants.Count);

        bool sawNone = false;
        bool sawBoth = false;
        foreach (ShaderFlags variant in variants)
        {
            if (variant == ShaderFlags.None)
            {
                sawNone = true;
            }

            if (variant == (ShaderFlags.Skinned | ShaderFlags.Instanced))
            {
                sawBoth = true;
            }
        }

        Assert.True(sawNone, "the empty variant is built");
        Assert.True(sawBoth, "and so is the full one");

        List<ShaderFlags> single = [];
        ShaderVariants.EnumerateVariants(ShaderFlags.None, single);
        Assert.Single(single);
        Assert.Equal(ShaderFlags.None, single[0]);
    }

    /// The drift lint catches a stage branching on a flag it did not declare, which
    /// canonicalization would otherwise strip in silence.
    [Fact]
    public void TheDriftLintCatchesAnUndeclaredBranch()
    {
        const string Source = "#ifdef GBUFFER\nfloat x;\n#endif\n";

        List<string> undeclared = [];
        ShaderVariants.FindUndeclaredFlagUses(Source, ShaderFlags.None, undeclared);
        Assert.Single(undeclared);
        Assert.Equal("GBUFFER", undeclared[0]);

        List<string> clean = [];
        ShaderVariants.FindUndeclaredFlagUses(Source, ShaderFlags.GBuffer, clean);
        Assert.Empty(clean);
    }

    /// A comment that merely mentions a flag must NOT fail the cook. Only a real preprocessor
    /// conditional counts, and whitespace after the hash is legal.
    [Fact]
    public void TheDriftLintIgnoresComments()
    {
        const string Source = """
            // GBUFFER is a user-defined marker, see docs
            /* undefined behavior when SKINNED */
            #  ifdef ALPHA_TEST
            #endif
            float4 main() : SV_Target0 { return 0; }
            """;

        List<string> undeclared = [];
        ShaderVariants.FindUndeclaredFlagUses(Source, ShaderFlags.None, undeclared);
        Assert.Single(undeclared);
        Assert.Equal("ALPHA_TEST", undeclared[0]);
    }

    /// A flag name embedded in a longer identifier is not a use of that flag: the match is
    /// whole word, so MY_GBUFFER_THING does not trip the lint.
    [Fact]
    public void TheDriftLintMatchesWholeWords()
    {
        List<string> undeclared = [];
        ShaderVariants.FindUndeclaredFlagUses("#if defined(MY_GBUFFER_THING)\n#endif\n",
            ShaderFlags.None, undeclared);
        Assert.Empty(undeclared);

        List<string> real = [];
        ShaderVariants.FindUndeclaredFlagUses("#if defined(GBUFFER)\n#endif\n",
            ShaderFlags.None, real);
        Assert.Single(real);
        Assert.Equal("GBUFFER", real[0]);
    }

    /// Every flag in the table emits its define, and only the set ones do.
    [Fact]
    public void SetFlagsBecomeDefines()
    {
        List<ShaderDefine> defines = [];
        ShaderFlagNames.AppendDefines(ShaderFlags.Skinned | ShaderFlags.AlphaTest, defines);

        Assert.Equal(2, defines.Count);
        bool sawSkinned = false;
        bool sawAlphaTest = false;
        foreach (ShaderDefine define in defines)
        {
            if (define.Name == "SKINNED")
            {
                sawSkinned = true;
            }

            if (define.Name == "ALPHA_TEST")
            {
                sawAlphaTest = true;
            }

            Assert.Equal("1", define.Value);
        }

        Assert.True(sawSkinned && sawAlphaTest);

        List<ShaderDefine> none = [];
        ShaderFlagNames.AppendDefines(ShaderFlags.None, none);
        Assert.Empty(none);
    }

    /// The table round trips: every flag's name maps back to the flag it came from.
    [Fact]
    public void EveryFlagNameMapsBackToItsFlag()
    {
        foreach (ShaderFlagName entry in ShaderFlagNames.Table)
        {
            Assert.Equal(entry.Flag, ShaderFlagNames.FlagFromName(entry.Define));
        }

        Assert.Equal(ShaderFlags.None, ShaderFlagNames.FlagFromName("NOT_A_FLAG"));

        // Case sensitive, matching the preprocessor.
        Assert.Equal(ShaderFlags.None, ShaderFlagNames.FlagFromName("skinned"));
    }
}
