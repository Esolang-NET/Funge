using System.Diagnostics.CodeAnalysis;

namespace Esolang.Funge.Interpreter.Mcp;

// stdio entry point: Ctrl+C wiring only, exercised by running the tool
// itself; the server logic it calls is covered through FungeMcpServer.
[ExcludeFromCodeCoverage]
static class Program
{
    static async Task<int> Main()
    {
        using var cancellationTokenSource = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            cancellationTokenSource.Cancel();
        };
        return await FungeMcpServer.RunAsync(cancellationTokenSource.Token);
    }
}
