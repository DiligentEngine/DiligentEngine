using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using Diligent.Core.Serialization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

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
