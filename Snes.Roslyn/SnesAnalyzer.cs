using System.Collections.Generic;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Snes.Roslyn;

/// <summary>Reports C# that cannot be compiled for the SNES, in the editor and in the build.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class SnesAnalyzer : DiagnosticAnalyzer {
    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(
        Rules.NotSupported, Rules.NoNative, Rules.TypeNotSupported, Rules.ConstantTooLarge, Rules.ArrayProblem, Rules.RomWrite, Rules.StructUsage, Rules.NoMain, Rules.WrongTiles);

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context) {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(start => {
            var options = start.Options.AnalyzerConfigOptionsProvider.GlobalOptions;
            if (!SnesGenerator.IsGame(options) && !SnesGenerator.IsLibrary(options)) return;
            start.RegisterSemanticModelAction(Check);
        });
    }

    private static void Check(SemanticModelAnalysisContext context) {
        var tree = context.SemanticModel.SyntaxTree;
        var compilation = context.SemanticModel.Compilation;
        var seen = new HashSet<(string, Location, string)>();
#pragma warning disable RS1030 // initializers of arrays declared in other files are needed too
        var translator = new Translator(compilation, d => {
            // The translator looks into other files for array sizes and struct fields; each file reports its own problems.
            if (d.Location.SourceTree == tree && seen.Add((d.Id, d.Location, d.GetMessage()))) context.ReportDiagnostic(d);
        }, context.CancellationToken, t => t == tree ? context.SemanticModel : compilation.GetSemanticModel(t), checkOnly: true);
#pragma warning restore RS1030
        if (tree.GetRoot(context.CancellationToken) is CompilationUnitSyntax unit && unit.Members.Any(Microsoft.CodeAnalysis.CSharp.SyntaxKind.GlobalStatement)) translator.CheckTopLevelStatements();
        foreach (var node in tree.GetRoot(context.CancellationToken).DescendantNodes(n => n is not BaseMethodDeclarationSyntax))
            if (node is BaseFieldDeclarationSyntax or BaseMethodDeclarationSyntax or BasePropertyDeclarationSyntax or BaseTypeDeclarationSyntax)
                translator.CheckMember(node);
    }
}
