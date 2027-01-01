using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Snes.Roslyn;

/// <summary>
/// What the debugger needs to know. Places in the C code are marked with comments: <c>/*@12:5:12:30*/</c> in front of a
/// statement (line and column of its begin and end), <c>/*@vars Name*/</c> at the start of a function. A list of files,
/// functions, variables and types follows after the program. snesc turns both into the debug information of the ROM.
/// </summary>
internal sealed partial class Translator {
    /// <summary>The program ends here, and the list for the debugger begins. One entry in each line, its parts separated by '|'.</summary>
    internal const string DebugMarker = "\n/*@debug*/\n";

    private readonly bool debug;
    private readonly StringBuilder debugInfo = new();
    private readonly Dictionary<string, int> debugFiles = new();
    private readonly HashSet<ISymbol> debugTypes = new(SymbolEqualityComparer.Default);
    private readonly StringBuilder debugTypeInfo = new();
    private StringBuilder debugVariables = new();

    private static FileLinePositionSpan Lines(Location location) => location.GetLineSpan();

    /// <summary>Marks the statement that follows. <paramref name="end"/>: where its first part ends, without a loop's body.</summary>
    private void Mark(SyntaxNode node, SyntaxNode? end = null) {
        if (!debug) return;
        var (from, to) = (Lines(node.GetLocation()).StartLinePosition, Lines((end ?? node).GetLocation()).EndLinePosition);
        Line($"/*@{from.Line + 1}:{from.Character + 1}:{to.Line + 1}:{to.Character + 1}*/");
    }

    /// <summary>Marks the closing brace of a method, where a debugger stops before it returns.</summary>
    private void MarkEnd(SyntaxNode syntax) {
        var block = syntax switch {
            BaseMethodDeclarationSyntax m => m.Body, LocalFunctionStatementSyntax f => f.Body, AccessorDeclarationSyntax a => a.Body,
            AnonymousFunctionExpressionSyntax f => f.Block, _ => null,
        };
        if (!debug || block == null || block.Statements.LastOrDefault() is ReturnStatementSyntax) return;
        var at = Lines(block.CloseBraceToken.GetLocation());
        Line($"/*@{at.StartLinePosition.Line + 1}:{at.StartLinePosition.Character + 1}:{at.EndLinePosition.Line + 1}:{at.EndLinePosition.Character + 1}*/");
    }

    private void DebugVariable(string cName, string name, string type, Location? scope) {
        if (!debug) return;
        var lines = scope == null ? default : Lines(scope);
        debugVariables.Append($"var|{cName}|{name}|{type}|{(scope == null ? 0 : lines.StartLinePosition.Line + 1)}|{(scope == null ? 0 : lines.EndLinePosition.Line + 1)}\n");
    }

    private void DebugLocal(ILocalSymbol local, string cName) {
        if (!debug) return;
        var scope = local.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax(cancellation).AncestorsAndSelf()
            .FirstOrDefault(n => n is BlockSyntax or ForStatementSyntax or ForEachStatementSyntax or SwitchSectionSyntax or MemberDeclarationSyntax and not GlobalStatementSyntax or CompilationUnitSyntax);
        DebugVariable(cName, local.Name, (local.IsRef ? "&" : "") + DebugType(local.Type), scope?.GetLocation());
    }

    private void DebugFunction(IMethodSymbol method, string cName, Location location, SyntaxNode syntax) {
        if (!debug) return;
        var path = Lines(location).Path;
        if (!debugFiles.TryGetValue(path, out var file)) {
            debugFiles[path] = file = debugFiles.Count;
            debugInfo.Append($"file|{path}\n");
        }
        var member = method.MethodKind switch {
            MethodKind.Constructor => method.ContainingType.Name,
            MethodKind.PropertyGet or MethodKind.PropertySet => method.AssociatedSymbol!.Name,
            MethodKind.AnonymousFunction => "(lambda)",
            _ => IsEntryPoint(method) ? "Main" : method.Name,
        };
        debugInfo.Append($"function|{cName}|{method.ContainingType.Name}|{member}|{file}|{Lines(syntax.GetLocation()).StartLinePosition.Line + 1}|{Lines(syntax.GetLocation()).EndLinePosition.Line + 1}\n").Append(debugVariables);
        DebugConstants(method.ContainingType);
    }

    private void DebugConstants(INamedTypeSymbol type) {
        if (!debugTypes.Add(type)) return;
        foreach (var field in type.GetMembers().OfType<IFieldSymbol>())
            if (field is { IsConst: true, HasConstantValue: true, ConstantValue: { } value } && field.Type.TypeKind is TypeKind.Struct or TypeKind.Enum && Number(field.ConstantValue) is { } number)
                debugInfo.Append($"constant|{type.Name}|{field.Name}|{DebugType(field.Type)}|{number}\n");
    }

    private void DebugStatic(ISymbol symbol, string cName, ITypeSymbol type, string owner) {
        if (!debug) return;
        var text = symbol is IFieldSymbol field && StorageOf(field) is { } storage ? $"[{string.Join(",", storage.Lengths)}]{DebugType(storage.ElementType)}" : DebugType(type);
        debugInfo.Append($"static|{cName}|{owner}|{symbol.Name}|{text}\n");
    }

    private static string? Number(object? value) => value switch {
        bool b => b ? "1" : "0", char c => ((int)c).ToString(CultureInfo.InvariantCulture), null or string or float or double or decimal => null,
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture), _ => null,
    };

    /// <summary>
    /// A type as text: a C# keyword, E:name (enum), S:name (struct), F (delegate), ? (unknown), and in front of another type
    /// &amp; (reference), * (array behind a pointer) or [3,4] (array in place).
    /// </summary>
    private string DebugType(ITypeSymbol type) {
        switch (type) {
            case IArrayTypeSymbol array: return "*" + DebugType(array.ElementType);
            case INamedTypeSymbol { TypeKind: TypeKind.Delegate }: return "F";
            case INamedTypeSymbol { TypeKind: TypeKind.Enum } e:
                if (debugTypes.Add(e))
                    debugTypeInfo.Append($"enum|{e.Name}|{DebugType(e.EnumUnderlyingType!)}|{(e.GetAttributes().Any(a => a.AttributeClass?.Name == "FlagsAttribute") ? 1 : 0)}|")
                        .Append(string.Join(",", e.GetMembers().OfType<IFieldSymbol>().Where(f => f.HasConstantValue).Select(f => f.Name + "=" + Number(f.ConstantValue)))).Append('\n');
                return "E:" + e.Name;
            case INamedTypeSymbol s when IsStruct(s):
                var name = StructType(s, null);
                if (emittedDebugStructs.Add(s)) {
                    var fields = string.Concat(StructFields(s).Select(f => $"field|{FieldCName(f)}|{f.Name}|{DebugType(TypeOf(f))}\n"));
                    debugTypeInfo.Append($"struct|{name}|{s.Name}\n").Append(fields);
                }
                return "S:" + name;
        }
        return type.SpecialType switch {
            SpecialType.System_Byte => "byte", SpecialType.System_SByte => "sbyte", SpecialType.System_Boolean => "bool", SpecialType.System_Char => "char",
            SpecialType.System_Int16 => "short", SpecialType.System_UInt16 => "ushort", SpecialType.System_Int32 => "int", SpecialType.System_UInt32 => "uint",
            SpecialType.System_Int64 => "long", SpecialType.System_UInt64 => "ulong", SpecialType.System_String => "string", _ => "?",
        };
    }

    private readonly HashSet<ISymbol> emittedDebugStructs = new(SymbolEqualityComparer.Default);
}
