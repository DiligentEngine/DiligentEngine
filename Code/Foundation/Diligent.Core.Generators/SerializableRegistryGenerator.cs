using System.Collections.Immutable;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Diligent.Core.Generators;

/// Emits the RegisterAll a [SerializableRegistry] class describes: every [Serialized] type this
/// project declares, registered by its stable id with a constructor to make one.
///
/// Scoped to the PROJECT, where the Beef scoped it to the namespace. Beef's comptime could
/// enumerate every type in the compilation, including a sibling project's, which the emitted code
/// could not name; a generator sees only this project's own syntax, which IS the set the Beef was
/// approximating.
[Generator(LanguageNames.CSharp)]
public sealed class SerializableRegistryGenerator : IIncrementalGenerator
{
    private const string RegistryAttribute =
        "Diligent.Core.Serialization.SerializableRegistryAttribute";
    private const string SerializedAttribute = "Diligent.Core.Serialization.SerializedAttribute";

    private const string Registry = "global::Diligent.Core.Serialization.SerializableRegistry";
    private const string Global = "global::Diligent.Core.Serialization.GlobalSerializableRegistry";

    private static readonly DiagnosticDescriptor RegistryMustBePartial = new DiagnosticDescriptor(
        "DLG0005",
        "A serializable registry must be partial",
        "'{0}' carries [SerializableRegistry] but is not declared partial, so there is no part "
            + "for the generated RegisterAll to go in",
        "Diligent.Serialization",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// A value type is the one unregisterable case worth saying out loud. Abstract, and a
    /// constructor nobody outside can reach, are both ordinary and deliberate: an abstract base
    /// of a stored family is never itself stored. A STRUCT carrying [Serialized] looks registered
    /// and is not, and a payload naming its id would be skipped as an unknown type.
    private static readonly DiagnosticDescriptor ValueTypeCannotBeRegistered =
        new DiagnosticDescriptor(
            "DLG0004",
            "A serialized value type cannot be registered by id",
            "'{0}' is a value type, so a registry cannot construct one to read into: it would "
                + "hand back a box, and the read would fill a copy nobody keeps. A payload naming "
                + "its id will be skipped as an unknown type.",
            "Diligent.Serialization",
            DiagnosticSeverity.Warning,
            isEnabledByDefault: true);

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        IncrementalValuesProvider<Registrable?> serialized = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                SerializedAttribute,
                static (node, _) => node is TypeDeclarationSyntax,
                static (ctx, _) => DescribeSerialized(ctx));

        IncrementalValuesProvider<RegistryHost?> hosts = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                RegistryAttribute,
                static (node, _) => node is ClassDeclarationSyntax,
                static (ctx, _) => DescribeHost(ctx));

        context.RegisterSourceOutput(
            hosts.Combine(serialized.Collect()),
            static (spc, pair) => Emit(spc, pair.Left, pair.Right));
    }

    private static Registrable? DescribeSerialized(GeneratorAttributeSyntaxContext context)
    {
        if (context.TargetSymbol is not INamedTypeSymbol type)
        {
            return null;
        }

        string display = type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);

        // A registry hands back the interface, so what it constructs has to BE a reference: a
        // struct would come back boxed, and a read through that box would fill a copy nobody
        // keeps.
        if (type.TypeKind != TypeKind.Class)
        {
            return new Registrable(display, false, true, type.Locations.FirstOrDefault());
        }

        if (type.IsAbstract)
        {
            return new Registrable(display, false, false, type.Locations.FirstOrDefault());
        }

        bool constructible = type.InstanceConstructors.Any(
            c => c.Parameters.Length == 0
                && c.DeclaredAccessibility != Accessibility.Private
                && c.DeclaredAccessibility != Accessibility.Protected);
        if (!constructible)
        {
            return new Registrable(display, false, false, type.Locations.FirstOrDefault());
        }

        return new Registrable(display, true, false, type.Locations.FirstOrDefault());
    }

    private static RegistryHost? DescribeHost(GeneratorAttributeSyntaxContext context)
    {
        if (context.TargetSymbol is not INamedTypeSymbol type)
        {
            return null;
        }

        bool partial = context.TargetNode is TypeDeclarationSyntax declaration
            && declaration.Modifiers.Any(m => m.ValueText == "partial");

        return new RegistryHost(
            type.ContainingNamespace.IsGlobalNamespace
                ? null
                : type.ContainingNamespace.ToDisplayString(),
            type.Name,
            type.IsStatic,
            type.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat),
            partial,
            type.Locations.FirstOrDefault());
    }

    private static void Emit(
        SourceProductionContext context,
        RegistryHost? host,
        ImmutableArray<Registrable?> serialized)
    {
        if (host is null)
        {
            return;
        }

        if (!host.IsPartial)
        {
            context.ReportDiagnostic(Diagnostic.Create(
                RegistryMustBePartial, host.Location, host.DisplayName));
            return;
        }

        foreach (Registrable? entry in serialized)
        {
            if (entry is { IsValueType: true })
            {
                context.ReportDiagnostic(Diagnostic.Create(
                    ValueTypeCannotBeRegistered, entry.Location, entry.DisplayName));
            }
        }

        StringBuilder text = new StringBuilder();
        _ = text.AppendLine("// <auto-generated/>");
        _ = text.AppendLine("#nullable enable");
        _ = text.AppendLine();

        int indent = 0;
        if (host.Namespace is not null)
        {
            _ = text.Append("namespace ").AppendLine(host.Namespace);
            _ = text.AppendLine("{");
            indent++;
        }

        Line(text, indent, $"{(host.IsStatic ? "static " : string.Empty)}partial class {host.Name}");
        Line(text, indent, "{");
        indent++;

        Line(text, indent, "/// Registers every serialized type this project declares.");
        Line(text, indent, "///");
        Line(text, indent, "/// Into the global registry unless another is given, which is how a");
        Line(text, indent, "/// caller runs two tables with different registrations in one");
        Line(text, indent, "/// process.");
        Line(text, indent, $"public static void RegisterAll({Registry}? registry = null)");
        Line(text, indent, "{");
        indent++;
        Line(text, indent, $"{Registry} target = registry ?? {Global}.Current;");

        foreach (Registrable? entry in serialized.OrderBy(e => e?.DisplayName, System.StringComparer.Ordinal))
        {
            if (entry is null || !entry.CanRegister)
            {
                continue;
            }

            Line(
                text,
                indent,
                $"target.Register({entry.DisplayName}.StableTypeId, static () => "
                    + $"new {entry.DisplayName}());");
        }

        indent--;
        Line(text, indent, "}");
        indent--;
        Line(text, indent, "}");

        if (host.Namespace is not null)
        {
            _ = text.AppendLine("}");
        }

        string file = (host.Namespace is null ? string.Empty : host.Namespace + ".") + host.Name;
        context.AddSource($"{file}.RegisterAll.g.cs", text.ToString());
    }

    private static void Line(StringBuilder text, int indent, string line) =>
        text.Append(' ', indent * 4).AppendLine(line);

    private sealed record Registrable(
        string DisplayName, bool CanRegister, bool IsValueType, Location? Location);

    private sealed record RegistryHost(
        string? Namespace,
        string Name,
        bool IsStatic,
        string DisplayName,
        bool IsPartial,
        Location? Location);
}
