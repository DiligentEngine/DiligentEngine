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
/// THE TABLE AND ITS PROPERTIES: the names, the CSS name, the type, the flags, the accessibility
/// name, the get and set thunks, the creator, the base chain, the GuiType override and what an
/// inspector reads of a member. That is everything the GUI module itself reads: FindCss is what the
/// style applier and the markup loader call.
///
/// AND THE VALUE DESCRIPTION, which is what a value is beyond its type: an enum's cases, a value
/// struct's [GuiProperty] fields, and a List's count, element and change thunks, each recursive
/// into what it holds to the same depth the Beef's comptime allowed. Nothing in the GUI module
/// reads these; GUI.Toolkit's inspector does, through PropertySource and ReflectedSource, and they
/// are emitted for it.
///
/// WHERE THE PORT'S THUNKS DIFFER FROM THE BEEF'S, and it is one difference throughout: the Beef
/// passed System.Variant and read a struct through a `void*` to a copy, so a field setter wrote
/// through the pointer. Here a value is `object?` and a struct arrives BOXED, so a field setter
/// unboxes, writes the field and boxes back into the same `ref object`, which is why
/// GuiFieldSetter takes one. A list of values coerces through GuiValue.TryCoerce where the Beef
/// called ConvertVariant. A string field needs no special case: the Beef's String was mutable and
/// had to be written in place, and C#'s is not.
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
    private const string ListAttribute = "Diligent.GUI.GuiListAttribute";
    private const string DisplayNameAttribute = "Diligent.Core.DisplayNameAttribute";
    private const string DescriptionAttribute = "Diligent.Core.DescriptionAttribute";
    private const string VisibleWhenAttribute = "Diligent.Core.VisibleWhenAttribute";
    private const string RangeAttribute = "Diligent.Core.RangeAttribute";

    private const string Gui = "global::Diligent.GUI";

    /// How deep a value description goes, which is the Beef's cMostDepth: a struct holding
    /// its own kind would otherwise unroll for ever.
    private const int MostDepth = 6;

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

        return new Property(
            property.Name,
            css,
            Full(property.Type),
            property.Type.IsReferenceType,
            property.Type.SpecialType == SpecialType.System_String,
            flags,
            access,
            writable,
            MarksOf(property),
            ReadValue(property.Type, property, 0));
    }

    /// What an inspector reads of a member, which is the same set on a property and on a value
    /// struct's field.
    private static MarkSet MarksOf(ISymbol member)
    {
        AttributeData? range = member.GetAttributes()
            .FirstOrDefault(a => Named(a, RangeAttribute));
        AttributeData? reference = member.GetAttributes()
            .FirstOrDefault(a => Named(a, ReferenceAttribute));

        return new MarkSet(
            Text(member, DisplayNameAttribute, 0),
            Text(member, DescriptionAttribute, 0),
            Text(member, VisibleWhenAttribute, 0),
            range != null,
            range != null && Argument(range, 0) is float min ? min : 0.0f,
            range != null && Argument(range, 1) is float max ? max : 0.0f,
            range != null && Argument(range, 2) is float step ? step : 0.0f,
            (reference != null) ? Argument(reference, 0) as string : null);
    }

    /// What a value of `type` is beyond its type, read off the member that holds it (for its
    /// [GuiList]): an enum's cases, a List's elements, a value struct's fields. Null for a type
    /// that is only itself, and null past the depth the Beef's comptime stopped at, which is what
    /// keeps a struct holding its own kind from unrolling for ever.
    private static ValueShape? ReadValue(ITypeSymbol type, ISymbol? holder, int depth)
    {
        if (depth > MostDepth)
        {
            return null;
        }

        if (type.TypeKind == TypeKind.Enum)
        {
            ImmutableArray<EnumCase>.Builder cases = ImmutableArray.CreateBuilder<EnumCase>();
            foreach (ISymbol member in type.GetMembers())
            {
                if (member is IFieldSymbol c && c.IsConst && c.HasConstantValue)
                {
                    cases.Add(new EnumCase(c.Name, Signed(c.ConstantValue)));
                }
            }

            return new ValueShape(Full(type), cases.ToImmutable(), [], null);
        }

        ITypeSymbol? element = ListElement(type);
        if (element != null)
        {
            return new ValueShape(Full(type), [], [], ReadList(element, holder, depth));
        }

        // A VALUE STRUCT, as the Beef's HasGuiFields read one: a field setter writes through the
        // box the struct arrives in, which is only the right shape for a value type.
        if (!type.IsValueType || (type.TypeKind == TypeKind.Enum) || IsPrimitive(type))
        {
            return null;
        }

        ImmutableArray<FieldShape> fields = ReadFields(type, depth);
        return (fields.Length == 0) ? null : new ValueShape(Full(type), [], fields, null);
    }

    /// A value struct's [GuiProperty] fields, in their declared order. Fields, as the Beef read
    /// them: a plain data struct in this engine exposes fields, which is why CA1051 is left off.
    private static ImmutableArray<FieldShape> ReadFields(ITypeSymbol type, int depth)
    {
        ImmutableArray<FieldShape>.Builder fields = ImmutableArray.CreateBuilder<FieldShape>();
        foreach (ISymbol member in type.GetMembers())
        {
            if (member is not IFieldSymbol field
                || field.IsStatic
                || field.IsConst
                || field.DeclaredAccessibility != Accessibility.Public)
            {
                continue;
            }

            AttributeData? marked = field.GetAttributes()
                .FirstOrDefault(a => Named(a, PropertyAttribute));
            if (marked == null)
            {
                continue;
            }

            fields.Add(new FieldShape(
                field.Name,
                Full(field.Type),
                field.Type.IsReferenceType,
                Ordinal(Argument(marked, 1)),
                MarksOf(field),
                ReadValue(field.Type, field, depth + 1)));
        }

        return fields.ToImmutable();
    }

    /// A List's elements: how many it takes and what an add may make, both off the [GuiList] on
    /// the member holding it, and the element's own description under it.
    private static ListShape ReadList(ITypeSymbol element, ISymbol? holder, int depth)
    {
        AttributeData? list = holder?.GetAttributes()
            .FirstOrDefault(a => Named(a, ListAttribute));

        int maxCount = (list != null) ? Ordinal(Argument(list, 0)) : 0;
        string names = ((list != null) ? Argument(list, 1) as string : null) ?? string.Empty;
        ImmutableArray<string>.Builder types = ImmutableArray.CreateBuilder<string>();
        foreach (string name in names.Split(','))
        {
            string trimmed = name.Trim();
            if (trimmed.Length != 0)
            {
                types.Add(trimmed);
            }
        }

        bool reflected = element.GetAttributes().Any(a => Named(a, ReflectAttribute));

        // A new element of a value type is its own default, which for a struct DECLARING a
        // parameterless constructor means its field initializers run: `new T()` and `default(T)`
        // are not the same value in C#, and the Beef drew the same line.
        bool madeByConstructor = !element.IsReferenceType
            && element.TypeKind != TypeKind.Enum
            && element is INamedTypeSymbol named
            && named.InstanceConstructors.Any(
                c => (c.Parameters.Length == 0) && !c.IsImplicitlyDeclared);

        return new ListShape(
            Full(element),
            maxCount,
            element.IsReferenceType,
            madeByConstructor,
            reflected,
            types.ToImmutable(),
            ReadValue(element, null, depth + 1));
    }

    /// Whether `type` is one of the built in numbers, characters or booleans, which carry no
    /// fields of their own.
    private static bool IsPrimitive(ITypeSymbol type) => type.SpecialType
        is SpecialType.System_Boolean
        or SpecialType.System_Char
        or SpecialType.System_SByte
        or SpecialType.System_Byte
        or SpecialType.System_Int16
        or SpecialType.System_UInt16
        or SpecialType.System_Int32
        or SpecialType.System_UInt32
        or SpecialType.System_Int64
        or SpecialType.System_UInt64
        or SpecialType.System_IntPtr
        or SpecialType.System_UIntPtr
        or SpecialType.System_Single
        or SpecialType.System_Double
        or SpecialType.System_Decimal;

    /// A List&lt;T&gt;'s T; null for any other type.
    private static ITypeSymbol? ListElement(ITypeSymbol type) =>
        (type is INamedTypeSymbol named)
            && (named.OriginalDefinition.ToDisplayString()
                == "System.Collections.Generic.List<T>")
            && (named.TypeArguments.Length == 1)
            ? named.TypeArguments[0]
            : null;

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

        text.Append("                    marks: ").Append(MarksText(property.Marks));
        if (property.Value == null)
        {
            text.AppendLine("),");
            return;
        }

        text.AppendLine(",");
        text.Append("                    value: ")
            .Append(ValueText(property.Value, "                    ")).AppendLine("),");
    }

    /// What an inspector reads of a member, or `default` where it carries none of it, which is
    /// what GuiMemberMarks is shaped for.
    private static string MarksText(MarkSet marks)
    {
        List<string> parts = new List<string>();
        if (marks.DisplayName.Length != 0)
        {
            parts.Add("displayName: " + Quote(marks.DisplayName));
        }

        if (marks.Description.Length != 0)
        {
            parts.Add("description: " + Quote(marks.Description));
        }

        if (marks.VisibleWhen.Length != 0)
        {
            parts.Add("visibleWhen: " + Quote(marks.VisibleWhen));
        }

        if (marks.HasRange)
        {
            parts.Add("hasRange: true");
            parts.Add("min: " + Literal(marks.Min));
            parts.Add("max: " + Literal(marks.Max));
            parts.Add("step: " + Literal(marks.Step));
        }

        if (marks.ReferenceType != null)
        {
            parts.Add("referenceType: typeof(" + marks.ReferenceType + ")");
        }

        return (parts.Count == 0)
            ? "default"
            : "new " + Gui + ".GuiMemberMarks(" + string.Join(", ", parts) + ")";
    }

    /// A GuiValueInfo expression for `shape`, laid out under `indent`.
    private static string ValueText(ValueShape shape, string indent)
    {
        string inner = indent + "    ";
        StringBuilder text = new StringBuilder();
        text.Append("new ").Append(Gui).Append(".GuiValueInfo(").AppendLine();
        text.Append(inner).Append("typeof(").Append(shape.TypeName).Append(')');

        if (shape.Cases.Length != 0)
        {
            text.AppendLine(",");
            text.Append(inner).AppendLine("cases:");
            text.Append(inner).AppendLine("[");
            for (int i = 0; i < shape.Cases.Length; i++)
            {
                EnumCase c = shape.Cases[i];
                text.Append(inner).Append("    new ").Append(Gui).Append(".GuiEnumCase(")
                    .Append(Quote(c.Name)).Append(", ")
                    .Append(c.Value.ToString(CultureInfo.InvariantCulture)).AppendLine("L),");
            }

            text.Append(inner).Append(']');
        }

        if (shape.Fields.Length != 0)
        {
            text.AppendLine(",");
            text.Append(inner).AppendLine("fields:");
            text.Append(inner).AppendLine("[");
            for (int i = 0; i < shape.Fields.Length; i++)
            {
                text.Append(FieldText(shape.Fields[i], shape.TypeName, inner + "    "))
                    .AppendLine(",");
            }

            text.Append(inner).Append(']');
        }

        if (shape.List != null)
        {
            text.AppendLine(",");
            text.Append(inner).Append("list: ").Append(ListText(shape.List, inner));
        }

        text.Append(')');
        return text.ToString();
    }

    /// One field of the value struct `owner`, read and written through the box it arrives in.
    private static string FieldText(FieldShape field, string owner, string indent)
    {
        string inner = indent + "    ";
        string cast = "((" + owner + ")data)";
        StringBuilder text = new StringBuilder();
        text.Append(indent).Append("new ").Append(Gui).AppendLine(".GuiFieldInfo(");
        text.Append(inner).Append(Quote(field.Name)).AppendLine(",");
        text.Append(inner).Append("typeof(").Append(field.TypeName).AppendLine("),");
        text.Append(inner).Append('(').Append(Gui).Append(".GuiPropertyFlags)")
            .Append(field.Flags.ToString(CultureInfo.InvariantCulture)).AppendLine(",");
        text.Append(inner).Append("static data => ").Append(cast).Append('.').Append(field.Name)
            .AppendLine(",");

        if (field.IsReference)
        {
            // An object the struct holds, such as a list, is changed in place and never replaced,
            // which is the null the Beef wrote here and what CanWrite reads.
            text.Append(inner).AppendLine("null,");
        }
        else
        {
            text.Append(inner).AppendLine("static (ref object data, object? value) =>");
            text.Append(inner).AppendLine("{");
            text.Append(inner).Append("    if (!").Append(Gui)
                .Append(".GuiValue.TryCoerce(value, typeof(").Append(field.TypeName)
                .AppendLine("), out object? coerced))");
            text.Append(inner).AppendLine("    {");
            text.Append(inner).AppendLine("        return false;");
            text.Append(inner).AppendLine("    }");
            text.AppendLine();
            text.Append(inner).Append("    ").Append(owner).Append(" copy = (").Append(owner)
                .AppendLine(")data;");
            text.Append(inner).Append("    copy.").Append(field.Name).Append(" = (")
                .Append(field.TypeName).AppendLine(")coerced!;");
            text.Append(inner).AppendLine("    data = copy;");
            text.Append(inner).AppendLine("    return true;");
            text.Append(inner).AppendLine("},");
        }

        text.Append(inner).Append("marks: ").Append(MarksText(field.Marks));
        if (field.Value != null)
        {
            text.AppendLine(",");
            text.Append(inner).Append("value: ").Append(ValueText(field.Value, inner));
        }

        text.Append(')');
        return text.ToString();
    }

    /// A List's thunks: its count, an element read and written, one made at an index, one removed
    /// and one moved, each through the boxed list the table hands them.
    private static string ListText(ListShape list, string indent)
    {
        string inner = indent + "    ";
        string listType = "global::System.Collections.Generic.List<" + list.ElementTypeName + ">";
        string cast = "((" + listType + ")list)";
        StringBuilder text = new StringBuilder();
        text.Append("new ").Append(Gui).AppendLine(".GuiListInfo(");
        text.Append(inner).Append("typeof(").Append(list.ElementTypeName).AppendLine("),");
        text.Append(inner).Append(list.MaxCount.ToString(CultureInfo.InvariantCulture))
            .AppendLine(",");
        text.Append(inner).Append("static list => ").Append(cast).AppendLine(".Count,");
        text.Append(inner).Append("static (list, index) => ").Append(cast).AppendLine("[index],");
        text.Append(inner).Append("static (list, index) => ").Append(cast)
            .AppendLine(".RemoveAt(index),");
        text.Append(inner).AppendLine("static (list, from, to) =>");
        text.Append(inner).AppendLine("{");
        text.Append(inner).Append("    ").Append(listType).Append(" moved = ").Append(cast)
            .AppendLine(";");
        text.Append(inner).Append("    ").Append(list.ElementTypeName)
            .AppendLine(" element = moved[from];");
        text.Append(inner).AppendLine("    moved.RemoveAt(from);");
        text.Append(inner).AppendLine("    moved.Insert(to, element);");
        text.Append(inner).Append('}');

        if (list.ElementIsReference)
        {
            // Objects of their own: read by reference and never replaced, so one an add made is
            // put in by type, and one removed is simply let go of, where the Beef released it.
            text.AppendLine(",");
            text.Append(inner).AppendLine("insertObject: static (list, index, made) =>");
            text.Append(inner).AppendLine("{");
            text.Append(inner).Append("    if (made is not ").Append(list.ElementTypeName)
                .AppendLine(" typed)");
            text.Append(inner).AppendLine("    {");
            text.Append(inner).AppendLine("        return false;");
            text.Append(inner).AppendLine("    }");
            text.AppendLine();
            text.Append(inner).Append("    ").Append(cast).AppendLine(".Insert(index, typed);");
            text.Append(inner).AppendLine("    return true;");
            text.Append(inner).Append('}');
        }
        else
        {
            text.AppendLine(",");
            text.Append(inner).AppendLine("setAt: static (list, index, value) =>");
            text.Append(inner).AppendLine("{");
            text.Append(inner).Append("    if (!").Append(Gui)
                .Append(".GuiValue.TryCoerce(value, typeof(").Append(list.ElementTypeName)
                .AppendLine("), out object? coerced))");
            text.Append(inner).AppendLine("    {");
            text.Append(inner).AppendLine("        return false;");
            text.Append(inner).AppendLine("    }");
            text.AppendLine();
            text.Append(inner).Append("    ").Append(cast).Append("[index] = (")
                .Append(list.ElementTypeName).AppendLine(")coerced!;");
            text.Append(inner).AppendLine("    return true;");
            text.Append(inner).AppendLine("},");
            text.Append(inner).AppendLine("insert: static (list, index) =>");
            text.Append(inner).AppendLine("{");
            text.Append(inner).Append("    ").Append(cast).Append(".Insert(index, ")
                .Append(list.MadeByConstructor
                    ? "new " + list.ElementTypeName + "()"
                    : "default(" + list.ElementTypeName + ")")
                .AppendLine(");");
            text.Append(inner).AppendLine("    return true;");
            text.Append(inner).Append('}');
        }

        if (list.Element != null)
        {
            text.AppendLine(",");
            text.Append(inner).Append("element: ").Append(ValueText(list.Element, inner));
        }

        if (list.ElementIsReflected)
        {
            text.AppendLine(",");
            text.Append(inner).Append("elementTable: static () => ").Append(list.ElementTypeName)
                .Append(".StaticGuiType");
        }

        if (list.Types.Length != 0)
        {
            text.AppendLine(",");
            text.Append(inner).AppendLine("types:");
            text.Append(inner).AppendLine("[");
            for (int i = 0; i < list.Types.Length; i++)
            {
                text.Append(inner).Append("    static () => ").Append(list.Types[i])
                    .AppendLine(".StaticGuiType,");
            }

            text.Append(inner).Append(']');
        }

        text.Append(')');
        return text.ToString();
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

    /// An enum case's constant as a number, whatever its underlying type.
    private static long Signed(object? value) => value switch
    {
        byte b => b,
        sbyte sb => sb,
        short s => s,
        ushort us => us,
        int i => i,
        uint u => u,
        long l => l,
        ulong ul => (long)ul,
        _ => 0L,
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
        MarkSet Marks,
        ValueShape? Value);

    private sealed record MarkSet(
        string DisplayName,
        string Description,
        string VisibleWhen,
        bool HasRange,
        float Min,
        float Max,
        float Step,
        string? ReferenceType);

    /// What a value is beyond its type: exactly one of the three is filled.
    private sealed record ValueShape(
        string TypeName,
        ImmutableArray<EnumCase> Cases,
        ImmutableArray<FieldShape> Fields,
        ListShape? List);

    private sealed record EnumCase(string Name, long Value);

    private sealed record FieldShape(
        string Name,
        string TypeName,
        bool IsReference,
        int Flags,
        MarkSet Marks,
        ValueShape? Value);

    private sealed record ListShape(
        string ElementTypeName,
        int MaxCount,
        bool ElementIsReference,
        bool MadeByConstructor,
        bool ElementIsReflected,
        ImmutableArray<string> Types,
        ValueShape? Element);
}
