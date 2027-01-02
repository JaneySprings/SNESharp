using Microsoft.CodeAnalysis;

namespace Snes.Roslyn;

internal static class Rules {
    private const string Category = "SNES";

    private static DiagnosticDescriptor Make(string id, string title, string message, DiagnosticSeverity severity = DiagnosticSeverity.Error) =>
        new(id, title, message, Category, severity, isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor NotSupported = Make("SNES001", "Not supported on the SNES",
        "{0} cannot be compiled for the SNES. {1}");
    public static readonly DiagnosticDescriptor NoNative = Make("SNES002", "No SNES implementation",
        "'{0}' has no SNES implementation. Only the Snes library, [Native] members and your own code can be used. A class library must use the Snes.Sdk package, too.");
    public static readonly DiagnosticDescriptor TypeNotSupported = Make("SNES003", "Type not supported on the SNES",
        "Type '{0}' cannot be used on the SNES. {1}");
    public static readonly DiagnosticDescriptor ConstantTooLarge = Make("SNES004", "Constant does not fit in 16 bits",
        "{0} does not fit: 'int' and 'uint' are 16-bit on the SNES (-32768 to 65535). Use 'long' for a 32-bit value.");
    public static readonly DiagnosticDescriptor ArrayProblem = Make("SNES005", "Array cannot be used this way",
        "{0}");
    public static readonly DiagnosticDescriptor RomWrite = Make("SNES006", "Writing to ROM",
        "'{0}' is a 'static readonly' array with initial values, so it lives in read-only cartridge ROM. Remove 'readonly' to keep it in RAM.");
    public static readonly DiagnosticDescriptor StructUsage = Make("SNES007", "Struct must be used by reference",
        "{0}");
    public static readonly DiagnosticDescriptor NoMain = Make("SNES008", "No entry point",
        "A SNES game needs top-level statements or a 'static void Main()' that returns nothing");
    public static readonly DiagnosticDescriptor WrongTiles = Make("SNES009", "Tiles in the wrong format",
        "'{0}' has tiles of {1}, but '{2}' needs {3}. Change {4} of its SnesTiles item in the project file.");
}
