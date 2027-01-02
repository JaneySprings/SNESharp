using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Snes.Roslyn;

internal sealed partial class Translator {
    // State of the function being written. 816-tcc wants declarations first, so locals are hoisted into 'declarations'.
    private StringBuilder declarations = new();
    private StringBuilder code = new();
    private Dictionary<ISymbol, string> localNames = new(SymbolEqualityComparer.Default);
    private HashSet<string> usedLocalNames = new();
    private int indent = 1;
    private int temporaries;

    private readonly Stack<(StringBuilder, StringBuilder, Dictionary<ISymbol, string>, HashSet<string>, int, int, StringBuilder)> bodies = new();

    private void StartBody() {
        bodies.Push((declarations, code, localNames, usedLocalNames, indent, temporaries, debugVariables));
        debugVariables = new();
        (declarations, code, indent, temporaries) = (new(), new(), 1, 0);
        localNames = new(SymbolEqualityComparer.Default);
        usedLocalNames = new(CKeywords);
    }

    private string FinishBody() {
        var text = declarations.ToString() + code;
        (declarations, code, localNames, usedLocalNames, indent, temporaries, debugVariables) = bodies.Pop();
        return text;
    }

    private void Line(string text) => code.Append(' ', indent * 4).Append(text).Append('\n');

    private string LocalName(ISymbol symbol) {
        if (localNames.TryGetValue(symbol, out var name)) return name;
        if (SharedVariables.Contains(symbol)) return GlobalName(symbol, "Program_" + Ascii(symbol.Name));
        name = Ascii(symbol.Name);
        for (var i = 2; !usedLocalNames.Add(name); i++) name = Ascii(symbol.Name) + "_" + i;
        return localNames[symbol] = name;
    }

    private string Declare(ILocalSymbol local, Location location) {
        if (local.Type is IArrayTypeSymbol { Rank: > 1 }) Report(Rules.ArrayProblem, location, "A multi-dimensional array must be a static field");
        var name = LocalName(local);
        (SharedVariables.Contains(local) ? globals : declarations).Append($"{(SharedVariables.Contains(local) ? "" : "    ")}{CType(local.Type, location)}{(local.IsRef ? " *" : "")} {name};\n");
        if (!SharedVariables.Contains(local)) DebugLocal(local, name);
        else DebugStatic(local, name, local.Type, local.ContainingType.Name);
        return name;
    }

    private string Temporary(ITypeSymbol type, Location location) {
        var name = "tmp" + temporaries++;
        while (!usedLocalNames.Add(name)) name = "tmp" + temporaries++;
        declarations.Append($"    {CType(type, location)} {name};\n");
        return name;
    }

    // ---------------------------------------------------------------- statements

    private void Block(IOperation? op) {
        indent++;
        if (op != null) Statement(op);
        indent--;
    }

    private static string Strip(string e) {
        if (e.Length < 2 || e[0] != '(' || e[e.Length - 1] != ')') return e;
        var depth = 0;
        for (var i = 0; i < e.Length - 1; i++) {
            if (e[i] == '(') depth++;
            else if (e[i] == ')' && --depth == 0) return e;
        }
        return e.Substring(1, e.Length - 2);
    }

    private void Statement(IOperation op) {
        cancellation.ThrowIfCancellationRequested();
        var at = op.Syntax.GetLocation();
        switch (op) {
            case IBlockOperation block:
                Statements(block.Operations);
                break;
            case IEmptyOperation: break;
            case IVariableDeclarationGroupOperation group:
                foreach (var declarator in group.Declarations.SelectMany(d => d.Declarators)) {
                    var init = declarator.GetVariableInitializer();
                    if (declarator.Symbol.IsConst) continue;
                    if (unreadLocals.Contains(declarator.Symbol)) { Discard(init?.Value); continue; }
                    var name = Declare(declarator.Symbol, at);
                    if (init == null) continue;
                    Mark(declarator.Syntax.Parent is VariableDeclarationSyntax { Variables.Count: 1, Parent: LocalDeclarationStatementSyntax whole } ? whole : declarator.Syntax);
                    if (declarator.Symbol.IsRef) Line($"{name} = {AddressOf(init.Value)};");
                    else AssignNew(name, init.Value, fresh: true);
                }
                break;
            case IExpressionStatementOperation e: Mark(e.Syntax); ExpressionStatement(e.Operation); break;
            case IReturnOperation r:
                if (!r.IsImplicit || r.ReturnedValue != null) Mark(r.Syntax); // "() => x++" has an invisible return after x++
                if (r.ReturnedValue == null) Line("return;");
                else if (r.ReturnedValue.Type?.SpecialType == SpecialType.System_Void) { ExpressionStatement(r.ReturnedValue); Line("return;"); }
                else if (r.SemanticModel?.GetEnclosingSymbol(r.Syntax.SpanStart) is IMethodSymbol { RefKind: not RefKind.None }) Line($"return {AddressOf(r.ReturnedValue)};");
                else Line($"return {Strip(Expression(r.ReturnedValue))};");
                break;
            case IConditionalOperation c:
                Mark(c.Syntax, c.Condition.Syntax);
                if (Known(c.Condition) is { } certain) {
                    if ((certain ? c.WhenTrue : c.WhenFalse) is { } only) Statement(only);
                    break;
                }
                Line($"if ({Strip(Expression(c.Condition))}) {{");
                Block(c.WhenTrue);
                if (c.WhenFalse != null) { Line("} else {"); Block(c.WhenFalse); }
                Line("}");
                break;
            case IForLoopOperation loop:
                foreach (var s in loop.Before) Statement(s);
                if (Known(loop.Condition) == false) break;
                Mark(loop.Condition?.Syntax ?? loop.Syntax, loop.Condition?.Syntax ?? (loop.Syntax as ForStatementSyntax)?.Declaration);
                var step = string.Join(", ", loop.AtLoopBottom.Select(s => Strip(Expression(s is IExpressionStatementOperation { Operation: var inner } ? inner : s))));
                // Without a condition, 816-tcc makes a loop that never reaches its body.
                Line($"for (; {(loop.Condition == null ? "1" : Strip(Expression(loop.Condition)))}; {step}) {{");
                Block(loop.Body);
                Line("}");
                break;
            case IWhileLoopOperation loop:
                if (loop.ConditionIsTop && !loop.ConditionIsUntil && Known(loop.Condition) == false) break;
                var test = loop.Condition == null ? "1" : Strip(Expression(loop.Condition));
                if (loop.ConditionIsUntil) test = $"!({test})";
                if (loop.ConditionIsTop) Mark(loop.Condition?.Syntax ?? loop.Syntax);
                Line(loop.ConditionIsTop ? $"while ({test}) {{" : "do {");
                Block(loop.Body);
                if (!loop.ConditionIsTop && loop.Condition != null) Mark(loop.Condition.Syntax);
                Line(loop.ConditionIsTop ? "}" : $"}} while ({test});");
                break;
            case IForEachLoopOperation loop: ForEach(loop, at); break;
            case ISwitchOperation s: Switch(s); break;
            case IBranchOperation { BranchKind: BranchKind.Break }: Mark(op.Syntax); Line("break;"); break;
            case IBranchOperation { BranchKind: BranchKind.Continue }: Mark(op.Syntax); Line("continue;"); break;
            case ILocalFunctionOperation f: if (checkOnly) EmitMethod(f.Symbol); break; // otherwise written when something calls it
            case IInvalidOperation: break; // the C# compiler reports it
            default: NotSupported(at, $"This statement ({op.Kind})"); break;
        }
    }

    private void ExpressionStatement(IOperation op) {
        switch (op) {
            case ISimpleAssignmentOperation a when IsUnread(a.Target): Discard(a.Value); break;
            case ICompoundAssignmentOperation a when IsUnread(a.Target): Discard(a.Value); break;
            case IIncrementOrDecrementOperation i when IsUnread(i.Target): break;
            case ISimpleAssignmentOperation { IsRef: true, Target: ILocalReferenceOperation local } a:
                Line($"{LocalName(local.Local)} = {AddressOf(a.Value)};"); break;
            case ISimpleAssignmentOperation { Target: IDiscardOperation } a:
                Line(Strip(Expression(a.Value)) + ";"); break;
            case ISimpleAssignmentOperation { Target: IPropertyReferenceOperation property } a when HasSetter(property):
                Line(CallSetter(property, Expression(a.Value))); break;
            case ICompoundAssignmentOperation { Target: IPropertyReferenceOperation property } a when HasSetter(property):
                Line(CallSetter(property, Binary(a.OperatorKind, property, a.Value, a))); break;
            case IIncrementOrDecrementOperation { Target: IPropertyReferenceOperation property } i when HasSetter(property):
                Line(CallSetter(property, $"({Expression(property)} {(i.Kind == OperationKind.Increment ? "+" : "-")} 1)")); break;
            case ISimpleAssignmentOperation a: AssignNew(Target(a.Target), a.Value, fresh: false); break;
            case IConditionalAccessOperation { Operation: var target, WhenNotNull: IInvocationOperation { TargetMethod.MethodKind: MethodKind.DelegateInvoke } call }:
                var function = Expression(target);
                Line($"if ({Strip(function)}) {{ {function}({Arguments(call)}); }}"); break;
            default: Line(Strip(Expression(op)) + ";"); break;
        }
    }

    private bool HasSetter(IPropertyReferenceOperation p) => NativeCode(p.Property) == null && !IsAuto(p.Property) && p.Property.SetMethod != null;

    private string CallSetter(IPropertyReferenceOperation p, string value) {
        var args = p.Arguments.Select(a => Expression(a.Value)).Concat(new[] { Strip(value) }).ToList();
        if (p.Instance != null) args.Insert(0, AddressOf(p.Instance));
        return $"{MethodName(p.Property.SetMethod!)}({string.Join(", ", args)});";
    }

    /// <summary>Assigns a value, building structs in place where possible.</summary>
    /// <param name="fresh">True if the new value cannot refer to the old one.</param>
    private void AssignNew(string target, IOperation value, bool fresh) {
        var v = Unwrap(value);
        var at = value.Syntax.GetLocation();
        if (v is IDefaultValueOperation && IsStruct(v.Type)) { ZeroFields(target, (INamedTypeSymbol)v.Type!, null); return; }
        if (v is IArrayCreationOperation or ICollectionExpressionOperation) { Report(Rules.ArrayProblem, at, "Arrays can only be created in the declaration of a static field"); return; }
        if (v is not IObjectCreationOperation creation || !IsStruct(v.Type)) { Line($"{target} = {Strip(Expression(value))};"); return; }

        var type = (INamedTypeSymbol)creation.Type!;
        var simple = creation.Arguments.All(a => a.Value.ConstantValue.HasValue)
            && (creation.Initializer?.Initializers.All(i => i is ISimpleAssignmentOperation { Value.ConstantValue.HasValue: true }) ?? true);
        if (!fresh && !simple) {
            var copy = Temporary(type, at);
            AssignNew(copy, value, fresh: true);
            Line($"{target} = {copy};");
            return;
        }
        if (!fresh && target.Any(c => c is '[' or '(')) { // evaluate the address once
            var pointer = "tmp" + temporaries++;
            declarations.Append($"    {CType(type, at)} *{pointer};\n");
            Line($"{pointer} = &{target};");
            target = $"(*{pointer})";
        }
        var initializers = creation.Initializer?.Initializers ?? System.Collections.Immutable.ImmutableArray<IOperation>.Empty;
        if (creation.Constructor is { IsImplicitlyDeclared: false } constructor) {
            var args = ArgumentList(creation.Arguments);
            args.Insert(0, Address(target));
            Line($"{MethodName(constructor)}({string.Join(", ", args)});");
        } else {
            var assigned = new HashSet<ISymbol>(initializers.OfType<ISimpleAssignmentOperation>().Select(a => MemberOf(a.Target)).OfType<ISymbol>(), SymbolEqualityComparer.Default);
            ZeroFields(target, type, assigned);
        }
        foreach (var i in initializers) {
            if (i is ISimpleAssignmentOperation { Target: var member } a && MemberOf(member) is { } symbol && (member is not IPropertyReferenceOperation p || IsAuto(p.Property)))
                AssignNew(Member(target, FieldCName(symbol)), a.Value, fresh: true);
            else NotSupported(i.Syntax.GetLocation(), "This initializer", "Assign the value in a separate statement.");
        }
    }

    private void ZeroFields(string target, INamedTypeSymbol type, HashSet<ISymbol>? except) {
        CType(type, null);
        foreach (var field in StructFields(type)) {
            if (except?.Contains(field) == true) continue;
            var member = Member(target, FieldCName(field));
            if (IsStruct(TypeOf(field))) ZeroFields(member, (INamedTypeSymbol)TypeOf(field), null);
            else Line($"{member} = 0;");
        }
    }

    private void ForEach(IForEachLoopOperation loop, Location at) {
        if (Unwrap(loop.Collection) is not IFieldReferenceOperation { Field: var field } || StorageOf(field) is not { Lengths.Length: 1 } storage) {
            Report(Rules.ArrayProblem, loop.Collection.Syntax.GetLocation(), "foreach needs a static array field whose length is known. Use a for loop.");
            return;
        }
        var local = loop.Locals.Single();
        var item = Declare(local, at);
        var index = "tmp" + temporaries++;
        declarations.Append($"    u16 {index};\n");
        Line($"for ({index} = 0; {index} < {storage.Lengths[0]}; {index}++) {{");
        Mark(loop.Syntax, loop.Collection.Syntax);
        Line($"    {item} = {(local.IsRef ? "&" : "")}{FieldName(field, at)}[{index}];");
        Block(loop.Body);
        Line("}");
    }

    private void Switch(ISwitchOperation s) {
        Mark(s.Syntax, s.Value.Syntax);
        Line($"switch ({Strip(Expression(s.Value))}) {{");
        foreach (var section in s.Cases) {
            foreach (var clause in section.Clauses) {
                switch (clause) {
                    case IDefaultCaseClauseOperation: Line("default:"); break;
                    case ISingleValueCaseClauseOperation { Value: var v }: Line($"case {Constant(v)}:"); break;
                    case IPatternCaseClauseOperation { Guard: null, Pattern: IConstantPatternOperation { Value: var v } }: Line($"case {Constant(v)}:"); break;
                    default: NotSupported(clause.Syntax.GetLocation(), "This case pattern", "Use constants here, or an if statement with 'is'."); break;
                }
            }
            indent++;
            Statements(section.Body);
            indent--;
        }
        Line("}");
    }

    // ---------------------------------------------------------------- numbers
    // C computes with 16-bit ints and turns mixed signed/unsigned operands into unsigned ones; C# computes those with a wide
    // signed int. 'Meaning' is the type that represents the C# result best, 'Computed' is what the C expression has.

    private enum Num { Small, S16, U16, S32, U32 } // Small: 0..32767, fits either

    private static Num OfType(ITypeSymbol? type) {
        if (type is INamedTypeSymbol { TypeKind: TypeKind.Enum } e) type = e.EnumUnderlyingType;
        return type?.SpecialType switch {
            SpecialType.System_Byte or SpecialType.System_Boolean or SpecialType.System_Char => Num.Small,
            SpecialType.System_UInt16 or SpecialType.System_UInt32 => Num.U16,
            SpecialType.System_Int64 => Num.S32,
            SpecialType.System_UInt64 => Num.U32,
            _ => Num.S16,
        };
    }

    private static Num OfConstant(IOperation op) {
        if (OfType(op.Type) is var t and >= Num.S32) return t;
        return op.ConstantValue.Value is { } value and not string and not bool and not char && Convert.ToInt64(value, CultureInfo.InvariantCulture) is var n
            ? n < 0 ? Num.S16 : n > 32767 ? Num.U16 : Num.Small : Num.Small;
    }

    private Num Meaning(IOperation op) {
        if (op.ConstantValue.HasValue) return OfConstant(op);
        if (OnlyOperand(op) is { } only) return Meaning(only);
        switch (op) {
            case IConversionOperation { OperatorMethod: null } c when c.IsImplicit: return OfType(c.Type) is var t and >= Num.S32 ? t : Meaning(c.Operand);
            case IParenthesizedOperation p: return Meaning(p.Operand);
            case IConditionalOperation { WhenFalse: not null } c: return Mix(Meaning(c.WhenTrue), Meaning(c.WhenFalse));
            case IUnaryOperation { OperatorKind: UnaryOperatorKind.Minus or UnaryOperatorKind.BitwiseNegation, OperatorMethod: null }: return OfType(op.Type) is var t2 and >= Num.S32 ? t2 : Num.S16;
            case IBinaryOperation { OperatorMethod: null } b when b.Type?.SpecialType != SpecialType.System_Boolean:
                if (OfType(b.Type) is var wide and >= Num.S32) return wide;
                var (l, r) = (Meaning(b.LeftOperand), Meaning(b.RightOperand));
                switch (b.OperatorKind) {
                    case BinaryOperatorKind.Subtract: return Num.S16;
                    case BinaryOperatorKind.Multiply: return Mix(l, r) == Num.Small ? Num.U16 : Mix(l, r);
                    case BinaryOperatorKind.LeftShift: return l == Num.Small ? Num.U16 : l;
                    case BinaryOperatorKind.RightShift or BinaryOperatorKind.UnsignedRightShift: return l;
                    case BinaryOperatorKind.And: return l == Num.Small || r == Num.Small ? Num.Small : Mix(l, r);
                    case BinaryOperatorKind.Remainder: return l == Num.S16 ? Num.S16 : r == Num.Small ? Num.Small : Num.U16;
                    case BinaryOperatorKind.Add: return Mix(l, r) == Num.Small ? Num.U16 : Mix(l, r);
                    default: return Mix(l, r);
                }
        }
        return OfType(op.Type);
    }

    private static Num Mix(Num a, Num b) =>
        a >= Num.S32 || b >= Num.S32 ? (a > b ? a : b) : a == Num.S16 || b == Num.S16 ? Num.S16 : a == Num.U16 || b == Num.U16 ? Num.U16 : Num.Small;

    /// <summary>True if the C expression has type unsigned int.</summary>
    private bool ComputedUnsigned(IOperation op) {
        if (op.ConstantValue.HasValue) return OfConstant(op) == Num.U16;
        if (OnlyOperand(op) is { } only) return ComputedUnsigned(only);
        switch (op) {
            case IConversionOperation { IsImplicit: true, OperatorMethod: null } c: return ComputedUnsigned(c.Operand);
            case IParenthesizedOperation p: return ComputedUnsigned(p.Operand);
            case IConditionalOperation { WhenFalse: not null } c: return ComputedUnsigned(c.WhenTrue) || ComputedUnsigned(c.WhenFalse);
            case IUnaryOperation { OperatorMethod: null } u: return u.Type?.SpecialType != SpecialType.System_Boolean && ComputedUnsigned(u.Operand);
            case IBinaryOperation { OperatorMethod: null } b when b.Type?.SpecialType != SpecialType.System_Boolean:
                return b.OperatorKind switch {
                    BinaryOperatorKind.LeftShift => ComputedUnsigned(b.LeftOperand),
                    BinaryOperatorKind.RightShift or BinaryOperatorKind.UnsignedRightShift => Meaning(b.LeftOperand) == Num.U16,
                    BinaryOperatorKind.Divide or BinaryOperatorKind.Remainder => Mix(Meaning(b.LeftOperand), Meaning(b.RightOperand)) == Num.U16,
                    _ => ComputedUnsigned(b.LeftOperand) || ComputedUnsigned(b.RightOperand),
                };
        }
        return OfType(op.Type) == Num.U16;
    }

    /// <summary>An operand of a sign-sensitive operation (comparison, division, right shift, widening).</summary>
    private string Signed(IOperation op, Num want) {
        var text = Expression(op);
        if (want >= Num.S32 || op.ConstantValue.HasValue || OfType(op.Type) >= Num.S32 || op.Type?.TypeKind is TypeKind.Delegate or TypeKind.Array) return text;
        var unsigned = ComputedUnsigned(op);
        if (want == Num.U16 && !unsigned && Meaning(op) != Num.Small) return $"((u16){text})";
        if (want is Num.S16 && unsigned) return $"((s16){text})";
        return text;
    }

    private string Binary(BinaryOperatorKind kind, IOperation left, IOperation right, IOperation whole) {
        var symbol = kind switch {
            BinaryOperatorKind.Add => "+", BinaryOperatorKind.Subtract => "-", BinaryOperatorKind.Multiply => "*",
            BinaryOperatorKind.Divide => "/", BinaryOperatorKind.Remainder => "%",
            BinaryOperatorKind.LeftShift => "<<", BinaryOperatorKind.RightShift or BinaryOperatorKind.UnsignedRightShift => ">>",
            BinaryOperatorKind.And => "&", BinaryOperatorKind.Or => "|", BinaryOperatorKind.ExclusiveOr => "^",
            BinaryOperatorKind.ConditionalAnd => "&&", BinaryOperatorKind.ConditionalOr => "||",
            BinaryOperatorKind.Equals => "==", BinaryOperatorKind.NotEquals => "!=",
            BinaryOperatorKind.LessThan => "<", BinaryOperatorKind.LessThanOrEqual => "<=",
            BinaryOperatorKind.GreaterThan => ">", BinaryOperatorKind.GreaterThanOrEqual => ">=",
            _ => null,
        };
        if (symbol == null) { NotSupported(whole.Syntax.GetLocation(), $"Operator {kind}"); return "0"; }
        if (left.Type?.SpecialType == SpecialType.System_String || right.Type?.SpecialType == SpecialType.System_String) {
            NotSupported(whole.Syntax.GetLocation(), "A string operation", "Strings can be drawn with Text.Draw($\"...\") but not built in memory.");
            return "0";
        }
        if (IsStruct(left.Type)) { NotSupported(whole.Syntax.GetLocation(), "Comparing structs", "Compare their fields."); return "0"; }
        switch (kind) {
            case BinaryOperatorKind.LessThan or BinaryOperatorKind.LessThanOrEqual or BinaryOperatorKind.GreaterThan or BinaryOperatorKind.GreaterThanOrEqual
                or BinaryOperatorKind.Divide or BinaryOperatorKind.Remainder:
                var common = Mix(Meaning(left), Meaning(right));
                return $"({Signed(left, common)} {symbol} {Signed(right, common)})";
            case BinaryOperatorKind.RightShift or BinaryOperatorKind.UnsignedRightShift:
                return $"({Signed(left, kind == BinaryOperatorKind.UnsignedRightShift ? Num.U16 : Meaning(left))} {symbol} {Expression(right)})";
            default:
                return $"({Expression(left)} {symbol} {Expression(right)})";
        }
    }

    private string Constant(IOperation op) {
        var value = op.ConstantValue.Value;
        switch (value) {
            case null: return "0";
            case bool b: return b ? "1" : "0";
            case char c: return ((int)c).ToString(CultureInfo.InvariantCulture);
            case string s: return Quote(s, op.Syntax.GetLocation(), format: false);
            case float or double or decimal: CType(op.Type!, op.Syntax.GetLocation()); return "0";
        }
        if (value is ulong big) return big.ToString(CultureInfo.InvariantCulture) + "ULL";
        var n = Convert.ToInt64(value, CultureInfo.InvariantCulture);
        switch (OfType(op.Type)) {
            case Num.S32:
                if (n is < int.MinValue or > uint.MaxValue) Report(Rules.ConstantTooLarge, op.Syntax.GetLocation(), n);
                return n < 0 ? $"(-{-n}LL)" : n + "LL";
            case Num.U32: return n + "ULL";
        }
        if (n is < -32768 or > 65535) { Report(Rules.ConstantTooLarge, op.Syntax.GetLocation(), n); return "0"; }
        return n == -32768 ? "(-32767 - 1)" : n < 0 ? $"({n})" : n > 32767 ? n + "u" : n.ToString(CultureInfo.InvariantCulture);
    }

    private string Quote(string s, Location at, bool format) {
        var text = new StringBuilder("\"");
        foreach (var c in s) {
            if (c == '"' || c == '\\') text.Append('\\').Append(c);
            else if (c == '%' && format) text.Append("%%");
            else if (c == '\n') text.Append("\\n");
            else if (c is >= ' ' and <= '~') text.Append(c);
            else { NotSupported(at, $"Character U+{(int)c:X4} in a string", "The font contains ASCII characters only."); text.Append('?'); }
        }
        return text.Append('"').ToString();
    }

    // ---------------------------------------------------------------- expressions

    private static string Member(string instance, string field) =>
        instance.StartsWith("(*", StringComparison.Ordinal) && instance.Skip(2).Take(instance.Length - 3).All(c => char.IsLetterOrDigit(c) || c == '_') && instance.EndsWith(")", StringComparison.Ordinal)
            ? instance.Substring(2, instance.Length - 3) + "->" + field : instance + "." + field;

    private static string Address(string lvalue) =>
        lvalue.StartsWith("(*", StringComparison.Ordinal) && Strip(lvalue) != lvalue ? Strip(lvalue).Substring(1) : "&" + lvalue;

    private string AddressOf(IOperation op) {
        op = Unwrap(op);
        switch (op) {
            case IDeclarationExpressionOperation { Expression: ILocalReferenceOperation local }: return "&" + Declare(local.Local, op.Syntax.GetLocation());
            case IDiscardOperation: return "&" + Temporary(op.Type!, op.Syntax.GetLocation());
            case ILocalReferenceOperation or IParameterReferenceOperation or IFieldReferenceOperation or IArrayElementReferenceOperation or IInstanceReferenceOperation:
            case IPropertyReferenceOperation p when NativeCode(p.Property) != null || IsAuto(p.Property):
            case IInvocationOperation { TargetMethod.RefKind: not RefKind.None }:
                return op.ConstantValue.HasValue ? Spill(op) : Address(Expression(op));
            case IObjectCreationOperation or IDefaultValueOperation when IsStruct(op.Type):
                Report(Rules.StructUsage, op.Syntax.GetLocation(), "Store the new struct in a variable first, then pass the variable");
                return "0";
            default: return Spill(op);
        }
        string Spill(IOperation value) {
            var name = Temporary(value.Type!, value.Syntax.GetLocation());
            return $"({name} = {Expression(value)}, &{name})";
        }
    }

    private string Target(IOperation op) {
        if (op is IArrayElementReferenceOperation { ArrayReference: var array } && Unwrap(array) is IFieldReferenceOperation { Field: var f } && StorageOf(f) is { } storage && IsRom(f, storage))
            Report(Rules.RomWrite, op.Syntax.GetLocation(), f.Name);
        if (op is IFieldReferenceOperation { Field: { Type: IArrayTypeSymbol } field } && StorageOf(field) != null)
            Report(Rules.ArrayProblem, op.Syntax.GetLocation(), $"'{field.Name}' owns its memory and cannot be replaced. Declare it without an initial value to make it a reference.");
        return Expression(op);
    }

    private string Instance(IOperation? instance) => instance == null ? "" : Expression(instance);

    private string Expression(IOperation op) {
        var at = op.Syntax.GetLocation();
        if (op.ConstantValue.HasValue && op is not IAssignmentOperation) return Constant(op);
        if (op is IBinaryOperation && Known(op) is { } certain) return certain ? "1" : "0";
        if (OnlyOperand(op) is { } only) return Expression(only);
        switch (op) {
            case IParenthesizedOperation p: return Expression(p.Operand);
            case ILocalReferenceOperation l:
                if (!localNames.ContainsKey(l.Local) && !SharedVariables.Contains(l.Local)) NotSupported(at, $"Using '{l.Local.Name}' from the surrounding method", "Use a static field.");
                return l.Local.IsRef ? $"(*{LocalName(l.Local)})" : LocalName(l.Local);
            case IParameterReferenceOperation p:
                if (IsEntryPoint(p.Parameter.ContainingSymbol)) NotSupported(at, "Using the command line arguments");
                else if (!localNames.ContainsKey(p.Parameter)) NotSupported(at, $"Using '{p.Parameter.Name}' from the surrounding method", "Use a static field.");
                return p.Parameter.RefKind != RefKind.None ? $"(*{LocalName(p.Parameter)})" : LocalName(p.Parameter);
            case IInstanceReferenceOperation: return inlineInstance ?? "(*self)";
            case IFieldReferenceOperation { Instance: null } f: return FieldName(f.Field, at);
            case IFieldReferenceOperation f: return Member(Instance(f.Instance), FieldCName(f.Field));
            case IPropertyReferenceOperation p: return Property(p, at);
            case IArrayElementReferenceOperation a:
                if (a.Indices.Any(i => i.Type?.SpecialType is not (SpecialType.System_Int32 or SpecialType.System_UInt32))) NotSupported(at, "This index", "Use a plain number.");
                return Expression(a.ArrayReference) + string.Concat(a.Indices.Select(i => $"[{Strip(Expression(i))}]"));
            case IConversionOperation c: return Conversion(c, at);
            case IBinaryOperation { OperatorMethod: null } b: return Binary(b.OperatorKind, b.LeftOperand, b.RightOperand, b);
            case IBinaryOperation { OperatorMethod: { } m } b when NativeCode(m) is { } native: return Template(native, new() { Expression(b.LeftOperand), Expression(b.RightOperand) }, null, null);
            case IUnaryOperation { OperatorMethod: null } u:
                return u.OperatorKind switch {
                    UnaryOperatorKind.Not => $"(!{Expression(u.Operand)})",
                    UnaryOperatorKind.Minus => $"(-{Expression(u.Operand)})",
                    UnaryOperatorKind.BitwiseNegation => $"(~{Expression(u.Operand)})",
                    _ => Expression(u.Operand),
                };
            case ISimpleAssignmentOperation { IsRef: false } a when !IsStruct(a.Type):
                if (a.Target is IPropertyReferenceOperation sp && HasSetter(sp)) NotSupported(at, "A property assignment inside an expression", "Use a separate statement.");
                return $"({Target(a.Target)} = {Expression(a.Value)})";
            case ICompoundAssignmentOperation { OperatorMethod: null } a: return Compound(a);
            case IIncrementOrDecrementOperation { OperatorMethod: null } i:
                if (i.Target is IPropertyReferenceOperation ip && HasSetter(ip)) NotSupported(at, "A property change inside an expression", "Use a separate statement.");
                var step = i.Kind == OperationKind.Increment ? "++" : "--";
                return i.IsPostfix ? $"({Target(i.Target)}{step})" : $"({step}{Target(i.Target)})";
            case IConditionalOperation { WhenFalse: not null } c:
                var meaning = Meaning(c);
                return $"({Expression(c.Condition)} ? {Signed(c.WhenTrue, meaning)} : {Signed(c.WhenFalse, meaning)})";
            case IInvocationOperation call: return Invocation(call, at);
            case IDelegateCreationOperation { Target: IMethodReferenceOperation { Method: { IsStatic: true } or { MethodKind: MethodKind.LocalFunction } } reference }:
                if (NativeCode(reference.Method) is { } direct && !direct.Contains("{")) return direct;
                return MethodName(reference.Method);
            case IDelegateCreationOperation { Target: IAnonymousFunctionOperation lambda }: return Lambda(lambda, at);
            case IDefaultValueOperation when !IsStruct(op.Type): return "0";
            case ISizeOfOperation s: return $"sizeof({CType(s.TypeOperand, at)})";
            case IIsPatternOperation { Value: var v, Pattern: var pattern }: {
                var (prefix, name) = Once(v);
                return $"({prefix}{Pattern(name, pattern, Meaning(v) == Num.S16)})";
            }
            case ISwitchExpressionOperation s: return SwitchExpression(s, at);
            case IInterpolatedStringOperation: NotSupported(at, "An interpolated string outside Text.Draw"); return "0";
            case IObjectCreationOperation when IsStruct(op.Type):
                Report(Rules.StructUsage, at, "A new struct can only be assigned to a variable, field or array element"); return "0";
            case IArrayCreationOperation or ICollectionExpressionOperation:
                Report(Rules.ArrayProblem, at, "Arrays can only be created in the declaration of a static field"); return "0";
            case IInvalidOperation: return "0";
        }
        NotSupported(at, op is IObjectCreationOperation ? $"Creating '{op.Type?.Name}'" : $"This expression ({op.Kind})", op is IObjectCreationOperation ? "There is no garbage-collected heap." : "");
        return "0";
    }

    private string Compound(ICompoundAssignmentOperation a) {
        var target = Target(a.Target);
        var mixed = a.OperatorKind is BinaryOperatorKind.Divide or BinaryOperatorKind.Remainder or BinaryOperatorKind.RightShift
            && OfType(a.Type) < Num.S32 && ComputedUnsigned(a.Target) != ComputedUnsigned(a.Value);
        if (mixed) return $"({target} = {Binary(a.OperatorKind, a.Target, a.Value, a)})";
        var symbol = a.OperatorKind switch {
            BinaryOperatorKind.Add => "+", BinaryOperatorKind.Subtract => "-", BinaryOperatorKind.Multiply => "*", BinaryOperatorKind.Divide => "/",
            BinaryOperatorKind.Remainder => "%", BinaryOperatorKind.LeftShift => "<<", BinaryOperatorKind.RightShift => ">>",
            BinaryOperatorKind.And => "&", BinaryOperatorKind.Or => "|", BinaryOperatorKind.ExclusiveOr => "^", _ => null,
        };
        if (symbol == null || a.Type?.SpecialType == SpecialType.System_String) { NotSupported(a.Syntax.GetLocation(), "This operator"); return "0"; }
        return $"({target} {symbol}= {Strip(Expression(a.Value))})";
    }

    private string Conversion(IConversionOperation c, Location at) {
        if (c.OperatorMethod is { } m) {
            if (NativeCode(m) is { } native) return Template(native, new() { Expression(c.Operand) }, null, null);
            NotSupported(at, $"Conversion operator of '{m.ContainingType.Name}'", "Call a method instead."); return "0";
        }
        if (c.Operand.Type?.SpecialType is SpecialType.System_Single or SpecialType.System_Double or SpecialType.System_Decimal) { CType(c.Operand.Type, at); return "0"; }
        if (c.Type?.IsReferenceType == true && c.Operand.Type?.IsValueType == true) { NotSupported(at, "Boxing a value into an object"); return "0"; }
        if (OfType(c.Type) is Num.S32 or Num.U32 && c.Type!.IsValueType) return $"(({CType(c.Type, at)}){Signed(c.Operand, Meaning(c.Operand))})";
        if (c.IsImplicit || c.Type?.IsValueType != true) return Expression(c.Operand);
        return $"(({CType(c.Type, at)}){Expression(c.Operand)})";
    }

    private string Property(IPropertyReferenceOperation p, Location at) {
        if (NativeCode(p.Property) is { } native)
            return native.Contains("{") ? Template(native, p.Arguments.Select(a => Expression(a.Value)).ToList(), p.Instance == null ? null : Expression(p.Instance), null) : native;
        if (p.Property.Name == "Length" && p.Instance?.Type is IArrayTypeSymbol) {
            if (Unwrap(p.Instance) is IFieldReferenceOperation { Field: var f } && StorageOf(f) is { } storage) return storage.Total.ToString(CultureInfo.InvariantCulture);
            Report(Rules.ArrayProblem, at, "Only static arrays created in their declaration know their length. Pass the length along with the array.");
            return "0";
        }
        if (p.Instance?.Type?.SpecialType == SpecialType.System_String)
            return p.Property.IsIndexer ? $"{Expression(p.Instance)}[{Expression(p.Arguments[0].Value)}]" : $"strlen({Expression(p.Instance)})";
        if (!p.Property.Locations.Any(l => l.IsInSource)) { Report(Rules.NoNative, at, p.Property.ToDisplayString()); return "0"; }
        if (IsAuto(p.Property)) {
            if (p.Instance != null) return Member(Expression(p.Instance), FieldCName(p.Property));
            NotSupported(at, $"Static auto-property '{p.Property.Name}'", "Use a static field."); return "0";
        }
        if (InlineProperty(p) is { } inlined) return inlined;
        var args = p.Arguments.Select(a => Expression(a.Value)).ToList();
        if (p.Instance != null) args.Insert(0, AddressOf(p.Instance));
        return $"{MethodName(p.Property.GetMethod!)}({string.Join(", ", args)})";
    }

    // ---------------------------------------------------------------- calls

    private string Arguments(IInvocationOperation call) => string.Join(", ", ArgumentList(call.Arguments));

    private List<string> ArgumentList(System.Collections.Immutable.ImmutableArray<IArgumentOperation> arguments) {
        var result = new List<string>();
        foreach (var a in arguments.OrderBy(a => a.Parameter!.Ordinal)) {
            CheckTiles(a);
            if (a.ArgumentKind is ArgumentKind.ParamArray or ArgumentKind.ParamCollection) NotSupported(a.Syntax.GetLocation(), "A 'params' call");
            else if (a.Parameter!.GetAttributes().Any(x => x.AttributeClass?.Name == "FormatAttribute")) result.AddRange(Format(a.Value));
            else if (a.Parameter.RefKind != RefKind.None) result.Add(AddressOf(a.Value));
            else result.Add(Strip(Expression(a.Value)));
        }
        return result;
    }

    /// <summary>All tiles have one type, but the text layer shows other formats than sprites. The wrong one would be a mess of pixels.</summary>
    private void CheckTiles(IArgumentOperation argument) {
        if (argument.Value is not IFieldReferenceOperation { Field: var asset } || Format(asset) is not { } has || Format(argument.Parameter!) is not { } needs) return;
        bool colors = has.Colors != needs.Colors, size = needs.Size != 0 && has.Size != needs.Size;
        if (!colors && !size) return;
        var method = argument.Parameter!.ContainingSymbol;
        Report(Rules.WrongTiles, argument.Syntax.GetLocation(), asset.Name, Describe(has), $"{method.ContainingType.Name}.{method.Name}", Describe(needs),
            colors && size ? "Colors and Size" : colors ? "Colors" : "Size");

        static (int Colors, int Size)? Format(ISymbol symbol) =>
            symbol.GetAttributes().FirstOrDefault(a => a.AttributeClass?.Name == "TileFormatAttribute") is { ConstructorArguments: { Length: 2 } values } ? ((int)values[0].Value!, (int)values[1].Value!) : null;
        static string Describe((int Colors, int Size) format) => (format.Size == 0 ? "" : $"{format.Size}x{format.Size} pixels with ") + $"{format.Colors} colours";
    }

    private string Invocation(IInvocationOperation call, Location at) {
        var method = call.TargetMethod;
        if (method.MethodKind == MethodKind.DelegateInvoke) return $"{Expression(call.Instance!)}({Arguments(call)})";
        if (NativeCode(method) is { } native) {
            var type = method.TypeArguments.Length > 0 ? CType(method.TypeArguments[0], at) : null;
            return Template(native, ArgumentList(call.Arguments), call.Instance == null ? null : Expression(call.Instance), type);
        }
        if (method.ContainingType is { Name: "Math", ContainingNamespace.Name: "System" }) return MathCall(call, at);
        if (method is { Name: "WriteLine", ContainingType: { Name: "Console", ContainingNamespace.Name: "System" }, Parameters.Length: 0 or 1 } && method.Parameters.All(p => p.Type.SpecialType == SpecialType.System_String))
            return call.Arguments.Length == 0 ? "rt_console_line()" : $"(rt_console_line(), consoleDrawText(1, rt_console_row, {string.Join(", ", Format(call.Arguments[0].Value))}))";
        if (method.Name == "GetLength" && call.Instance != null && Unwrap(call.Instance) is IFieldReferenceOperation { Field: var f } && StorageOf(f) is { } storage
            && call.Arguments[0].Value.ConstantValue.Value is int dimension && dimension < storage.Lengths.Length)
            return storage.Lengths[dimension].ToString(CultureInfo.InvariantCulture);
        if (!method.Locations.Any(l => l.IsInSource)) { Report(Rules.NoNative, at, method.ToDisplayString()); return "0"; }
        var args = ArgumentList(call.Arguments);
        if (call.Instance != null) args.Insert(0, AddressOf(call.Instance));
        var text = $"{MethodName(method)}({string.Join(", ", args)})";
        return method.RefKind != RefKind.None ? $"(*{text})" : text;
    }

    private string MathCall(IInvocationOperation call, Location at) {
        var name = call.TargetMethod.Name;
        var values = call.Arguments.OrderBy(a => a.Parameter!.Ordinal).Select(a => a.Value).ToArray();
        var common = values.Select(Meaning).Aggregate(Mix);
        if (common < Num.S32 && name is "Min" or "Max" or "Abs" or "Clamp") {
            var suffix = common == Num.U16 ? "u" : "";
            var v = values.Select(Expression).ToArray();
            switch (name) {
                case "Abs": return $"rt_abs({v[0]})";
                case "Min": return $"rt_min{suffix}({v[0]}, {v[1]})";
                case "Max": return $"rt_max{suffix}({v[0]}, {v[1]})";
                case "Clamp": return $"rt_min{suffix}(rt_max{suffix}({v[0]}, {v[1]}), {v[2]})";
            }
        }
        Report(Rules.NoNative, at, call.TargetMethod.ToDisplayString());
        return "0";
    }

    private static string Template(string code, List<string> args, string? instance, string? type) {
        if (!code.Contains("{") && !code.Contains("(")) return $"{code}({string.Join(", ", args)})";
        var text = new StringBuilder(code);
        for (var i = 0; i < args.Count; i++) text.Replace("{" + i + "}", args[i]);
        if (instance != null) text.Replace("{this}", instance);
        if (type != null) text.Replace("{T0}", type);
        return text.ToString();
    }

    private string Lambda(IAnonymousFunctionOperation lambda, Location at) {
        var symbol = lambda.Symbol;
        var owner = symbol.ContainingType.Name;
        var name = GlobalName(symbol, owner + "_lambda");
        if (!emitted.Add(symbol)) return name;
        StartBody();
        var parameters = symbol.Parameters.Select(p => ParameterType(p, at) + " " + LocalName(p)).ToList();
        if (debug) foreach (var p in symbol.Parameters) DebugVariable(LocalName(p), p.Name, (p.RefKind != RefKind.None ? "&" : "") + DebugType(p.Type), null);
        Statement(lambda.Body);
        MarkEnd(lambda.Syntax);
        if (debug) code.Insert(0, $"    /*@vars {name}*/\n");
        DebugFunction(symbol, name, lambda.Syntax.GetLocation(), lambda.Syntax);
        var signature = $"{ReturnType(symbol, at)} {name}({(parameters.Count == 0 ? "void" : string.Join(", ", parameters))})";
        prototypes.Append(signature).Append(";\n");
        functions.Append(signature).Append(" {\n").Append(FinishBody()).Append("}\n\n");
        return name;
    }

    /// <summary>Expands a string into a printf format and its arguments.</summary>
    private IEnumerable<string> Format(IOperation value) {
        var op = Unwrap(value);
        var at = value.Syntax.GetLocation();
        if (value.ConstantValue is { HasValue: true, Value: string s }) return new[] { Quote(s, at, format: true) };
        if (op is not IInterpolatedStringOperation text) return new[] { "\"%s\"", Expression(op) };
        var format = new StringBuilder();
        var args = new List<string>();
        foreach (var part in text.Parts) {
            if (part is IInterpolatedStringTextOperation { Text.ConstantValue.Value: string literal }) { format.Append(Strip2(Quote(literal, at, format: true))); continue; }
            if (part is not IInterpolationOperation hole) continue;
            var spec = (hole.FormatString?.ConstantValue.Value ?? (hole.FormatString as ILiteralOperation)?.ConstantValue.Value) as string ?? "";
            var width = hole.Alignment?.ConstantValue.Value is int w ? w.ToString(CultureInfo.InvariantCulture) : "";
            var e = hole.Expression;
            var holeAt = e.Syntax.GetLocation();
            if (e.ConstantValue is { HasValue: true, Value: string c }) { format.Append('%').Append(width).Append('s'); args.Add(Quote(c, holeAt, false)); continue; }
            if (e.Type?.SpecialType == SpecialType.System_String) { format.Append('%').Append(width).Append('s'); args.Add(Expression(e)); continue; }
            if (e.Type?.SpecialType == SpecialType.System_Char) { format.Append('%').Append(width).Append('c'); args.Add($"(s16){Expression(e)}"); continue; }
            if (e.Type is not { IsValueType: true } || IsStruct(e.Type) || e.Type.SpecialType == SpecialType.System_Boolean) { NotSupported(holeAt, $"Formatting a '{e.Type?.Name}' as text", "Format numbers, characters or strings."); continue; }
            var kind = Meaning(e);
            var wide = kind >= Num.S32;
            var signed = kind is Num.S16 or Num.S32;
            if (spec.Length > 0 && spec[0] is 'D' or 'd' or 'X' or 'x' && (spec.Length == 1 || int.TryParse(spec.Substring(1), out _))) {
                if (spec.Length > 1) width = "0" + spec.Substring(1);
                format.Append('%').Append(width).Append(wide ? "l" : "").Append(spec[0] is 'X' ? "X" : spec[0] is 'x' ? "x" : signed ? "d" : "u");
            } else {
                if (spec.Length > 0) NotSupported(holeAt, $"Format '{spec}'", "Use D or X with a number of digits.");
                format.Append('%').Append(width).Append(wide ? "l" : "").Append(signed ? "d" : "u");
            }
            args.Add($"({(wide ? signed ? "s32" : "u32" : signed ? "s16" : "u16")}){Expression(e)}");
        }
        return new[] { "\"" + format + "\"" }.Concat(args);
        static string Strip2(string quoted) => quoted.Substring(1, quoted.Length - 2);
    }

    // ---------------------------------------------------------------- patterns

    /// <summary>Makes a value usable several times: a name, preceded by an assignment if needed.</summary>
    private (string Prefix, string Name) Once(IOperation value) {
        var text = Expression(value);
        if (Unwrap(value) is ILocalReferenceOperation or IParameterReferenceOperation or IFieldReferenceOperation { Instance: null }) return ("", text);
        var name = Temporary(value.Type!, value.Syntax.GetLocation());
        return ($"{name} = {text}, ", name);
    }

    private string Pattern(string value, IPatternOperation pattern, bool signed) {
        switch (pattern) {
            case IConstantPatternOperation c: return $"({value} == {Constant(c.Value)})";
            case IRelationalPatternOperation r:
                var symbol = r.OperatorKind switch { BinaryOperatorKind.LessThan => "<", BinaryOperatorKind.LessThanOrEqual => "<=", BinaryOperatorKind.GreaterThan => ">", _ => ">=" };
                return $"({value} {symbol} {Constant(r.Value)})";
            case INegatedPatternOperation n: return $"(!{Pattern(value, n.Pattern, signed)})";
            case IBinaryPatternOperation b: return $"({Pattern(value, b.LeftPattern, signed)} {(b.OperatorKind == BinaryOperatorKind.Or ? "||" : "&&")} {Pattern(value, b.RightPattern, signed)})";
            case IDiscardPatternOperation: return "1";
        }
        NotSupported(pattern.Syntax.GetLocation(), "This pattern", "Use constants, <, >, and, or, not.");
        return "0";
    }

    private string SwitchExpression(ISwitchExpressionOperation s, Location at) {
        if (IsStruct(s.Type)) { NotSupported(at, "A switch expression that produces a struct"); return "0"; }
        var (prefix, name) = Once(s.Value);
        var text = new StringBuilder("(").Append(prefix);
        var meaning = Meaning(s);
        for (var i = 0; i < s.Arms.Length; i++) {
            var arm = s.Arms[i];
            var value = Signed(arm.Value, meaning);
            if (i == s.Arms.Length - 1 || (arm.Pattern is IDiscardPatternOperation && arm.Guard == null)) { text.Append(value); break; }
            var test = Pattern(name, arm.Pattern, Meaning(s.Value) == Num.S16);
            if (arm.Guard != null) test = $"({test} && {Expression(arm.Guard)})";
            text.Append(test).Append(" ? ").Append(value).Append(" : ");
        }
        return text.Append(')').ToString();
    }
}
