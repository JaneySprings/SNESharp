using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Snes.Roslyn;

/// <summary>
/// Translates a subset of C# to C for 816-tcc. Works on Roslyn's operation tree, so overloads, constants, default
/// arguments and implicit conversions are already resolved. Only code reachable from Main is emitted.
/// This file holds declarations; Translator.Body.cs holds statements and expressions.
/// </summary>
internal sealed partial class Translator {
    private readonly Compilation compilation;
    private readonly CancellationToken cancellation;
    private readonly Action<Diagnostic> report;
    private readonly Func<SyntaxTree, SemanticModel> getModel;

    private readonly Dictionary<ISymbol, string> globalNames = new(SymbolEqualityComparer.Default);
    private readonly HashSet<string> usedGlobalNames = new(CKeywords);
    private readonly Queue<IMethodSymbol> pending = new();
    private readonly HashSet<ISymbol> emitted = new(SymbolEqualityComparer.Default);

    private readonly StringBuilder types = new();
    private readonly StringBuilder externs = new();
    private readonly StringBuilder prototypes = new();
    private readonly StringBuilder globals = new();
    private readonly StringBuilder functions = new();
    private readonly List<(IFieldSymbol Field, IOperation Value)> staticInits = new();

    // Everything snes.h, the C library and the compiler already claim and that a C# name could collide with.
    private static readonly string[] CKeywords = {
        "auto", "break", "case", "char", "const", "continue", "default", "do", "double", "else", "enum", "extern", "float", "for",
        "goto", "if", "inline", "int", "long", "register", "restrict", "return", "short", "signed", "sizeof", "static", "struct",
        "switch", "typedef", "union", "unsigned", "void", "volatile", "while", "asm", "typeof", "main", "self",
        "u8", "s8", "u16", "s16", "u32", "s32", "bool", "true", "false", "TRUE", "FALSE", "NULL", "BIT", "VoidFn", "fx16",
        "rand", "srand", "memcpy", "memset", "strlen", "printf", "sprintf", "malloc", "free", "abs",
    };

    public Translator(Compilation compilation, Action<Diagnostic> report, CancellationToken cancellation, Func<SyntaxTree, SemanticModel>? getModel = null, bool debug = false, bool checkOnly = false) {
        this.debug = debug;
        this.checkOnly = checkOnly;
        this.compilation = compilation;
        this.report = report;
        this.cancellation = cancellation;
        this.getModel = getModel ?? (tree => compilation.GetSemanticModel(tree));
    }

    // ---------------------------------------------------------------- entry points

    /// <summary>Translates the whole program reachable from Main.</summary>
    public string? TranslateProgram() {
        var main = compilation.GetEntryPoint(cancellation);
        if (main == null || !main.ReturnsVoid) {
            Report(Rules.NoMain, main?.Locations.FirstOrDefault());
            return null;
        }
        var mainName = MethodName(main);
        while (pending.Count > 0) {
            cancellation.ThrowIfCancellationRequested();
            EmitMethod(pending.Dequeue());
            // Initializers of newly reached static fields can reach more methods.
            if (pending.Count == 0) EmitStaticInit();
        }
        EmitStaticInit();

        var output = new StringBuilder();
        output.Append("/* Generated from C# by Snes.Roslyn. Do not edit: changes are overwritten by the next build. */\n");
        output.Append("#include \"snes_rt.h\"\n\n");
        output.Append(types).Append('\n').Append(externs).Append('\n').Append(prototypes).Append('\n').Append(globals).Append('\n').Append(functions);
        for (var i = 0; i < staticInitParts.Count; i++)
            output.Append("void program_init").Append(i).Append("(void) {\n").Append(staticInitParts[i]).Append("}\n\n");
        output.Append("int main(void) {\n    rt_clear_ram();\n");
        for (var i = staticInitParts.Count - 1; i >= 0; i--) output.Append("    program_init").Append(i).Append("();\n");
        output.Append("    ").Append(mainName).Append("();\n    while (1) { WaitForVBlank(); }\n    return 0;\n}\n");
        if (debug) output.Append(DebugMarker).Append(debugTypeInfo).Append(debugInfo);
        return output.ToString();
    }

    /// <summary>Translates one member only to report problems in it. Used by the analyzer while typing.</summary>
    public void CheckMember(SyntaxNode member) {
        var model = getModel(member.SyntaxTree);
        switch (member) {
            case FieldDeclarationSyntax field:
                foreach (var variable in field.Declaration.Variables)
                    if (model.GetDeclaredSymbol(variable, cancellation) is IFieldSymbol symbol) CheckField(symbol);
                break;
            case BaseMethodDeclarationSyntax method when model.GetDeclaredSymbol(method, cancellation) is IMethodSymbol symbol:
                CheckMethod(symbol);
                break;
            case BasePropertyDeclarationSyntax property when model.GetDeclaredSymbol(property, cancellation) is IPropertySymbol symbol:
                if (NativeCode(symbol) != null || IsAuto(symbol)) break;
                if (symbol.GetMethod != null) CheckMethod(symbol.GetMethod);
                if (symbol.SetMethod != null) CheckMethod(symbol.SetMethod);
                break;
            case BaseTypeDeclarationSyntax type when model.GetDeclaredSymbol(type, cancellation) is INamedTypeSymbol symbol:
                if (symbol.TypeKind == TypeKind.Class && !symbol.IsStatic && !InheritsAttribute(symbol) && !IsProgram(symbol))
                    NotSupported(type.Identifier.GetLocation(), $"Class '{symbol.Name}'", "There is no garbage-collected heap. Use a struct for data and a static class for code.");
                else if (symbol.TypeKind == TypeKind.Interface)
                    NotSupported(type.Identifier.GetLocation(), $"Interface '{symbol.Name}'", "There is no virtual dispatch. Use a delegate field for replaceable behaviour.");
                break;
        }
    }

    private static bool InheritsAttribute(INamedTypeSymbol type) {
        for (var t = type.BaseType; t != null; t = t.BaseType) if (t.Name == "Attribute") return true;
        return false;
    }

    private void CheckMethod(IMethodSymbol method) {
        if (NativeCode(method) == null && Supported(method.ContainingType)) EmitMethod(method);
    }

    private void CheckField(IFieldSymbol field) {
        if (field.IsConst || NativeCode(field) != null || !Supported(field.ContainingType)) return;
        if (field.IsStatic) { FieldName(field, field.Locations[0]); EmitStaticInit(); }
        else {
            CType(field.Type, field.Locations[0]);
            if (field.GetAttributes().Any(a => a.AttributeClass?.Name == "RamAttribute")) Report(Rules.NotSupported, field.Locations[0], "[Ram] on a field that is not static", "Put it on the static field that holds the struct.");
        }
    }

    /// <summary>Checks a file with top-level statements.</summary>
    public void CheckTopLevelStatements() {
        if (compilation.GetEntryPoint(cancellation) is { ReturnsVoid: true } main) EmitMethod(main);
    }

    /// <summary>Static classes and structs, and the class with Main, which templates do not declare as static.</summary>
    private bool Supported(INamedTypeSymbol? type) => type != null && (type.IsStatic || type.TypeKind == TypeKind.Struct || IsProgram(type));

    private bool IsProgram(INamedTypeSymbol type) => SymbolEqualityComparer.Default.Equals(type, compilation.GetEntryPoint(cancellation)?.ContainingType);

    private bool IsEntryPoint(ISymbol? method) => method != null && SymbolEqualityComparer.Default.Equals(method, compilation.GetEntryPoint(cancellation));

    /// <summary>
    /// Variables of Main that local functions or lambdas use. Main runs once, so they can simply become global variables.
    /// </summary>
    private HashSet<ISymbol> SharedVariables => sharedVariables ??= FindSharedVariables();
    private HashSet<ISymbol>? sharedVariables;

    private HashSet<ISymbol> FindSharedVariables() {
        var result = new HashSet<ISymbol>(SymbolEqualityComparer.Default);
        var main = compilation.GetEntryPoint(cancellation);
        if (main?.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax(cancellation) is not { } syntax) return result;
        var model = getModel(syntax.SyntaxTree);
        foreach (var function in syntax.DescendantNodes(n => n is not BaseTypeDeclarationSyntax).Where(n => n is LocalFunctionStatementSyntax or AnonymousFunctionExpressionSyntax))
            foreach (var name in function.DescendantNodes().OfType<IdentifierNameSyntax>())
                if (model.GetSymbolInfo(name, cancellation).Symbol is ILocalSymbol { IsConst: false } local && IsEntryPoint(local.ContainingSymbol)) result.Add(local);
        return result;
    }

    // ---------------------------------------------------------------- diagnostics

    private void Report(DiagnosticDescriptor rule, Location? location, params object[] args) => report(Diagnostic.Create(rule, location ?? Location.None, args));

    private void NotSupported(Location? location, string what, string hint = "") => Report(Rules.NotSupported, location, what, hint);

    // ---------------------------------------------------------------- names

    private static string? AttributeText(ISymbol symbol, string attribute) => symbol.GetAttributes()
        .FirstOrDefault(a => a.AttributeClass?.Name == attribute && a.AttributeClass.ContainingNamespace?.Name == "Snes")?
        .ConstructorArguments.FirstOrDefault().Value as string;

    /// <summary>Passes [Ram] on to snesc, which places the variables.</summary>
    private void PlaceInRam(IFieldSymbol field, string name, ArrayStorage? storage, Location at) {
        var attribute = field.GetAttributes().FirstOrDefault(a => a.AttributeClass?.Name == "RamAttribute" && a.AttributeClass.ContainingNamespace?.Name == "Snes");
        if (attribute == null || attribute.ConstructorArguments.FirstOrDefault().Value is not byte area) return;
        if (storage != null && IsRom(field, storage)) Report(Rules.ArrayProblem, at, $"'{field.Name}' is in the ROM, because it is 'readonly' and has values. Remove [Ram], or 'readonly'");
        else if (storage is { HasValues: true }) {
            if (area == 0) Report(Rules.ArrayProblem, at, $"'{field.Name}' has initial values, and such arrays are always in RamArea.Large. Fill it in a method instead");
        } else globals.Append($"/*@ram {name} {(area == 0 ? "Fast" : "Large")}*/\n");
    }

    private static string? NativeCode(ISymbol symbol) => AttributeText(symbol, "NativeAttribute");

    private string GlobalName(ISymbol symbol, string preferred) {
        if (globalNames.TryGetValue(symbol, out var name)) return name;
        name = Ascii(preferred);
        for (var i = 2; !usedGlobalNames.Add(name); i++) name = Ascii(preferred) + "_" + i;
        return globalNames[symbol] = name;
    }

    private static string Ascii(string name) {
        var text = new StringBuilder();
        foreach (var c in name) text.Append(c < 128 && (char.IsLetterOrDigit(c) || c == '_') ? c.ToString() : "_" + ((int)c).ToString("x"));
        return text.ToString();
    }

    private string MethodName(IMethodSymbol method) {
        var prefix = method.ContainingType.Name + "_";
        var name = GlobalName(method, method.MethodKind switch {
            MethodKind.Constructor => prefix + "new",
            MethodKind.PropertyGet => prefix + "get_" + Ascii(method.AssociatedSymbol!.Name),
            MethodKind.PropertySet => prefix + "set_" + Ascii(method.AssociatedSymbol!.Name),
            _ => prefix + (IsEntryPoint(method) ? "Main" : Ascii(method.Name)),
        });
        if (emitted.Add(method)) pending.Enqueue(method);
        return name;
    }

    private static string FieldCName(ISymbol field) => Array.IndexOf(CKeywords, field.Name) >= 0 ? field.Name + "_" : Ascii(field.Name);

    // ---------------------------------------------------------------- types

    /// <summary>The C type of a C# type, emitting struct and delegate definitions on first use.</summary>
    private string CType(ITypeSymbol type, Location? location) {
        switch (type.SpecialType) {
            case SpecialType.System_Void: return "void";
            case SpecialType.System_Byte: case SpecialType.System_Boolean: case SpecialType.System_Char: return "u8";
            case SpecialType.System_SByte: return "s8";
            case SpecialType.System_Int16: case SpecialType.System_Int32: return "s16";
            case SpecialType.System_UInt16: case SpecialType.System_UInt32: return "u16";
            case SpecialType.System_Int64: return "s32";
            case SpecialType.System_UInt64: return "u32";
            case SpecialType.System_String: return "char *";
            case SpecialType.System_Single: case SpecialType.System_Double: case SpecialType.System_Decimal:
                Report(Rules.TypeNotSupported, location, type.ToDisplayString(), "There is no floating point hardware. Use fixed point numbers, see the engine's Fixed class.");
                return "s16";
        }
        switch (type) {
            case IArrayTypeSymbol { Rank: 1 } array:
                return CType(array.ElementType, location) + " *";
            case INamedTypeSymbol { TypeKind: TypeKind.Enum } e:
                return CType(e.EnumUnderlyingType!, location);
            case INamedTypeSymbol { TypeKind: TypeKind.Delegate, DelegateInvokeMethod: { } invoke } d when !d.IsGenericType || d.Name is "Action" or "Func":
                return DelegateType(d, invoke, location);
            case INamedTypeSymbol { TypeKind: TypeKind.Struct, IsGenericType: false, IsTupleType: false } s:
                if (AttributeText(s, "NativeTypeAttribute") is { } native) return native;
                if (s.ContainingNamespace?.Name == "System" && !s.Locations.Any(l => l.IsInSource)) break;
                return StructType(s, location);
            case IErrorTypeSymbol: return "s16"; // the C# compiler has already complained
        }
        Report(Rules.TypeNotSupported, location, type.ToDisplayString(), type.TypeKind == TypeKind.Class
            ? "There is no garbage-collected heap. Use a struct." : "Use byte, short, ushort, int, bool, enums, structs or arrays.");
        return "s16";
    }

    private static bool IsStruct(ITypeSymbol? type) => type is INamedTypeSymbol { TypeKind: TypeKind.Struct, SpecialType: SpecialType.None } s
        && AttributeText(s, "NativeTypeAttribute") == null;

    private static IEnumerable<ISymbol> StructFields(INamedTypeSymbol type) => type.GetMembers().OfType<IFieldSymbol>()
        .Where(f => !f.IsStatic && !f.IsConst).Select(f => f.AssociatedSymbol ?? f);

    private static ITypeSymbol TypeOf(ISymbol member) => member is IPropertySymbol p ? p.Type : ((IFieldSymbol)member).Type;

    private string StructType(INamedTypeSymbol type, Location? location) {
        var name = GlobalName(type, type.Name);
        if (!emitted.Add(type)) return name;
        var body = new StringBuilder("typedef struct {\n");
        var any = false;
        foreach (var field in StructFields(type)) {
            var fieldType = TypeOf(field);
            var at = field.Locations.FirstOrDefault(l => l.IsInSource) ?? location;
            body.Append("    ").Append(CType(fieldType, at)).Append(' ').Append(FieldCName(field)).Append(";\n");
            any = true;
        }
        if (!any) body.Append("    u8 empty;\n");
        types.Append(body).Append("} ").Append(name).Append(";\n"); // after the types of its fields
        return name;
    }

    private string DelegateType(INamedTypeSymbol type, IMethodSymbol invoke, Location? location) {
        var key = type.IsGenericType ? type.Name + string.Concat(type.TypeArguments.Select(t => "_" + t.Name)) : type.Name;
        var name = GlobalName(type, "fn_" + key);
        if (!emitted.Add(type)) return name;
        var parameters = invoke.Parameters.Length == 0 ? "void" : string.Join(", ", invoke.Parameters.Select(p => ParameterType(p, location)));
        types.Append($"typedef {ReturnType(invoke, location)} (*{name})({parameters});\n");
        return name;
    }

    private string ParameterType(IParameterSymbol parameter, Location? location) {
        var type = CType(parameter.Type, location);
        if (parameter.RefKind != RefKind.None) return type + " *";
        if (IsStruct(parameter.Type))
            Report(Rules.StructUsage, parameter.Locations.FirstOrDefault(l => l.IsInSource) ?? location, $"Struct parameter '{parameter.Name}' must be 'in' or 'ref': copying structs is slow on the SNES");
        return type;
    }

    private string ReturnType(IMethodSymbol method, Location? location) {
        if (method.MethodKind == MethodKind.Constructor || method.ReturnsVoid) return "void";
        var type = CType(method.ReturnType, location);
        if (method.ReturnsByRef || method.ReturnsByRefReadonly) return type + " *";
        if (IsStruct(method.ReturnType))
            Report(Rules.StructUsage, location, $"'{method.Name}' cannot return a struct. Use an 'out' parameter.");
        return type;
    }

    // ---------------------------------------------------------------- static fields

    private sealed class ArrayStorage(ITypeSymbol elementType, int[] lengths, IArrayInitializerOperation? initializer, ImmutableArray<IOperation> elements) {
        public readonly ITypeSymbol ElementType = elementType;
        public readonly int[] Lengths = lengths;
        public readonly IArrayInitializerOperation? Initializer = initializer;
        public readonly ImmutableArray<IOperation> Elements = elements; // from a collection expression
        public bool HasValues => Initializer != null || !Elements.IsDefault;
        public int Total => Lengths.Aggregate(1, (a, b) => a * b);
    }

    private readonly Dictionary<IFieldSymbol, ArrayStorage?> storages = new(SymbolEqualityComparer.Default);

    private IOperation? InitializerOf(IFieldSymbol field) {
        if (field.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax(cancellation) is not VariableDeclaratorSyntax { Initializer: { } init }) return null;
        // The clause, not its value: only the clause includes an implicit conversion to the field's type.
        return (getModel(init.SyntaxTree).GetOperation(init, cancellation) as ISymbolInitializerOperation)?.Value;
    }

    /// <summary>A static array field created in its initializer owns memory. Other array fields are pointers and return null.</summary>
    private ArrayStorage? StorageOf(IFieldSymbol field) {
        if (storages.TryGetValue(field, out var storage)) return storage;
        if (field.IsStatic && field.Type is IArrayTypeSymbol array && NativeCode(field) == null && InitializerOf(field) is { } value)
            storage = CreateStorage(array, Unwrap(value), field.Locations.FirstOrDefault());
        return storages[field] = storage;
    }

    private static IOperation Unwrap(IOperation op) {
        while (op is IConversionOperation { IsImplicit: true } c) op = c.Operand;
        return op;
    }

    private ArrayStorage? CreateStorage(IArrayTypeSymbol array, IOperation value, Location? location) {
        if (value is IArrayCreationOperation creation) {
            var lengths = new int[creation.DimensionSizes.Length];
            for (var i = 0; i < lengths.Length; i++) {
                if (creation.DimensionSizes[i].ConstantValue is { HasValue: true, Value: { } size }) lengths[i] = Convert.ToInt32(size, CultureInfo.InvariantCulture);
                else Report(Rules.ArrayProblem, creation.DimensionSizes[i].Syntax.GetLocation(), "The length of an array must be a constant");
            }
            if (lengths.Any(n => n <= 0)) { Report(Rules.ArrayProblem, location, "An array must have at least one element"); lengths = lengths.Select(n => Math.Max(n, 1)).ToArray(); }
            return new ArrayStorage(array.ElementType, lengths, creation.Initializer, default);
        }
        if (value is IArrayInitializerOperation bare) { // static byte[] x = { 1, 2 };
            var lengths = new int[array.Rank];
            IOperation? level = bare;
            for (var i = 0; i < lengths.Length; i++) {
                var values = (level as IArrayInitializerOperation)?.ElementValues ?? ImmutableArray<IOperation>.Empty;
                if (values.Length == 0) Report(Rules.ArrayProblem, location, "An array must have at least one element");
                lengths[i] = Math.Max(1, values.Length);
                level = values.FirstOrDefault();
            }
            return new ArrayStorage(array.ElementType, lengths, bare, default);
        }
        if (value is ICollectionExpressionOperation list) {
            if (list.Elements.Length == 0) Report(Rules.ArrayProblem, location, "An array must have at least one element");
            return new ArrayStorage(array.ElementType, new[] { Math.Max(1, list.Elements.Length) }, null, list.Elements);
        }
        return null;
    }

    private static bool IsRom(IFieldSymbol field, ArrayStorage storage) => field.IsReadOnly && storage.HasValues;

    private string FieldName(IFieldSymbol field, Location? location) {
        if (NativeCode(field) is { } native) {
            // Assets are structs defined by the build tool, so C needs a declaration for them.
            if (IsStruct(field.Type) && emitted.Add(field)) externs.Append($"extern {CType(field.Type, location)} {native};\n");
            if (field.Type.Name == "RomData" && field.ContainingType.Name == "Assets" && emitted.Add(field)) externs.Append($"extern char {native}[];\n");
            return native;
        }
        if (!field.Locations.Any(l => l.IsInSource)) { Report(Rules.NoNative, location, field.ToDisplayString()); return "0"; }
        var name = GlobalName(field, field.ContainingType.Name + "_" + field.Name);
        if (!emitted.Add(field)) return name;
        var at = field.Locations[0];

        if (field.Type is IArrayTypeSymbol array) {
            if (StorageOf(field) is { } storage) { EmitArray(field, name, storage, at); PlaceInRam(field, name, storage, at); DebugStatic(field, name, field.Type, field.ContainingType.Name); return name; }
            if (array.Rank != 1) Report(Rules.ArrayProblem, at, "A multi-dimensional array must be created in its declaration");
        } else if (!Supported(field.ContainingType)) {
            NotSupported(at, $"Static field of class '{field.ContainingType.Name}'", "Make the class static.");
        }
        globals.Append($"{CType(field.Type, at)} {name};\n");
        PlaceInRam(field, name, null, at);
        DebugStatic(field, name, field.Type, field.ContainingType.Name);
        if (InitializerOf(field) is { } init) staticInits.Add((field, init));
        return name;
    }

    private void EmitArray(IFieldSymbol field, string name, ArrayStorage storage, Location at) {
        var rom = IsRom(field, storage);
        var element = CType(storage.ElementType, at);
        var line = new StringBuilder();
        if (rom) line.Append("const ");
        line.Append(element).Append(' ').Append(name);
        foreach (var n in storage.Lengths) line.Append('[').Append(n).Append(']');
        if (storage.HasValues) {
            line.Append(" = ");
            if (storage.Initializer != null) AppendInitializer(line, storage.Initializer, 0);
            else AppendValues(line, storage.Elements, 0);
        }
        // Initializers may have emitted other arrays they point to, so this is appended last.
        globals.Append(line).Append(";\n");
        if ((long)storage.Total * ElementSize(storage.ElementType) > 32768)
            Report(Rules.ArrayProblem, at, $"'{field.Name}' is larger than 32 KB, the size of a memory bank. Split it.");
    }

    private static int ElementSize(ITypeSymbol type) => type.SpecialType switch {
        SpecialType.System_Byte or SpecialType.System_SByte or SpecialType.System_Boolean or SpecialType.System_Char => 1,
        SpecialType.System_Int64 or SpecialType.System_UInt64 or SpecialType.System_String => 4,
        _ when type is INamedTypeSymbol { TypeKind: TypeKind.Enum } e => ElementSize(e.EnumUnderlyingType!),
        _ when type is IArrayTypeSymbol => 4,
        _ when IsStruct(type) => StructFields((INamedTypeSymbol)type).Sum(f => ElementSize(TypeOf(f))),
        _ => 2,
    };

    private void AppendInitializer(StringBuilder text, IArrayInitializerOperation init, int depth) => AppendValues(text, init.ElementValues, depth);

    private void AppendValues(StringBuilder text, ImmutableArray<IOperation> values, int depth) {
        text.Append('{');
        for (var i = 0; i < values.Length; i++) {
            if (i > 0) text.Append(',');
            if (i > 0 && i % 32 == 0) text.Append('\n');
            if (values[i] is IArrayInitializerOperation nested) AppendInitializer(text, nested, depth + 1);
            else text.Append(StaticValue(values[i]));
        }
        text.Append('}');
    }

    /// <summary>A value that C can compute at compile time.</summary>
    private string StaticValue(IOperation value) {
        var op = Unwrap(value);
        if (value.ConstantValue.HasValue && op.Type?.SpecialType != SpecialType.System_String) return Constant(value);
        switch (op) {
            case ILiteralOperation or IFieldReferenceOperation { ConstantValue.HasValue: true }: return Constant(op);
            case IDefaultValueOperation when !IsStruct(op.Type): return "0";
            case IFieldReferenceOperation { Field: { IsStatic: true, Type: IArrayTypeSymbol } f }: return $"({CType(f.Type, op.Syntax.GetLocation())})" + FieldName(f, op.Syntax.GetLocation());
            case IDelegateCreationOperation { Target: IMethodReferenceOperation { Method: { IsStatic: true } or { MethodKind: MethodKind.LocalFunction } } m }: return MethodName(m.Method);
            case IInvocationOperation call when NativeCode(call.TargetMethod)?.Contains("{") == true && call.Arguments.All(a => a.Value.ConstantValue.HasValue):
                return Expression(call); // e.g. Color.Rgb(1, 2, 3)
            case IObjectCreationOperation { Type: INamedTypeSymbol type } creation when IsStruct(type) && creation.Arguments.Length == 0:
                var assigned = creation.Initializer?.Initializers.OfType<ISimpleAssignmentOperation>()
                    .ToDictionary(a => MemberOf(a.Target)!, a => a.Value, SymbolEqualityComparer.Default);
                return "{" + string.Join(",", StructFields(type).Select(f =>
                    assigned != null && assigned.TryGetValue(f, out var v) ? StaticValue(v) : IsStruct(TypeOf(f)) ? "{0}" : "0")) + "}";
        }
        Report(Rules.ArrayProblem, value.Syntax.GetLocation(), "Initial array values must be constants, other static arrays, static methods or 'new T { Field = constant }'");
        return "0";
    }

    private static ISymbol? MemberOf(IOperation target) => target switch {
        IFieldReferenceOperation f => f.Field, IPropertyReferenceOperation p => p.Property, _ => null,
    };

    private readonly List<string> staticInitParts = new();

    private void EmitStaticInit() {
        if (staticInits.Count == 0) return;
        var inits = staticInits.ToArray();
        staticInits.Clear();
        StartBody();
        foreach (var (field, value) in inits) AssignNew(globalNames[field], value, fresh: true);
        staticInitParts.Add(FinishBody());
    }

    // ---------------------------------------------------------------- methods

    private static bool IsAuto(IPropertySymbol property) => property.ContainingType.GetMembers().OfType<IFieldSymbol>()
        .Any(f => SymbolEqualityComparer.Default.Equals(f.AssociatedSymbol, property));

    private void EmitMethod(IMethodSymbol method) {
        var location = method.Locations.FirstOrDefault(l => l.IsInSource);
        var syntax = method.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax(cancellation);
        emitted.Add(method);
        var name = MethodName(method);
        if (syntax == null || location == null) { Report(Rules.NoNative, null, method.ToDisplayString()); return; }
        if (method.IsGenericMethod) { NotSupported(location, $"Generic method '{method.Name}'", "Write one method per type."); return; }
        if (method.MethodKind == MethodKind.StaticConstructor) { NotSupported(location, "A static constructor", "Use field initializers or call an init method from Main."); return; }
        if (method.IsAsync) { NotSupported(location, "An async method"); return; }

        var body = getModel(syntax.SyntaxTree).GetOperation(syntax, cancellation);
        FindUnreadLocals(body);
        StartBody();
        var parameters = new List<string>();
        if (!method.IsStatic && method.MethodKind != MethodKind.LocalFunction) {
            parameters.Add(CType(method.ContainingType, location) + " *self");
            if (debug) DebugVariable("self", "this", "&" + DebugType(method.ContainingType), null);
        }
        if (!IsEntryPoint(method)) foreach (var p in method.Parameters) {
            parameters.Add(ParameterType(p, location) + " " + LocalName(p));
            if (debug) DebugVariable(LocalName(p), p.Name, (p.RefKind != RefKind.None ? "&" : "") + DebugType(p.Type), null);
        }
        var signature = $"{ReturnType(method, location)} {name}({(parameters.Count == 0 ? "void" : string.Join(", ", parameters))})";
        prototypes.Append(signature).Append(";\n");

        switch (body) {
            case IMethodBodyBaseOperation m:
                if (m is IConstructorBodyOperation) ZeroFields("(*self)", method.ContainingType, null);
                if (m is IConstructorBodyOperation { Initializer: IExpressionStatementOperation { Operation: IInvocationOperation { TargetMethod.Parameters.Length: > 0 } chained } }) Statement((IOperation)chained.Parent!);
                if (m.BlockBody != null) Statement(m.BlockBody);
                if (m.ExpressionBody != null) Statement(m.ExpressionBody);
                break;
            case ILocalFunctionOperation { Body: { } local }: Statement(local); break;
            case IBlockOperation block: Statement(block); break; // expression-bodied property
            case null when syntax is ArrowExpressionClauseSyntax arrow && getModel(arrow.SyntaxTree).GetOperation(arrow.Expression, cancellation) is { } value:
                Mark(arrow.Expression);
                Line("return " + Expression(value) + ";"); break;
            default:
                Report(Rules.NoNative, location, method.ToDisplayString()); break;
        }
        MarkEnd(syntax);
        if (debug) code.Insert(0, $"    /*@vars {name}*/\n");
        DebugFunction(method, name, location, syntax);
        var position = location.GetLineSpan();
        functions.Append($"/* {System.IO.Path.GetFileName(position.Path)}:{position.StartLinePosition.Line + 1} */\n")
            .Append(signature).Append(" {\n").Append(FinishBody()).Append("}\n\n");
    }
}
