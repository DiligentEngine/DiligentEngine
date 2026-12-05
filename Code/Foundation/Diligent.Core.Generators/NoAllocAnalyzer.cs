using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Diligent.Core.Generators;

/// Holds a [NoAlloc] body to its claim by reading it.
///
/// Raptor pins its allocator discipline with a text scan and an allowlist, because in C++ the
/// ambient default has a NAME to grep for. In C# it does not: `new` of a struct costs nothing,
/// `new` of a class costs a block, and the allocations that actually hurt are the ones with no
/// syntax of their own, a box, a closure, an interpolated string, a LINQ enumerator. So the rule
/// is an attribute and the check reads operations, and the suppression is a pragma AT the
/// expression rather than a path in a list: the analyzer knows which expression allocates and
/// why, which a scan of file text never could, so there is nothing for a list to add.
///
/// What it sees is the body's own allocations. It deliberately does NOT follow calls: reporting a
/// call into unmarked code would report most of the framework, and a warning that fires
/// everywhere is a warning nobody reads. Marking the callee is how the guarantee extends.
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class NoAllocAnalyzer : DiagnosticAnalyzer
{
    private const string NoAllocAttribute = "Diligent.Core.NoAllocAttribute";
    private const string MayAllocAttribute = "Diligent.Core.MayAllocAttribute";

    /// One id, with the cause in the message. A separate id per cause would read better in a
    /// list and worse at the keyboard: a `#pragma warning disable DLG1001` on the line is how a
    /// conscious allocation is accepted, and that wants one name to remember.
    private static readonly DiagnosticDescriptor Allocates = new DiagnosticDescriptor(
        "DLG1001",
        "A no-alloc body allocates",
        "'{0}' is marked [NoAlloc] but {1}. Use the allocation-free form, hoist it out of the "
            + "body, or accept it with a pragma that says why.",
        "Diligent.Performance",
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(Allocates);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(
            GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(static start =>
        {
            INamedTypeSymbol? marker = start.Compilation.GetTypeByMetadataName(NoAllocAttribute);
            if (marker is null)
            {
                return;
            }

            INamedTypeSymbol? exemption =
                start.Compilation.GetTypeByMetadataName(MayAllocAttribute);
            start.RegisterOperationBlockAction(block => Check(block, marker, exemption));
        });
    }

    private static void Check(
        OperationBlockAnalysisContext context,
        INamedTypeSymbol marker,
        INamedTypeSymbol? exemption)
    {
        if (context.OwningSymbol is not IMethodSymbol method
            || !IsMarked(method, marker)
            || IsExempt(method, exemption))
        {
            return;
        }

        string name = method.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat);

        // The state machine is allocated before the body runs a line, so the method itself is
        // what is reported rather than anything inside it.
        if (method.IsAsync)
        {
            Report(context, method.Locations.FirstOrDefault(), name,
                "it is async, and the state machine that drives it is a heap object");
            return;
        }

        foreach (IOperation block in context.OperationBlocks)
        {
            // An attribute's own arguments are one of these blocks, and the attribute object is
            // built by the runtime when something asks for it, not by this body. [NoAlloc] would
            // otherwise report ITSELF on every marked member.
            if (block.Kind == OperationKind.Attribute)
            {
                continue;
            }

            foreach (IOperation operation in Descendants(block))
            {
                // What a throw builds is not what this rule is about: the method has already
                // failed, the engine's error channel is Result rather than an exception anyway,
                // and a validation message that costs a string on the way to crashing is the
                // cheapest part of what is happening.
                if (IsThrown(operation))
                {
                    continue;
                }

                string? cause = CauseOf(operation);
                if (cause is not null)
                {
                    Report(context, operation.Syntax.GetLocation(), name, cause);
                }
            }
        }
    }

    private static void Report(
        OperationBlockAnalysisContext context, Location? location, string name, string cause)
    {
        if (location is not null)
        {
            context.ReportDiagnostic(Diagnostic.Create(Allocates, location, name, cause));
        }
    }

    /// The attribute on the member, or on the type that declares it.
    private static bool IsMarked(IMethodSymbol method, INamedTypeSymbol marker)
    {
        if (HasMarker(method, marker))
        {
            return true;
        }

        // A property's accessor carries the attribute the property does.
        if (method.AssociatedSymbol is not null && HasMarker(method.AssociatedSymbol, marker))
        {
            return true;
        }

        return method.ContainingType is not null && HasMarker(method.ContainingType, marker);
    }

    /// Whether the member, or the property it accessors, is allowed to allocate.
    private static bool IsExempt(IMethodSymbol method, INamedTypeSymbol? exemption)
    {
        if (exemption is null)
        {
            return false;
        }

        return HasMarker(method, exemption)
            || (method.AssociatedSymbol is not null
                && HasMarker(method.AssociatedSymbol, exemption));
    }

    /// Whether this operation is part of throwing: the exception being built, or anything that
    /// goes into building it.
    private static bool IsThrown(IOperation operation)
    {
        for (IOperation? walk = operation; walk is not null; walk = walk.Parent)
        {
            if (walk is IThrowOperation)
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasMarker(ISymbol symbol, INamedTypeSymbol marker) =>
        symbol.GetAttributes().Any(
            a => SymbolEqualityComparer.Default.Equals(a.AttributeClass, marker));

    /// What this one operation allocates, in the words the message will carry, or null when it
    /// allocates nothing.
    private static string? CauseOf(IOperation operation)
    {
        switch (operation)
        {
            case IObjectCreationOperation creation when creation.Type is { IsReferenceType: true }:
                return $"it constructs '{Name(creation.Type)}', which is a reference type";

            case IArrayCreationOperation array:
                // A params call site builds its array here, and the call reports that in words
                // that name the callee. Reporting both would be reporting one allocation twice.
                if (array.Parent is IArgumentOperation { ArgumentKind: ArgumentKind.ParamArray })
                {
                    return null;
                }

                return array.DimensionSizes.Length == 1
                    && array.DimensionSizes[0].ConstantValue is { HasValue: true, Value: 0 }
                        ? null
                        : "it creates an array";

            case IAnonymousObjectCreationOperation:
                return "it creates an anonymous object";

            case ITupleOperation tuple when tuple.Type is { IsReferenceType: true }:
                return "it creates a Tuple, which is a reference type; a ValueTuple is not";

            case IConversionOperation conversion
                when conversion.Operand.Type is { IsValueType: true }
                    && conversion.Type is { IsReferenceType: true }
                    && conversion.Type.SpecialType != SpecialType.System_String:
                return $"it boxes '{Name(conversion.Operand.Type)}' into "
                    + $"'{Name(conversion.Type)}'";

            case IInterpolatedStringOperation interpolated
                when interpolated.Type?.SpecialType == SpecialType.System_String
                    && !interpolated.ConstantValue.HasValue:
                return "it builds an interpolated string";

            case IBinaryOperation add
                when add.OperatorKind == BinaryOperatorKind.Add
                    && add.Type?.SpecialType == SpecialType.System_String
                    && !add.ConstantValue.HasValue:
                return "it concatenates strings";

            case IDelegateCreationOperation delegateCreation
                when CapturesState(delegateCreation):
                return "it creates a delegate that captures state, which is a closure object";

            case ICollectionExpressionOperation collection when !IsSpan(collection.Type):
                return $"it builds a '{Name(collection.Type)}' from a collection expression";

            case IReturnOperation { Kind: OperationKind.YieldReturn }:
                return "it yields, and the enumerator that carries the state is a heap object";

            case IInvocationOperation invocation:
                return CauseOfCall(invocation);

            default:
                return null;
        }
    }

    private static string? CauseOfCall(IInvocationOperation invocation)
    {
        // LINQ hands back an enumerator object per call, and usually a closure with it.
        string? container = invocation.TargetMethod.ContainingType?.ToDisplayString();
        if (container == "System.Linq.Enumerable" || container == "System.Linq.Queryable")
        {
            return $"it calls LINQ's '{invocation.TargetMethod.Name}', which allocates an "
                + "enumerator";
        }

        // A params call builds the array at the call site. An empty one does not: the compiler
        // hands over the cached Array.Empty.
        foreach (IArgumentOperation argument in invocation.Arguments)
        {
            if (argument.ArgumentKind != ArgumentKind.ParamArray)
            {
                continue;
            }

            if (argument.Value is IArrayCreationOperation { Initializer: { } initializer }
                && initializer.ElementValues.Length == 0)
            {
                continue;
            }

            return $"it passes arguments to the params parameter of "
                + $"'{invocation.TargetMethod.Name}', which builds an array at the call site";
        }

        return null;
    }

    /// Whether a delegate creation captures anything, which is what makes it a closure rather
    /// than a cached singleton. A non-capturing lambda is cached in a static field by the
    /// compiler, so reporting one would be reporting a cost that is paid once for the process.
    private static bool CapturesState(IDelegateCreationOperation creation)
    {
        switch (creation.Target)
        {
            case IAnonymousFunctionOperation lambda:
                return ReachesOutside(lambda.Body, lambda.Symbol);

            case IMethodReferenceOperation reference:
                // An instance method group has to carry the instance; a static one does not.
                return !reference.Method.IsStatic;

            default:
                return false;
        }
    }

    /// Whether a lambda body names anything declared outside itself: a local, a parameter or
    /// `this`. That is capture, and capture is the object.
    private static bool ReachesOutside(IOperation body, IMethodSymbol lambda)
    {
        foreach (IOperation operation in Descendants(body))
        {
            switch (operation)
            {
                case IInstanceReferenceOperation { ReferenceKind: InstanceReferenceKind.ContainingTypeInstance }:
                    return true;

                case IParameterReferenceOperation parameter
                    when !Owns(lambda, parameter.Parameter.ContainingSymbol):
                    return true;

                case ILocalReferenceOperation local
                    when !Owns(lambda, local.Local.ContainingSymbol):
                    return true;

                default:
                    break;
            }
        }

        return false;
    }

    /// Whether the lambda, or something nested inside it, is what declares the symbol.
    private static bool Owns(IMethodSymbol lambda, ISymbol? owner)
    {
        for (ISymbol? walk = owner; walk is not null; walk = walk.ContainingSymbol)
        {
            if (SymbolEqualityComparer.Default.Equals(walk, lambda))
            {
                return true;
            }

            if (walk is not IMethodSymbol { MethodKind: MethodKind.LambdaMethod or MethodKind.LocalFunction })
            {
                return false;
            }
        }

        return false;
    }

    private static bool IsSpan(ITypeSymbol? type)
    {
        string? name = type?.OriginalDefinition.ToDisplayString();
        return name == "System.Span<T>" || name == "System.ReadOnlySpan<T>";
    }

    private static string Name(ITypeSymbol? type) =>
        type?.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat) ?? "?";

    /// Everything under an operation, the operation itself included, without recursing into a
    /// nested lambda or local function: those have their own bodies and their own blocks, and a
    /// lambda's allocations are charged where the lambda is declared.
    private static IEnumerable<IOperation> Descendants(IOperation root)
    {
        Stack<IOperation> pending = new Stack<IOperation>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            IOperation operation = pending.Pop();
            yield return operation;

            if (operation is IAnonymousFunctionOperation && !ReferenceEquals(operation, root))
            {
                continue;
            }

            foreach (IOperation child in operation.ChildOperations)
            {
                pending.Push(child);
            }
        }
    }
}
