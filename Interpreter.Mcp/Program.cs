using Esolang.Funge.Interpreter.Mcp;

using var cancellationTokenSource = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cancellationTokenSource.Cancel();
};
return await FungeMcpServer.RunAsync(cancellationTokenSource.Token);
