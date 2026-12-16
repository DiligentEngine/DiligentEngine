using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using Diligent.Core.Serialization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Diligent.Core.Generators.Tests;

/// Compiles source text with a generator attached and hands back what it produced.
///
/// This is what lets a test read the generated TEXT rather than only the behaviour of the code it
/// turned into, and it is the only place a diagnostic the generator reports can be asserted
/// without a build that is supposed to fail.
internal static class GeneratorHarness
{
    /// Every assembly the test host itself was given, which is the simplest honest set of
    /// references: whatever this project compiles against, the compiled source compiles against.
    private static readonly ImmutableArray<MetadataReference> References = BuildReferences();

    public static GeneratorRun Run(IIncrementalGenerator generator, string source) =>
        RunAll(source, generator);

    /// Several generators at once, which is how the pair is actually loaded: the registry's
    /// output names the consts the serialize generator emits, so running it alone produces code
    /// that cannot compile and says nothing about the generator.
    public static GeneratorRun RunAll(string source, params IIncrementalGenerator[] generators)
    {
        CSharpCompilation compilation = CSharpCompilation.Create(
            "Probe",
            [CSharpSyntaxTree.ParseText(source)],
            References,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

        GeneratorDriver driver = CSharpGeneratorDriver.Create(generators);
        driver = driver.RunGeneratorsAndUpdateCompilation(
            compilation, out Compilation output, out ImmutableArray<Diagnostic> _);

        GeneratorDriverRunResult result = driver.GetRunResult();

        Dictionary<string, string> generated = new Dictionary<string, string>(
            StringComparer.Ordinal);
        foreach (GeneratedSourceResult source2 in result.Results.SelectMany(r => r.GeneratedSources))
        {
            generated[source2.HintName] = source2.SourceText.ToString();
        }

        // The output compilation's own errors matter as much as the generator's diagnostics: a
        // generator that emits code which does not compile has failed, however quietly.
        ImmutableArray<Diagnostic> errors = output.GetDiagnostics()
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .ToImmutableArray();

        return new GeneratorRun(generated, result.Diagnostics, errors);
    }

    /// Compiles source text with a generator attached and LOADS the result, its module
    /// initializers run, so a case can drive the generated code rather than only read it. Throws
    /// with the errors when it does not compile.
    public static System.Reflection.Assembly Load(IIncrementalGenerator generator, string source)
    {
        CSharpCompilation compilation = CSharpCompilation.Create(
            $"Probe{Guid.NewGuid():N}",
            [CSharpSyntaxTree.ParseText(source)],
            References,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,
                nullableContextOptions: NullableContextOptions.Enable, allowUnsafe: true));

        GeneratorDriver driver = CSharpGeneratorDriver.Create(generator);
        _ = driver.RunGeneratorsAndUpdateCompilation(compilation, out Compilation output,
            out ImmutableArray<Diagnostic> _);

        using MemoryStream image = new MemoryStream();
        Microsoft.CodeAnalysis.Emit.EmitResult emitted = output.Emit(image);
        if (!emitted.Success)
        {
            throw new InvalidOperationException(string.Join(Environment.NewLine,
                emitted.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
        }

        System.Reflection.Assembly assembly = System.Reflection.Assembly.Load(image.ToArray());
        System.Runtime.CompilerServices.RuntimeHelpers.RunModuleConstructor(
            assembly.ManifestModule.ModuleHandle);
        return assembly;
    }

    /// Runs an ANALYZER over source text instead of a generator, and hands back what it said
    /// along with the compilation's own errors, so a probe that does not compile cannot pass as a
    /// clean analysis.
    public static AnalyzerRun Analyze(DiagnosticAnalyzer analyzer, string source)
    {
        CSharpCompilation compilation = CSharpCompilation.Create(
            "Probe",
            [CSharpSyntaxTree.ParseText(source)],
            References,
            new CSharpCompilationOptions(
                OutputKind.DynamicallyLinkedLibrary,
                nullableContextOptions: NullableContextOptions.Enable));

        ImmutableArray<Diagnostic> reported = compilation
            .WithAnalyzers(ImmutableArray.Create(analyzer))
            .GetAnalyzerDiagnosticsAsync()
            .GetAwaiter()
            .GetResult();

        ImmutableArray<Diagnostic> errors = compilation.GetDiagnostics()
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .ToImmutableArray();

        return new AnalyzerRun(reported, errors);
    }

    private static ImmutableArray<MetadataReference> BuildReferences()
    {
        ImmutableArray<MetadataReference>.Builder references =
            ImmutableArray.CreateBuilder<MetadataReference>();

        if (AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") is string platform)
        {
            foreach (string path in platform.Split(Path.PathSeparator))
            {
                if (path.Length > 0 && File.Exists(path))
                {
                    references.Add(MetadataReference.CreateFromFile(path));
                }
            }
        }

        // Named explicitly, so a trimmed host that did not list it still has the attributes the
        // compiled source applies.
        string core = typeof(ISerializer).Assembly.Location;
        if (core.Length > 0 && !references.Any(r => r.Display == core))
        {
            references.Add(MetadataReference.CreateFromFile(core));
        }

        return references.ToImmutable();
    }
}

/// What one run produced: the sources by hint name, the generator's own diagnostics, and any
/// error the generated code itself caused.
internal sealed record GeneratorRun(
    Dictionary<string, string> Sources,
    ImmutableArray<Diagnostic> Diagnostics,
    ImmutableArray<Diagnostic> Errors)
{
    public string Only()
    {
        if (Sources.Count != 1)
        {
            throw new InvalidOperationException(
                $"expected one generated source, got {Sources.Count}: "
                    + string.Join(", ", Sources.Keys));
        }

        return Sources.Values.First();
    }

    public bool HasDiagnostic(string id) => Diagnostics.Any(d => d.Id == id);
}

/// What one analysis reported, and whatever the probe source itself failed to compile.
internal sealed record AnalyzerRun(
    ImmutableArray<Diagnostic> Reported,
    ImmutableArray<Diagnostic> Errors)
{
    /// The reported messages, in source order, so a case can assert the whole set rather than
    /// only that something fired.
    public List<string> Messages() => InOrder
        .Select(d => d.GetMessage(System.Globalization.CultureInfo.InvariantCulture))
        .ToList();

    /// The line each report landed on, 1 based, which is how a case pins WHICH expression was
    /// named rather than merely that one was.
    public List<int> Lines() => InOrder
        .Select(d => d.Location.GetLineSpan().StartLinePosition.Line + 1)
        .ToList();

    /// Source order, and for two reports that START together, the shorter span first. Nested
    /// calls share a start (`values.Where(...).Count()` begins at `values` whichever of the two
    /// is being reported), so the end is what separates them, and the shorter one is the inner
    /// call: evaluation order, which is the order someone fixing the body works in.
    private IEnumerable<Diagnostic> InOrder => Reported
        .OrderBy(d => d.Location.SourceSpan.Start)
        .ThenBy(d => d.Location.SourceSpan.End);
}
