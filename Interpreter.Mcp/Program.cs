using System.Diagnostics.CodeAnalysis;
using Esolang.Funge.Interpreter.Mcp;

// stdio entry point: Ctrl+C wiring only, exercised by running the tool
// itself; the server logic it calls is covered through FungeMcpServer.
using var cancellationTokenSource = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cancellationTokenSource.Cancel();
};
return await FungeMcpServer.RunAsync(cancellationTokenSource.Token);

// Merges with the compiler-generated partial Program class that hosts the
// top-level statements above, so the exclusion covers the entry point.
[ExcludeFromCodeCoverage]
static partial class Program
{
}
