using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace Snes.Roslyn;

/// <summary>
/// Leaves out code without an effect. The C compiler translates everything that it gets, and what dead code mentions would
/// stay in the ROM, and its arrays in RAM. Methods, fields and assets that nothing mentions need no work: the translator
/// only follows what Main reaches, and the linker drops the rest.
/// </summary>
internal sealed partial class Translator {
    /// <summary>For the editor: nothing is left out, so that mistakes are also found in code that never runs.</summary>
    private readonly bool checkOnly;

    /// <summary>The value of a condition if it is certain, also for <c>Cheats &amp;&amp; Pad.Held(Key.A)</c> with a constant.</summary>
    private bool? Known(IOperation? op) {
        if (checkOnly) return null;
        switch (op) {
            case null: return null;
            case { ConstantValue: { HasValue: true, Value: bool value } }: return value;
            case IParenthesizedOperation p: return Known(p.Operand);
            case IUnaryOperation { OperatorKind: UnaryOperatorKind.Not, OperatorMethod: null } not: return !Known(not.Operand);
            case IBinaryOperation { OperatorKind: BinaryOperatorKind.ConditionalAnd or BinaryOperatorKind.ConditionalOr, OperatorMethod: null } b
                when Known(b.LeftOperand) is { } left && !DeclaresVariable(b.RightOperand):
                return left == (b.OperatorKind == BinaryOperatorKind.ConditionalOr) ? left : Known(b.RightOperand);
            default: return null;
        }
    }

    // "out var x" and "is var x" also declare the variable for the code after the condition.
    private static bool DeclaresVariable(IOperation op) => op.DescendantsAndSelf().Any(o => o is IDeclarationExpressionOperation or IDeclarationPatternOperation);

    /// <summary>The only operand that matters: the chosen one of <c>?:</c>, the right one of <c>true &amp;&amp; x</c>.</summary>
    private IOperation? OnlyOperand(IOperation op) => op switch {
        IConditionalOperation { WhenFalse: { } no } c when Known(c.Condition) is { } value && !DeclaresVariable(value ? no : c.WhenTrue) => value ? c.WhenTrue : no,
        IBinaryOperation { OperatorKind: BinaryOperatorKind.ConditionalAnd, OperatorMethod: null } b when Known(b.LeftOperand) == true => b.RightOperand,
        IBinaryOperation { OperatorKind: BinaryOperatorKind.ConditionalOr, OperatorMethod: null } b when Known(b.LeftOperand) == false => b.RightOperand,
        _ => null,
    };

    /// <summary>Writes statements up to the first one that never gets to its end.</summary>
    private void Statements(IEnumerable<IOperation> statements) {
        var reachable = true;
        foreach (var s in statements) {
            // Local functions can use variables of Main, also those that are declared behind its endless loop.
            if (reachable || s is IVariableDeclarationGroupOperation group && group.Declarations.SelectMany(d => d.Declarators).Any(d => SharedVariables.Contains(d.Symbol))) Statement(s);
            if (!checkOnly && NeverEnds(s)) reachable = false;
        }
    }

    private bool NeverEnds(IOperation? op) => op switch {
        IReturnOperation or IBranchOperation => true,
        IBlockOperation block => block.Operations.Any(NeverEnds),
        IConditionalOperation c => Known(c.Condition) switch {
            true => NeverEnds(c.WhenTrue), false => NeverEnds(c.WhenFalse), null => NeverEnds(c.WhenTrue) && NeverEnds(c.WhenFalse),
        },
        IWhileLoopOperation { ConditionIsUntil: false } loop => Known(loop.Condition) == true && !HasBreak(loop),
        IForLoopOperation loop => (loop.Condition == null || Known(loop.Condition) == true) && !HasBreak(loop),
        _ => false,
    };

    private static bool HasBreak(ILoopOperation loop) =>
        loop.Body.DescendantsAndSelf().OfType<IBranchOperation>().Any(b => b.BranchKind != BranchKind.Continue && SymbolEqualityComparer.Default.Equals(b.Target, loop.ExitLabel));

    // ---------------------------------------------------------------- variables that nobody reads

    private readonly HashSet<ISymbol> unreadLocals = new(SymbolEqualityComparer.Default);

    /// <summary>Finds the local numbers of a method that only get values. With debug information they stay: the debugger shows them.</summary>
    private void FindUnreadLocals(IOperation? body) {
        if (debug || checkOnly || body == null) return;
        var operations = body.DescendantsAndSelf().ToList();
        var found = operations.OfType<IVariableDeclaratorOperation>().Select(d => d.Symbol)
            .Where(l => !l.IsConst && !l.IsRef && l.Type is { IsValueType: true } && !IsStruct(l.Type) && !SharedVariables.Contains(l)).ToList();
        if (found.Count == 0) return;
        var read = new HashSet<ISymbol>(operations.OfType<ILocalReferenceOperation>().Where(r => !IsOnlyChanged(r)).Select(r => r.Local), SymbolEqualityComparer.Default);
        unreadLocals.UnionWith(found.Where(l => !read.Contains(l)));
    }

    // "x = 1;", "x += 1;" and "x++;" as statements of their own
    private static bool IsOnlyChanged(ILocalReferenceOperation local) =>
        local.Parent is IAssignmentOperation { Parent: IExpressionStatementOperation { Parent: not IForLoopOperation } } a && a.Target == local
        || local.Parent is IIncrementOrDecrementOperation { Parent: IExpressionStatementOperation { Parent: not IForLoopOperation } };

    private bool IsUnread(IOperation target) => target is ILocalReferenceOperation local && unreadLocals.Contains(local.Local);

    /// <summary>Writes a value that nobody needs: only what it does besides, for example calling a method.</summary>
    private void Discard(IOperation? value) {
        if (value != null && !HasNoEffect(value)) Line(Strip(Expression(value)) + ";");
    }

    // Properties are missing here on purpose: reading a register of the console can change something.
    private static bool HasNoEffect(IOperation op) => op.ConstantValue.HasValue || op switch {
        ILocalReferenceOperation or IParameterReferenceOperation or IInstanceReferenceOperation or IDefaultValueOperation => true,
        IFieldReferenceOperation or IArrayElementReferenceOperation or IParenthesizedOperation or IConversionOperation { OperatorMethod: null }
            or IUnaryOperation { OperatorMethod: null } or IBinaryOperation { OperatorMethod: null } or IConditionalOperation => op.ChildOperations.All(HasNoEffect),
        _ => false,
    };
}
