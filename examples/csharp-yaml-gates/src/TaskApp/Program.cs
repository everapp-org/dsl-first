using Everapp.TaskApp.Tools;

namespace Everapp.TaskApp;

public static class Program
{
    public static int Main(string[] args)
    {
        string command = args.Length > 0 ? args[0] : "gates";
        string[] rest = args.Length > 1 ? args[1..] : [];
        return command switch
        {
            "gates" => Gates.MainCli(rest),
            "verify-gates" => VerifyGates.MainCli(rest),
            "generate-docs" => GenerateDocs.MainCli(rest),
            _ => throw new ArgumentException($"Unknown command '{command}'. Expected: gates | verify-gates | generate-docs")
        };
    }
}
