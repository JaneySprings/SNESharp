using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Snes.Roslyn;

/// <summary>
/// Writes small properties like <c>Right => (short)(X + Width)</c> in place of their call. The C compiler never does that, and a
/// call costs more than such a property itself. Not with debug information: there, one can step into every property.
/// </summary>
internal sealed partial class Translator {
    private const int MaxInlineSize = 14; // operations; a longer expression would make the ROM larger with each use

    /// <summary>What "this" is in the property that is being written in place, for example <c>Player_Body</c>.</summary>
    private string? inlineInstance;
    private readonly HashSet<ISymbol> inlining = new(SymbolEqualityComparer.Default);

    /// <summary>The expression of a small property in C, or null if it has to be called.</summary>
    private string? InlineProperty(IPropertyReferenceOperation p) {
        if (debug || checkOnly || p.Arguments.Length > 0 || p.Property.GetMethod is not { RefKind: RefKind.None } getter) return null;
        if (p.Type is not { IsValueType: true } type || IsStruct(type)) return null;
        if (p.Instance != null && !IsPlace(p.Instance)) return null;
        if (getter.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax(cancellation) is not { } syntax) return null;
        if (syntax is not (ArrowExpressionClauseSyntax or AccessorDeclarationSyntax { ExpressionBody: not null })) return null;
        var value = getModel(syntax.SyntaxTree).GetOperation(syntax, cancellation)?.DescendantsAndSelf().OfType<IReturnOperation>().FirstOrDefault()?.ReturnedValue;
        if (value == null || value.DescendantsAndSelf().Count() > MaxInlineSize || !value.DescendantsAndSelf().All(IsSimple)) return null;

        var outer = inlineInstance;
        var instance = p.Instance == null ? null : Expression(Unwrap(p.Instance));
        if (!inlining.Add(getter)) return null; // a property that uses itself
        inlineInstance = instance;
        try {
            // The cast does what returning the value from a function would do.
            return type.SpecialType == SpecialType.System_Boolean ? $"({Strip(Expression(value))})" : $"(({CType(type, p.Syntax.GetLocation())}){Expression(value)})";
        } finally {
            inlineInstance = outer;
            inlining.Remove(getter);
        }
    }

    // Can be written several times: no calls and no calculated index.
    private static bool IsPlace(IOperation op) => Unwrap(op) switch {
        IInstanceReferenceOperation or ILocalReferenceOperation or IParameterReferenceOperation => true,
        IFieldReferenceOperation f => f.Instance == null || IsPlace(f.Instance),
        _ => false,
    };

    private static bool IsSimple(IOperation op) => op.ConstantValue.HasValue || op is ILiteralOperation or IParenthesizedOperation or IInstanceReferenceOperation
        or IFieldReferenceOperation or IPropertyReferenceOperation { Arguments.Length: 0 } or IConversionOperation { OperatorMethod: null }
        or IUnaryOperation { OperatorMethod: null } or IBinaryOperation { OperatorMethod: null } or IConditionalOperation;
}
