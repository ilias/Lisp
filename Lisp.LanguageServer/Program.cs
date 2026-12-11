using Lisp;
using Lisp.LanguageServer;

var baseDirectory = AppContext.BaseDirectory;
var initPath = Path.Combine(baseDirectory, "init.ss");
var libraryPath = Path.Combine(baseDirectory, "lib");

var host = new InterpreterHost(new InterpreterHostOptions
{
    PrimitiveProfile = "full",
    InitPath = initPath,
    LibraryPaths = [libraryPath],
    Output = TextWriter.Null,
    Error = TextWriter.Null,
    DiagnosticOutput = TextWriter.Null
});

var server = new LspServer(new LanguageService(host));
await server.RunAsync(Console.OpenStandardInput(), Console.OpenStandardOutput());
