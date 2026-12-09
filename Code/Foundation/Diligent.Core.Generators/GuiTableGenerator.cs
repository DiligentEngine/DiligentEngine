using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Diligent.Core.Generators;

/// Emits a [GuiReflect] type's GUI table: the StaticGuiType a sheet, a markup attribute, a
/// binding, a tween and accessibility all read a property through, with a get and a set thunk per
/// [GuiProperty] property, chained to the nearest reflected base's table.
///
/// THIS IS WHAT THE BEEF'S COMPTIME DID. [GuiReflect] there was an IComptimeTypeApply attribute:
/// it ran in the compiler, read the type's own declaration and emitted the table from it, so a
/// property written down once served every reader and the two could not drift. C# has no
/// comptime, so the job comes here, beside ReflectCatalogGenerator, and for the same reason that
/// one gives: the player is NativeAOT, the trimmer removes what no code names, and generated code
/// is code like any other, so the trimmer keeps what it names where runtime reflection would be
/// answering about the survivors.
///
/// Scoped to the PROJECT, as every generator here is: it sees only its own project's syntax, so
/// each project declaring [GuiReflect] types gets its own tables. A type's chain to the nearest
/// reflected base still crosses assemblies, that base's StaticGuiType being a public static.
///
/// STAGE ONE IS THE TABLE AND ITS PROPERTIES: the names, the CSS name, the type, the flags, the
/// accessibility name, the get and set thunks, the creator, the base chain, the GuiType override
/// and what an inspector reads of a member. That is everything the GUI module itself reads, which
/// was checked rather than assumed: FindCss is what the style applier and the markup loader call,
/// and nothing in the module touches Cases, Fields or ListInfo.
/// WHAT IT DOES NOT YET EMIT is the VALUE DESCRIPTION, which is an enum's cases, a value struct's
/// fields, and a list's count, element and change thunks. Those three are read only by
/// GUI.Toolkit's PropertySource and ReflectedSource, the inspector's two sources, and that module
/// is not ported yet; they are additive to GuiValueInfo and change nothing emitted here.
///
/// ONE THING THE BEEF DID NOT NEED: a [GuiReflect] type must be PARTIAL. The Beef's comptime
/// injected a body into the type itself; a Roslyn generator adds a partial declaration beside it,
/// so a type that is not partial has nowhere for its table to go, and DLG0007 says so.
///
/// A reflected type is a TOP LEVEL, NON GENERIC class, which the partial declaration this emits
/// at namespace scope takes for granted. Every one of the twenty five in the Beef's GUI and
/// Toolkit is one, so there is no machinery here for the other cases; a nested or generic one
/// would fail to compile rather than be quietly skipped, which is the right way round for a case
/// the sources do not contain.
[Generator(LanguageNames.CSharp)]
public sealed class GuiTableGenerator : IIncrementalGenerator
{
    private const string ReflectAttribute = "Diligent.GUI.GuiReflectAttribute";
    private const string PropertyAttribute = "Diligent.GUI.GuiPropertyAttribute";
    private const string ReferenceAttribute = "Diligent.GUI.GuiReferenceAttribute";
    private const string DisplayNameAttribute = "Diligent.Core.DisplayNameAttribute";
    private const string DescriptionAttribute = "Diligent.Core.DescriptionAttribute";
    private const string VisibleWhenAttribute = "Diligent.Core.VisibleWhenAttribute";
    private const string RangeAttribute = "Diligent.Core.RangeAttribute";

    private const string Gui = "global::Diligent.GUI";

    private static readonly DiagnosticDescriptor NotPartial = new DiagnosticDescriptor(
        "DLG0007",
        "A [GuiReflect] type must be partial",
        "'{0}' carries [GuiReflect], so its GUI table is generated beside it; declare it partial",
        "Diligent.GUI",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        IncrementalValuesProvider<Candidate?> candidates = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                ReflectAttribute,
                static (node, _) => node is ClassDeclarationSyntax,
                static (ctx, _) => Describe(ctx))
            .Where(static c => c != null);

        context.RegisterSourceOutput(candidates, static (ctx, candidate) => Emit(ctx, candidate!));
    }

    private static Candidate? Describe(GeneratorAttributeSyntaxContext ctx)
    {
        if (ctx.TargetSymbol is not INamedTypeSymbol type)
        {
            return null;
        }

        bool partial = ctx.TargetNode is ClassDeclarationSyntax declaration
            && declaration.Modifiers.Any(m => m.ValueText == "partial");

        AttributeData reflect = ctx.Attributes[0];
        bool creator = Argument(reflect, 0) is bool flag && flag;
        string tag = Argument(reflect, 1) as string ?? string.Empty;
        if (tag.Length == 0)
        {
            tag = type.Name;
        }

        // The nearest base that is reflected too: its table is this one's base, and its
        // StaticGuiType is hidden by this one's.
        string? baseTable = null;
        for (INamedTypeSymbol? walk = type.BaseType; walk != null; walk = walk.BaseType)
        {
            if (walk.GetAttributes().Any(a => Named(a, ReflectAttribute)))
            {
                baseTable = Full(walk) + ".StaticGuiType";
                break;
            }
        }

        // An ancestor declaring GuiType means an instance is expected to answer for its own most
        // derived type, so this one overrides it. Node declares that virtual by hand.
        bool overridesGuiType = false;
        for (INamedTypeSymbol? walk = type.BaseType; walk != null; walk = walk.BaseType)
        {
            if (walk.GetMembers("GuiType").Any(m => m is IPropertySymbol))
            {
                overridesGuiType = true;
                break;
            }
        }

        ImmutableArray<Property>.Builder properties = ImmutableArray.CreateBuilder<Property>();
        foreach (ISymbol member in type.GetMembers())
        {
            if (member is not IPropertySymbol property
                || property.IsStatic
                || property.IsIndexer
                || property.DeclaredAccessibility != Accessibility.Public)
            {
                continue;
            }

            AttributeData? marked = property.GetAttributes()
                .FirstOrDefault(a => Named(a, PropertyAttribute));
            if (marked == null)
            {
                continue;
            }

            properties.Add(Read(property, marked));
        }

        return new Candidate(
            Full(type),
            type.Name,
            type.ContainingNamespace.IsGlobalNamespace
                ? null
                : type.ContainingNamespace.ToDisplayString(),
            tag,
            baseTable,
            overridesGuiType,
            creator,
            Text(type, DisplayNameAttribute, 0),
            partial,
            properties.ToImmutable(),
            type.Locations.FirstOrDefault() ?? Location.None);
    }

    private static Property Read(IPropertySymbol property, AttributeData marked)
    {
        string css = Argument(marked, 0) as string ?? string.Empty;
        int flags = Ordinal(Argument(marked, 1));
        string access = Argument(marked, 2) as string ?? string.Empty;

        bool writable = property.SetMethod != null
            && property.SetMethod.DeclaredAccessibility == Accessibility.Public;

        AttributeData? range = property.GetAttributes()
            .FirstOrDefault(a => Named(a, RangeAttribute));
        AttributeData? reference = property.GetAttributes()
            .FirstOrDefault(a => Named(a, ReferenceAttribute));

        return new Property(
            property.Name,
            css,
            Full(property.Type),
            property.Type.IsReferenceType,
            property.Type.SpecialType == SpecialType.System_String,
            flags,
            access,
            writable,
            Text(property, DisplayNameAttribute, 0),
            Text(property, DescriptionAttribute, 0),
            Text(property, VisibleWhenAttribute, 0),
            range != null,
            range != null && Argument(range, 0) is float min ? min : 0.0f,
            range != null && Argument(range, 1) is float max ? max : 0.0f,
            range != null && Argument(range, 2) is float step ? step : 0.0f,
            (reference != null) ? Argument(reference, 0) as string : null);
    }

    private static void Emit(SourceProductionContext ctx, Candidate candidate)
    {
        if (!candidate.Partial)
        {
            ctx.ReportDiagnostic(
                Diagnostic.Create(NotPartial, candidate.Where, candidate.FullName));
            return;
        }

        StringBuilder text = new StringBuilder();
        text.AppendLine("// <auto-generated/>");
        text.AppendLine("#nullable enable");
        text.AppendLine();
        if (candidate.Namespace != null)
        {
            text.Append("namespace ").Append(candidate.Namespace).AppendLine(";");
            text.AppendLine();
        }

        text.Append("partial class ").AppendLine(candidate.Name);
        text.AppendLine("{");
        text.Append("    private static ").Append(Gui).AppendLine(".GuiTypeInfo? s_guiType;");
        text.AppendLine();
        text.AppendLine("    /// This type's GUI table: its own reflected properties, then its base's.");
        text.Append("    public static ").Append(candidate.BaseTable != null ? "new " : "")
            .Append(Gui).AppendLine(".GuiTypeInfo StaticGuiType => s_guiType ??= BuildGuiType();");

        if (candidate.OverridesGuiType)
        {
            text.AppendLine();
            text.Append("    public override ").Append(Gui)
                .AppendLine(".GuiTypeInfo GuiType => StaticGuiType;");
        }

        text.AppendLine();
        text.Append("    private static ").Append(Gui).AppendLine(".GuiTypeInfo BuildGuiType() =>");
        text.Append("        new ").Append(Gui).AppendLine(".GuiTypeInfo(");
        text.Append("            typeof(").Append(candidate.FullName).AppendLine("),");
        text.Append("            ").Append(Quote(candidate.Tag)).AppendLine(",");
        text.Append("            ").Append(candidate.BaseTable ?? "null").AppendLine(",");

        if (candidate.Properties.Length == 0)
        {
            text.AppendLine("            properties: [],");
        }
        else
        {
            text.AppendLine("            properties:");
            text.AppendLine("            [");
            for (int i = 0; i < candidate.Properties.Length; i++)
            {
                EmitProperty(text, candidate, candidate.Properties[i]);
            }

            text.AppendLine("            ],");
        }

        text.Append("            create: ")
            .Append(candidate.Creator ? "() => new " + candidate.FullName + "()" : "null")
            .AppendLine(",");
        text.Append("            displayName: ").Append(Quote(candidate.DisplayName)).AppendLine(");");
        text.AppendLine("}");

        // Line feeds, not the host's newline. Every project here is built Deterministic, and a
        // generator whose output differs between a Windows build and a Linux one is not.
        text.Replace("\r\n", "\n");

        ctx.AddSource(candidate.FullName.Replace("global::", "") + ".GuiTable.g.cs",
            text.ToString());
    }

    private static void EmitProperty(StringBuilder text, Candidate candidate, Property property)
    {
        string cast = "((" + candidate.FullName + ")target)";

        text.Append("                new ").Append(Gui).AppendLine(".GuiPropertyInfo(");
        text.Append("                    ").Append(Quote(property.Name)).AppendLine(",");
        text.Append("                    ").Append(Quote(property.Css)).AppendLine(",");
        text.Append("                    typeof(").Append(property.TypeName).AppendLine("),");
        text.Append("                    (").Append(Gui).Append(".GuiPropertyFlags)")
            .Append(property.Flags.ToString(CultureInfo.InvariantCulture)).AppendLine(",");
        text.Append("                    ").Append(Quote(property.Access)).AppendLine(",");
        text.Append("                    static target => ").Append(cast).Append('.')
            .Append(property.Name).AppendLine(",");

        if (!property.Writable)
        {
            // The Beef wrote null for a property declaring no set, and CanWrite reads it.
            text.AppendLine("                    null,");
        }
        else if (property.IsReference && !property.IsString)
        {
            // An object is assigned as it is, never converted: the Beef checked the variant's
            // type was a subtype and assigned, and `is` is that check.
            text.AppendLine("                    static (target, value) =>");
            text.AppendLine("                    {");
            text.Append("                        if (value is not ").Append(property.TypeName)
                .AppendLine(" typed)");
            text.AppendLine("                        {");
            text.AppendLine("                            return false;");
            text.AppendLine("                        }");
            text.AppendLine();
            text.Append("                        ").Append(cast).Append('.').Append(property.Name)
                .AppendLine(" = typed;");
            text.AppendLine("                        return true;");
            text.AppendLine("                    },");
        }
        else
        {
            // A value, or text: through the coercion, so a sheet's "0.4" sets a float and
            // anything at all sets a string.
            text.AppendLine("                    static (target, value) =>");
            text.AppendLine("                    {");
            text.Append("                        if (!").Append(Gui)
                .Append(".GuiValue.TryCoerce(value, typeof(").Append(property.TypeName)
                .AppendLine("), out object? coerced))");
            text.AppendLine("                        {");
            text.AppendLine("                            return false;");
            text.AppendLine("                        }");
            text.AppendLine();
            text.Append("                        ").Append(cast).Append('.').Append(property.Name)
                .Append(" = (").Append(property.TypeName).AppendLine(")coerced!;");
            text.AppendLine("                        return true;");
            text.AppendLine("                    },");
        }

        text.Append("                    marks: ").Append(Marks(property)).AppendLine("),");
    }

    /// What an inspector reads of the property, or `default` where it carries none of it, which is
    /// what GuiMemberMarks is shaped for.
    private static string Marks(Property property)
    {
        List<string> parts = new List<string>();
        if (property.DisplayName.Length != 0)
        {
            parts.Add("displayName: " + Quote(property.DisplayName));
        }

        if (property.Description.Length != 0)
        {
            parts.Add("description: " + Quote(property.Description));
        }

        if (property.VisibleWhen.Length != 0)
        {
            parts.Add("visibleWhen: " + Quote(property.VisibleWhen));
        }

        if (property.HasRange)
        {
            parts.Add("hasRange: true");
            parts.Add("min: " + Literal(property.Min));
            parts.Add("max: " + Literal(property.Max));
            parts.Add("step: " + Literal(property.Step));
        }

        if (property.ReferenceType != null)
        {
            parts.Add("referenceType: typeof(" + property.ReferenceType + ")");
        }

        return (parts.Count == 0)
            ? "default"
            : "new " + Gui + ".GuiMemberMarks(" + string.Join(", ", parts) + ")";
    }

    private static string Literal(float value) =>
        value.ToString("R", CultureInfo.InvariantCulture) + "f";

    private static string Quote(string value) =>
        "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

    private static bool Named(AttributeData attribute, string metadataName) =>
        attribute.AttributeClass?.ToDisplayString() == metadataName;

    /// An enum argument's value as a number. It arrives boxed as the enum's UNDERLYING type, so a
    /// GuiPropertyFlags written `: byte` hands back a byte; a test for one particular integer type
    /// reads every flag as none, quietly, which is how this was found.
    private static int Ordinal(object? value) => value switch
    {
        byte b => b,
        sbyte sb => sb,
        short s => s,
        ushort us => us,
        int i => i,
        uint u => (int)u,
        long l => (int)l,
        ulong ul => (int)ul,
        _ => 0,
    };

    private static object? Argument(AttributeData attribute, int index) =>
        (index < attribute.ConstructorArguments.Length)
            ? attribute.ConstructorArguments[index].Value
            : null;

    private static string Text(ISymbol symbol, string metadataName, int index)
    {
        AttributeData? found = symbol.GetAttributes()
            .FirstOrDefault(a => Named(a, metadataName));
        return (found != null) ? Argument(found, index) as string ?? string.Empty : string.Empty;
    }

    private static string Full(ITypeSymbol type) =>
        type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);

    private sealed record Candidate(
        string FullName,
        string Name,
        string? Namespace,
        string Tag,
        string? BaseTable,
        bool OverridesGuiType,
        bool Creator,
        string DisplayName,
        bool Partial,
        ImmutableArray<Property> Properties,
        Location Where);

    private sealed record Property(
        string Name,
        string Css,
        string TypeName,
        bool IsReference,
        bool IsString,
        int Flags,
        string Access,
        bool Writable,
        string DisplayName,
        string Description,
        string VisibleWhen,
        bool HasRange,
        float Min,
        float Max,
        float Step,
        string? ReferenceType);
}
