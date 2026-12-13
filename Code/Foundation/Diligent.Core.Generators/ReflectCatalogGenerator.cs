using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Diligent.Core.Generators;

/// Emits the RegisterAll a [ReflectCatalog] class describes: a TypeDescriptor for every [Reflect]
/// type this project declares, with its base, its data members, its methods and its enum cases
/// written out as ordinary code.
///
/// THIS IS THE DESCRIPTOR GENERATOR the port's decision 19 and open question 6 both point at, in
/// its first stage. The player is NativeAOT, where the trimmer removes what no code names, so
/// Assembly.GetTypes answers with the survivors rather than with what was written. Anything built
/// on that is telling its caller a comfortable lie: the agent tools would report a type surface
/// that is not the real one, and the agent's code would fail against the real thing. Describing
/// the types at compile time removes the question, because generated code is code like any other
/// and the trimmer keeps what it names.
///
/// Stage one is NAMES AND TYPES, which is the whole of what the agent tools need. What it does not
/// yet emit is ACCESSORS, the get and set per member that would let ReferenceIds walk a
/// component's reference fields and ReferenceShape read an id by name without reflecting. Those
/// two are the rest of open question 6, and the thing that stage has to solve is write-back
/// through a boxed struct: a component is a value type, so an accessor taking `object` would set
/// a field on a copy. Adding them is additive to MemberDescriptor and changes nothing emitted
/// here.
///
/// Scoped to the PROJECT, as SerializableRegistryGenerator is and for the same reason: a
/// generator sees only its own project's syntax, so one catalog class per project collects that
/// project's types and a program's surface is the union of them.
[Generator(LanguageNames.CSharp)]
public sealed class ReflectCatalogGenerator : IIncrementalGenerator
{
    private const string CatalogAttribute = "Diligent.Core.Reflection.ReflectCatalogAttribute";
    private const string ReflectAttribute = "Diligent.Core.Reflection.ReflectAttribute";

    private const string Catalog = "global::Diligent.Core.Reflection.TypeCatalog";
    private const string Global = "global::Diligent.Core.Reflection.GlobalTypeCatalog";
    private const string Descriptor = "global::Diligent.Core.Reflection.TypeDescriptor";
    private const string Member = "global::Diligent.Core.Reflection.MemberDescriptor";
    private const string Method = "global::Diligent.Core.Reflection.MethodDescriptor";
    private const string EnumValue = "global::Diligent.Core.Reflection.EnumValueDescriptor";

    private static readonly DiagnosticDescriptor CatalogMustBePartial = new DiagnosticDescriptor(
        "DLG0006",
        "A reflect catalog must be partial",
        "'{0}' carries [ReflectCatalog] but is not declared partial, so there is no part for the "
            + "generated RegisterAll to go in",
        "Diligent.Reflection",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    /// A [Reflect] type in a project with no [ReflectCatalog] IS DESCRIBED NOWHERE, and this
    /// exists because that failed silently. The attribute is a marker this generator reads, and
    /// the generator emits into a catalog: with no catalog in the project there is nothing to
    /// emit into, so the attribute does nothing at all and no one finds out until a tool answers
    /// "no such type" about a type that is plainly written down.
    ///
    /// It was eight projects' worth when this was added, ten types among them the model, texture
    /// and audio import options and the GUI's three scene components: everything an agent would
    /// reach for first. A warning rather than an error, because it reports a mistake rather than
    /// an impossibility, and this tree turns its warnings into errors itself.
    private static readonly DiagnosticDescriptor ReflectedTypeHasNoCatalog =
        new DiagnosticDescriptor(
            "DLG0008",
            "A reflected type has no catalog to be described in",
            "'{0}' carries [Reflect] but this project declares no [ReflectCatalog] class, so "
                + "nothing describes it: add one, or drop the attribute",
            "Diligent.Reflection",
            DiagnosticSeverity.Warning,
            isEnabledByDefault: true);

    /// The display form the descriptions carry: the name an agent would WRITE.
    ///
    /// Keywords rather than framework names (`int`, not `Int32`), generic arguments spelled out,
    /// and nothing qualified, because a qualified name in a tool listing is noise. The compiler
    /// decides what a type is called in C#, which is better than a keyword table of this
    /// generator's own that would have to be kept in step with the language.
    private static readonly SymbolDisplayFormat MemberFormat = new SymbolDisplayFormat(
        globalNamespaceStyle: SymbolDisplayGlobalNamespaceStyle.Omitted,
        typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameOnly,
        genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters,
        miscellaneousOptions: SymbolDisplayMiscellaneousOptions.UseSpecialTypes);

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        IncrementalValuesProvider<Described?> reflected = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                ReflectAttribute,
                static (node, _) => node is TypeDeclarationSyntax or EnumDeclarationSyntax,
                static (ctx, _) => Describe(ctx));

        IncrementalValuesProvider<CatalogHost?> hosts = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                CatalogAttribute,
                static (node, _) => node is ClassDeclarationSyntax,
                static (ctx, _) => DescribeHost(ctx));

        context.RegisterSourceOutput(
            hosts.Combine(reflected.Collect()),
            static (spc, pair) => Emit(spc, pair.Left, pair.Right));

        // The output above runs ONCE PER CATALOG, so a project with reflected types and no
        // catalog runs it not at all, which is precisely the case nobody hears about. This one
        // collects both sides and runs once either way.
        IncrementalValuesProvider<Marked?> marked = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                ReflectAttribute,
                static (node, _) => node is TypeDeclarationSyntax or EnumDeclarationSyntax,
                static (ctx, _) => (ctx.TargetSymbol is INamedTypeSymbol type)
                    ? new Marked(type.Name, type.Locations.FirstOrDefault())
                    : null);

        context.RegisterSourceOutput(
            marked.Collect().Combine(hosts.Collect()),
            static (spc, pair) => ReportUncatalogued(spc, pair.Left, pair.Right));
    }

    // ---- Reading the declarations ------------------------------------------------------------

    private static Described? Describe(GeneratorAttributeSyntaxContext context)
    {
        if (context.TargetSymbol is not INamedTypeSymbol type)
        {
            return null;
        }

        string name = type.Name;
        string namespaceName = type.ContainingNamespace.IsGlobalNamespace
            ? string.Empty
            : type.ContainingNamespace.ToDisplayString();

        // Object and ValueType are left out: everything derives from one of them, so saying so
        // tells a reader nothing. An enum's base is its underlying type, which the cases already
        // say better.
        string? baseName = null;
        if ((type.BaseType != null) && (type.TypeKind != TypeKind.Enum)
            && (type.BaseType.SpecialType != SpecialType.System_Object)
            && (type.BaseType.SpecialType != SpecialType.System_ValueType))
        {
            baseName = type.BaseType.ToDisplayString(MemberFormat);
        }

        List<DescribedMember> members = [];
        List<DescribedMethod> methods = [];
        List<DescribedEnumValue> enumValues = [];

        foreach (ISymbol symbol in type.GetMembers())
        {
            if (symbol.DeclaredAccessibility != Accessibility.Public || symbol.IsImplicitlyDeclared)
            {
                continue;
            }

            switch (symbol)
            {
                case IFieldSymbol field when type.TypeKind == TypeKind.Enum:

                    // An enum's cases are fields underneath; they are reported as cases instead.
                    if (field.HasConstantValue)
                    {
                        enumValues.Add(new DescribedEnumValue(field.Name,
                            ToLong(field.ConstantValue)));
                    }

                    break;

                case IFieldSymbol field:
                    members.Add(new DescribedMember(field.Name,
                        field.Type.ToDisplayString(MemberFormat)));
                    break;

                case IPropertySymbol property when !property.IsIndexer:
                    members.Add(new DescribedMember(property.Name,
                        property.Type.ToDisplayString(MemberFormat)));
                    break;

                case IMethodSymbol method when IsDescribable(method):
                    methods.Add(new DescribedMethod(
                        method.Name,
                        method.ReturnsVoid
                            ? "void"
                            : method.ReturnType.ToDisplayString(MemberFormat),
                        [.. method.Parameters.Select(parameter => new DescribedMember(
                            parameter.Name, parameter.Type.ToDisplayString(MemberFormat)))]));
                    break;

                default:
                    break;
            }
        }

        return new Described(name, namespaceName, baseName, [.. members], [.. methods],
            [.. enumValues]);
    }

    /// Whether a method is one somebody WROTE and would call by that name.
    ///
    /// A property's getter and setter, an operator and a constructor are all methods underneath.
    /// The property itself is already described, so reporting get_Width beside Width is noise.
    private static bool IsDescribable(IMethodSymbol method) =>
        method.MethodKind == MethodKind.Ordinary && !method.IsImplicitlyDeclared;

    private static CatalogHost? DescribeHost(GeneratorAttributeSyntaxContext context)
    {
        if (context.TargetSymbol is not INamedTypeSymbol type)
        {
            return null;
        }

        bool isPartial = context.TargetNode is ClassDeclarationSyntax declaration
            && declaration.Modifiers.Any(modifier => modifier.ValueText == "partial");

        return new CatalogHost(
            type.ContainingNamespace.IsGlobalNamespace
                ? string.Empty
                : type.ContainingNamespace.ToDisplayString(),
            type.Name,
            type.IsStatic,
            isPartial,
            type.Locations.FirstOrDefault());
    }

    // ---- Emitting ---------------------------------------------------------------------------

    /// Reports every [Reflect] type in a project that declares no catalog at all.
    ///
    /// ONE CATALOG IS ENOUGH to silence this, and it is not this generator's business which
    /// types a project's catalog collects: the catalog collects the project's reflected types,
    /// all of them, so a project with a catalog cannot have an uncollected one.
    private static void ReportUncatalogued(SourceProductionContext context,
        ImmutableArray<Marked?> marked, ImmutableArray<CatalogHost?> hosts)
    {
        foreach (CatalogHost? host in hosts)
        {
            if (host != null)
            {
                return;
            }
        }

        foreach (Marked? type in marked)
        {
            if (type != null)
            {
                context.ReportDiagnostic(Diagnostic.Create(ReflectedTypeHasNoCatalog,
                    type.Location, type.Name));
            }
        }
    }

    private static void Emit(SourceProductionContext context, CatalogHost? host,
        ImmutableArray<Described?> described)
    {
        if (host == null)
        {
            return;
        }

        if (!host.IsPartial)
        {
            context.ReportDiagnostic(Diagnostic.Create(CatalogMustBePartial, host.Location,
                host.Name));
            return;
        }

        StringBuilder source = new StringBuilder();
        _ = source.AppendLine("// <auto-generated/>");
        _ = source.AppendLine("#nullable enable");
        _ = source.AppendLine();

        if (host.Namespace.Length != 0)
        {
            _ = source.AppendLine($"namespace {host.Namespace};");
            _ = source.AppendLine();
        }

        _ = source.AppendLine($"{(host.IsStatic ? "static " : "")}partial class {host.Name}");
        _ = source.AppendLine("{");
        _ = source.AppendLine("    /// <summary>Adds this project's reflected types to a catalog.</summary>");
        _ = source.AppendLine($"    public static void RegisterAll({Catalog}? catalog = null)");
        _ = source.AppendLine("    {");
        _ = source.AppendLine($"        {Catalog} target = catalog ?? {Global}.Current;");

        IEnumerable<Described> types = described
            .Where(entry => entry != null)
            .Select(entry => entry!)
            .OrderBy(entry => entry.Namespace, System.StringComparer.Ordinal)
            .ThenBy(entry => entry.Name, System.StringComparer.Ordinal);

        foreach (Described type in types)
        {
            _ = source.AppendLine();
            _ = source.AppendLine($"        target.Add(new {Descriptor}(");
            _ = source.AppendLine($"            {Quote(type.Name)},");
            _ = source.AppendLine($"            {Quote(type.Namespace)},");
            _ = source.AppendLine($"            {(type.BaseName == null ? "null" : Quote(type.BaseName))},");
            _ = source.AppendLine($"            {MembersOf(type.Members)},");
            _ = source.AppendLine($"            {MethodsOf(type.Methods)},");
            _ = source.AppendLine($"            {EnumValuesOf(type.EnumValues)}));");
        }

        _ = source.AppendLine("    }");
        _ = source.AppendLine("}");

        string fileName = (host.Namespace.Length == 0)
            ? $"{host.Name}.ReflectCatalog.g.cs"
            : $"{host.Namespace}.{host.Name}.ReflectCatalog.g.cs";
        context.AddSource(fileName, source.ToString());
    }

    private static string MembersOf(ImmutableArray<DescribedMember> members)
    {
        if (members.Length == 0)
        {
            return $"global::System.Array.Empty<{Member}>()";
        }

        IEnumerable<string> each = members.Select(member =>
            $"new {Member}({Quote(member.Name)}, {Quote(member.TypeName)})");
        return $"[{string.Join(", ", each)}]";
    }

    private static string MethodsOf(ImmutableArray<DescribedMethod> methods)
    {
        if (methods.Length == 0)
        {
            return $"global::System.Array.Empty<{Method}>()";
        }

        IEnumerable<string> each = methods.Select(method =>
            $"new {Method}({Quote(method.Name)}, {Quote(method.Returns)}, "
            + $"{MembersOf(method.Parameters)})");
        return $"[{string.Join(", ", each)}]";
    }

    private static string EnumValuesOf(ImmutableArray<DescribedEnumValue> values)
    {
        if (values.Length == 0)
        {
            return $"global::System.Array.Empty<{EnumValue}>()";
        }

        IEnumerable<string> each = values.Select(value =>
            $"new {EnumValue}({Quote(value.Name)}, "
            + $"{value.Value.ToString(CultureInfo.InvariantCulture)}L)");
        return $"[{string.Join(", ", each)}]";
    }

    /// A C# string literal. Verbatim would be shorter and would break on a quote; this escapes
    /// what has to be escaped and nothing else.
    private static string Quote(string text) =>
        "\"" + text
            .Replace("\\", "\\\\")
            .Replace("\"", "\\\"")
            .Replace("\r", "\\r")
            .Replace("\n", "\\n") + "\"";

    /// An enum case's value as a long, whatever its underlying type.
    ///
    /// A ulong case past long.MaxValue wraps rather than throwing: the descriptor's business is
    /// telling an agent which number to write, and an unsigned flags enum with the top bit set is
    /// a real thing that should still be described.
    private static long ToLong(object? value) =>
        value switch
        {
            sbyte number => number,
            byte number => number,
            short number => number,
            ushort number => number,
            int number => number,
            uint number => number,
            long number => number,
            ulong number => unchecked((long)number),
            _ => 0,
        };

    private sealed record DescribedMember(string Name, string TypeName);

    private sealed record DescribedMethod(string Name, string Returns,
        ImmutableArray<DescribedMember> Parameters);

    private sealed record DescribedEnumValue(string Name, long Value);

    private sealed record Described(string Name, string Namespace, string? BaseName,
        ImmutableArray<DescribedMember> Members, ImmutableArray<DescribedMethod> Methods,
        ImmutableArray<DescribedEnumValue> EnumValues);

    private sealed record CatalogHost(string Namespace, string Name, bool IsStatic,
        bool IsPartial, Location? Location);

    /// A [Reflect] type as the no-catalog check needs it: the name to report and where to point.
    /// Described carries neither, and does not want to: it is what the catalog is built from, and
    /// a location in it would be a field the emitter never reads.
    private sealed record Marked(string Name, Location? Location);
}
