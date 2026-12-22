using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;

namespace Diligent.Core.Generators;

/// Emits what reads and writes a behaviour's [BehaviorProperty] fields, registered with
/// BehaviorFields from a module initializer.
///
/// A private field is reached through an [UnsafeAccessor], so a game's class need not be partial
/// and the trimmer keeps the field; the class itself must be one the generated code can name. What
/// cannot be exposed is an error at the field, since a property that quietly is not one would show
/// only as a row missing from the inspector.
[Generator(LanguageNames.CSharp)]
public sealed class BehaviorPropertyGenerator : IIncrementalGenerator
{
    private const string AttributeName = "Diligent.Behavior.BehaviorPropertyAttribute";
    private const string BehaviorTypeName = "Diligent.Behavior.Behavior";
    private const string ReferencesName = "Diligent.Core.ReferencesAttribute";
    private const string CoreName = "Diligent.Core.";

    private const string Behavior = "global::Diligent.Behavior";

    private static readonly SymbolDisplayFormat Qualified =
        SymbolDisplayFormat.FullyQualifiedFormat.WithMiscellaneousOptions(
            SymbolDisplayMiscellaneousOptions.EscapeKeywordIdentifiers
            | SymbolDisplayMiscellaneousOptions.UseSpecialTypes
            | SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    private static readonly DiagnosticDescriptor UnsupportedType = new DiagnosticDescriptor(
        "DLG0010",
        "A behaviour property's type is not one a property holds",
        "'{0}' cannot be a behaviour property: {1}",
        "Diligent.Behavior",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor Unreachable = new DiagnosticDescriptor(
        "DLG0011",
        "A behaviour property's field cannot be reached",
        "'{0}' cannot be a behaviour property: {1}",
        "Diligent.Behavior",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor SameName = new DiagnosticDescriptor(
        "DLG0012",
        "Two behaviour properties of a class have one name",
        "'{0}' is the property '{1}', which '{2}' already is: name one of them in its attribute",
        "Diligent.Behavior",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        IncrementalValueProvider<ImmutableArray<IFieldSymbol>> fields = context.SyntaxProvider
            .ForAttributeWithMetadataName(AttributeName, static (_, _) => true,
                static (found, _) => (IFieldSymbol)found.TargetSymbol)
            .Collect();
        context.RegisterSourceOutput(fields.Combine(context.CompilationProvider),
            static (spc, found) => Emit(spc, found.Left, found.Right));
    }

    private static void Emit(SourceProductionContext context, ImmutableArray<IFieldSymbol> marked,
        Compilation compilation)
    {
        StringBuilder registrations = new StringBuilder();
        StringBuilder accessors = new StringBuilder();
        int count = 0;
        foreach (INamedTypeSymbol owner in marked.Select(field => field.ContainingType)
            .Distinct<INamedTypeSymbol>(SymbolEqualityComparer.Default)
            .OrderBy(type => type.ToDisplayString(), System.StringComparer.Ordinal))
        {
            string type = owner.ToDisplayString(Qualified);
            Dictionary<string, string> named = [];
            StringBuilder written = new StringBuilder();

            // In the order the class declares them, which is the order an inspector shows.
            foreach (IFieldSymbol field in owner.GetMembers().OfType<IFieldSymbol>())
            {
                AttributeData? attribute = AttributeOf(field, AttributeName);
                if (attribute == null)
                {
                    continue;
                }

                Location? at = field.Locations.FirstOrDefault();
                string why = WhyUnreachable(field, compilation);
                if (why.Length != 0)
                {
                    context.ReportDiagnostic(Diagnostic.Create(Unreachable, at, field.Name, why));
                    continue;
                }

                Form? form = FormOf(field, compilation, out why);
                if (form == null)
                {
                    context.ReportDiagnostic(Diagnostic.Create(UnsupportedType, at, field.Name, why));
                    continue;
                }

                string name = NameOf(field, attribute);
                if (named.TryGetValue(name, out string? taken))
                {
                    context.ReportDiagnostic(
                        Diagnostic.Create(SameName, at, field.Name, name, taken));
                    continue;
                }

                named.Add(name, field.Name);
                string replicated = attribute.NamedArguments.Any(a =>
                    (a.Key == "Replicated") && (a.Value.Value is true)) ? "true" : "false";
                string fieldType = field.Type.ToDisplayString(Qualified);
                string reach = $"static (owner) => ref Field{count}(owner)";
                string names = $"\"{field.Name}\", {Literal(name)}";
                string display = DisplayOf(field);
                _ = written.AppendLine(((form.Asset.Length != 0)
                    ? $"            new {Behavior}.BehaviorReferenceField<{type}, {form.Asset}>("
                        + $"{names}, {replicated}, {reach})"
                    : $"            new {Behavior}.BehaviorField<{type}, {fieldType}>("
                        + $"{names}, {Behavior}.BehaviorValueKind.{form.Kind}, {replicated}, {reach}, "
                        + $"static (value) => {form.Read}, static (value) => {form.Write})")
                    + ((display.Length != 0) ? $" {{ Display = {display} }}," : ","));

                _ = accessors.AppendLine();
                _ = accessors.AppendLine("    [global::System.Runtime.CompilerServices.UnsafeAccessor("
                    + "global::System.Runtime.CompilerServices.UnsafeAccessorKind.Field, "
                    + $"Name = \"{field.Name}\")]");
                _ = accessors.AppendLine(
                    $"    private static extern ref {fieldType} Field{count}({type} owner);");
                count++;
            }

            if (written.Length != 0)
            {
                _ = registrations.AppendLine(
                    $"        {Behavior}.BehaviorFields.Register(typeof({type}), [");
                _ = registrations.Append(written);
                _ = registrations.AppendLine("        ]);");
            }
        }

        if (count == 0)
        {
            return;
        }

        StringBuilder source = new StringBuilder();
        _ = source.AppendLine("// <auto-generated/>");
        _ = source.AppendLine("#nullable enable");
        _ = source.AppendLine("#pragma warning disable CA2255 // a project registers its behaviours' fields as it loads");
        _ = source.AppendLine();
        _ = source.AppendLine("namespace Diligent.Generated;");
        _ = source.AppendLine();
        _ = source.AppendLine("/// <summary>This project's behaviour properties, registered as it loads.</summary>");
        _ = source.AppendLine("internal static class BehaviorPropertyFields");
        _ = source.AppendLine("{");
        _ = source.AppendLine("    [global::System.Runtime.CompilerServices.ModuleInitializer]");
        _ = source.AppendLine("    internal static void Register()");
        _ = source.AppendLine("    {");
        _ = source.Append(registrations);
        _ = source.AppendLine("    }");
        _ = source.Append(accessors);
        _ = source.AppendLine("}");
        context.AddSource("BehaviorPropertyFields.g.cs", source.ToString());
    }

    /// Why generated code cannot read and write the field; empty when it can.
    private static string WhyUnreachable(IFieldSymbol field, Compilation compilation)
    {
        if (field.IsStatic || field.IsConst)
        {
            return "it belongs to the class, not to each behaviour";
        }

        if (field.IsReadOnly)
        {
            return "it is readonly, and the author's value is written to it";
        }

        INamedTypeSymbol owner = field.ContainingType;
        bool behavior = false;
        for (INamedTypeSymbol? at = owner; at != null; at = at.BaseType)
        {
            behavior = behavior || (at.ToDisplayString() == BehaviorTypeName);
        }

        if (!behavior)
        {
            return $"'{owner.Name}' is not a behaviour";
        }

        for (INamedTypeSymbol? at = owner; at != null; at = at.ContainingType)
        {
            if (at.IsGenericType)
            {
                return $"'{at.Name}' is generic";
            }

            if (at.IsFileLocal)
            {
                return $"'{at.Name}' is visible in its file alone";
            }
        }

        return compilation.IsSymbolAccessibleWithin(owner, compilation.Assembly)
            ? string.Empty
            : $"'{owner.Name}' is nested and private: make it internal";
    }

    /// How the field's type becomes a BehaviorValue and back; null, and why, for one that does not.
    private static Form? FormOf(IFieldSymbol field, Compilation compilation, out string outWhy)
    {
        outWhy = string.Empty;
        ITypeSymbol type = field.Type;
        switch (type.SpecialType)
        {
            case SpecialType.System_Boolean:
                return Simple("Bool", "AsBool()");

            case SpecialType.System_Int32:
                return new Form("Int", Value("FromInt(value)"), "unchecked((int)value.AsInt())");

            case SpecialType.System_Int64:
                return Simple("Int", "AsInt()");

            case SpecialType.System_Single:
                return Simple("Float", "AsFloat()");

            case SpecialType.System_String:
                return Simple("Text", "AsText()");

            default:
                break;
        }

        if (type.TypeKind == TypeKind.Enum)
        {
            if (!compilation.IsSymbolAccessibleWithin(type, compilation.Assembly))
            {
                outWhy = $"the enum '{type.Name}' is private: make it internal";
                return null;
            }

            return new Form("Int", Value("FromInt(unchecked((long)value))"),
                $"unchecked(({type.ToDisplayString(Qualified)})value.AsInt())");
        }

        if (type is INamedTypeSymbol { IsGenericType: true } generic
            && (generic.ConstructedFrom.ToDisplayString() == "Diligent.Resource.Ref<T>"))
        {
            ITypeSymbol asset = generic.TypeArguments[0];
            if (!compilation.IsSymbolAccessibleWithin(asset, compilation.Assembly))
            {
                outWhy = $"its asset type '{asset.Name}' is private: make it internal";
                return null;
            }

            return new Form("Asset", string.Empty, string.Empty, asset.ToDisplayString(Qualified));
        }

        switch (type.ToDisplayString())
        {
            case "Diligent.Core.Float3":
                return Simple("Float3", "AsFloat3()");

            case "Diligent.Core.Float4":
                return Simple("Float4", "AsFloat4()");

            case "Diligent.Core.Color":
                return new Form("Float4",
                    Value("FromFloat4(new global::Diligent.Core.Float4(value.R, value.G, value.B, value.A))"),
                    "new global::Diligent.Core.Color(value.AsFloat4().X, value.AsFloat4().Y, "
                        + "value.AsFloat4().Z, value.AsFloat4().W)");

            case "Diligent.Scenes.EntityHandle":
                return Simple("Entity", "AsEntity()");

            case "Diligent.Scenes.EntityRef":
                outWhy = "a behaviour holds another entity as an EntityHandle, which the engine "
                    + "finds from the saved id";
                return null;

            case "System.Guid":
                if (AttributeOf(field, ReferencesName) == null)
                {
                    outWhy = "a Guid says nothing of what it is the id of: make it a Ref<T>, or "
                        + "mark it [References]";
                    return null;
                }

                return Simple("Asset", "AsAsset()");

            default:
                outWhy = $"a '{type.ToDisplayString()}' is not a bool, an int, a long, a float, a "
                    + "string, an enum, a Float3, a Float4, a Color, an EntityHandle, a Ref<T> or a "
                    + "Guid marked [References]";
                return null;
        }
    }

    private static Form Simple(string kind, string write) =>
        new Form(kind, Value($"From{kind}(value)"), $"value.{write}");

    private static string Value(string make) => $"{Behavior}.BehaviorValue.{make}";

    /// The property's name: the attribute's, or the field's without its prefix, in lower case
    /// first.
    private static string NameOf(IFieldSymbol field, AttributeData attribute)
    {
        if ((attribute.ConstructorArguments.Length == 1)
            && (attribute.ConstructorArguments[0].Value is string { Length: > 0 } given))
        {
            return given;
        }

        string name = field.Name;
        if (name.StartsWith("m_", System.StringComparison.Ordinal) && (name.Length > 2))
        {
            name = name.Substring(2);
        }
        else if (name.StartsWith("_", System.StringComparison.Ordinal) && (name.Length > 1))
        {
            name = name.Substring(1);
        }

        return char.ToLowerInvariant(name[0]) + name.Substring(1);
    }

    /// The field's display, as its attributes say, as an expression making a BehaviorFieldDisplay;
    /// empty when they say nothing, so the field takes the plain one.
    private static string DisplayOf(IFieldSymbol field)
    {
        List<string> set = [];
        string description = TextOf(field, CoreName + "DescriptionAttribute");
        if (description.Length != 0)
        {
            set.Add($"Description = {Literal(description)}");
        }

        string assetType = AssetTypeOf(field);
        if (assetType.Length != 0)
        {
            set.Add($"AssetType = {Literal(assetType)}");
        }

        string displayName = TextOf(field, CoreName + "DisplayNameAttribute");
        if (displayName.Length != 0)
        {
            set.Add($"DisplayName = {Literal(displayName)}");
        }

        string visibleWhen = TextOf(field, CoreName + "VisibleWhenAttribute");
        if (visibleWhen.Length != 0)
        {
            set.Add($"VisibleWhen = {Literal(visibleWhen)}");
        }

        if (AttributeOf(field, CoreName + "HiddenAttribute") != null)
        {
            set.Add("Hidden = true");
        }

        if (AttributeOf(field, CoreName + "ReadOnlyAttribute") != null)
        {
            set.Add("ReadOnly = true");
        }

        AttributeData? range = AttributeOf(field, CoreName + "RangeAttribute");
        if (range != null)
        {
            set.Add("HasRange = true");
            set.Add($"Min = {FloatLiteral(range, 0)}");
            set.Add($"Max = {FloatLiteral(range, 1)}");
            set.Add($"Step = {FloatLiteral(range, 2)}");
        }

        if (field.Type.ToDisplayString() == CoreName + "Float4")
        {
            // Four floats are a colour only when the field says so.
            AttributeData? color = AttributeOf(field, CoreName + "AsColorAttribute");
            if (color == null)
            {
                set.Add("IsColor = false");
            }
            else if ((color.ConstructorArguments.Length == 1) && (color.ConstructorArguments[0].Value is false))
            {
                set.Add("ShowsAlpha = false");
            }
        }

        if (field.Type.TypeKind == TypeKind.Enum)
        {
            // By value, as the runtime lists an enum's names.
            List<(ulong Bits, string Name, long Value)> choices = [];
            foreach (IFieldSymbol member in field.Type.GetMembers().OfType<IFieldSymbol>())
            {
                if (!member.HasConstantValue || (member.ConstantValue == null))
                {
                    continue;
                }

                long value = (member.ConstantValue is ulong bits)
                    ? unchecked((long)bits)
                    : System.Convert.ToInt64(member.ConstantValue, System.Globalization.CultureInfo.InvariantCulture);
                choices.Add((unchecked((ulong)value), member.Name, value));
            }

            choices.Sort((a, b) => a.Bits.CompareTo(b.Bits));
            set.Add("ChoiceNames = [" + string.Join(", ", choices.Select(c => Literal(c.Name))) + "]");
            set.Add("ChoiceValues = [" + string.Join(", ",
                choices.Select(c => c.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) + "L")) + "]");
            if (field.Type.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == "System.FlagsAttribute"))
            {
                set.Add("ChoicesAreFlags = true");
            }
        }

        return (set.Count == 0)
            ? string.Empty
            : $"new {Behavior}.BehaviorFieldDisplay {{ {string.Join(", ", set)} }}";
    }

    /// The type the field refers to, as the runtime writes its full name: a Ref&lt;T&gt;'s T, or what
    /// a Guid's [References] names. Empty for any other.
    private static string AssetTypeOf(IFieldSymbol field)
    {
        if (field.Type is INamedTypeSymbol { IsGenericType: true } generic
            && (generic.ConstructedFrom.ToDisplayString() == "Diligent.Resource.Ref<T>"))
        {
            return RuntimeName(generic.TypeArguments[0]);
        }

        AttributeData? references = AttributeOf(field, ReferencesName);
        if ((references == null) || (references.ConstructorArguments.Length == 0))
        {
            return string.Empty;
        }

        object? target = references.ConstructorArguments[0].Value;
        return (target is ITypeSymbol type) ? RuntimeName(type) : (target as string) ?? string.Empty;
    }

    /// A type's full name as the runtime writes it (Type.FullName): a nested type after a '+'.
    private static string RuntimeName(ITypeSymbol type)
    {
        string name = type.MetadataName;
        for (INamedTypeSymbol? outer = type.ContainingType; outer != null; outer = outer.ContainingType)
        {
            name = outer.MetadataName + "+" + name;
            type = outer;
        }

        string space = type.ContainingNamespace?.IsGlobalNamespace == false
            ? type.ContainingNamespace.ToDisplayString()
            : string.Empty;
        return (space.Length != 0) ? space + "." + name : name;
    }

    /// The attribute's one text argument; empty when the field has no such attribute.
    private static string TextOf(IFieldSymbol field, string attributeName)
    {
        AttributeData? attribute = AttributeOf(field, attributeName);
        return ((attribute != null) && (attribute.ConstructorArguments.Length == 1)
            && (attribute.ConstructorArguments[0].Value is string text)) ? text : string.Empty;
    }

    /// The attribute's float argument at `index`, as source; 0 when it was left to its default.
    private static string FloatLiteral(AttributeData attribute, int index)
    {
        float value = (attribute.ConstructorArguments.Length > index)
            && (attribute.ConstructorArguments[index].Value is float given) ? given : 0.0f;
        return value.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + "f";
    }

    private static AttributeData? AttributeOf(IFieldSymbol field, string attributeName) =>
        field.GetAttributes().FirstOrDefault(a =>
            a.AttributeClass?.ToDisplayString() == attributeName);

    private static string Literal(string text) =>
        Microsoft.CodeAnalysis.CSharp.SymbolDisplay.FormatLiteral(text, quote: true);

    /// A field type's BehaviorValueKind and the expressions over `value` that convert it; `Asset`
    /// for a Ref&lt;T&gt; is its T, whose conversion is BehaviorReferenceField's.
    private sealed class Form
    {
        public Form(string kind, string read, string write, string asset = "")
        {
            Kind = kind;
            Read = read;
            Write = write;
            Asset = asset;
        }

        public string Kind { get; }

        public string Read { get; }

        public string Write { get; }

        public string Asset { get; }
    }
}
