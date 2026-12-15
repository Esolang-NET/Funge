using Esolang.Processor;
using System.Runtime.CompilerServices;
using static Esolang.Processor.IOEvent;

namespace Esolang.Funge.Processor;

public sealed partial class FungeProcessor : IEventProcessor
{

    sealed class FungeState
    {
        public int ExitCode;
        public bool Quit;
        public bool SuppressAdvance;
    }

    /// <summary>
    /// Runs the Funge-98 program and returns the process exit code.
    /// The program starts with a single IP at (0,0) moving East.
    /// </summary>
    /// <param name="cancellationToken">Token to cancel execution.</param>
    /// <returns>Exit code: 0 unless the program used <c>q</c>.</returns>
    public async IAsyncEnumerable<IOEvent> RunAsyncEnumerable([EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var ips = new LinkedList<InstructionPointer>();
        ips.AddFirst(new InstructionPointer(_nextIpId++, _stackQuota, _operationBudget));
        var state = new FungeState();

        try
        {
            while (ips.Count > 0 && !state.Quit && !cancellationToken.IsCancellationRequested)
            {
                var node = ips.First;
                while (node is not null && !state.Quit && !cancellationToken.IsCancellationRequested)
                {
                    var nextNode = node.Next;
                    var ip = node.Value;

                    state.SuppressAdvance = false;
                    ip.SuppressAdvanceRequested = false;
                    var cancelled = false;
                    // Manual enumeration: yield is not allowed inside a
                    // try/catch, and single-instruction loops surface
                    // cancellation as OperationCanceledException, which must
                    // be reported the same way as between-instruction
                    // cancellation (normal End event).
                    var enumerator = ExecuteInstructionAsync(ip, ips, node, state, cancellationToken: cancellationToken)
                        .GetAsyncEnumerator(CancellationToken.None); // token already passed to ExecuteInstructionAsync
                    try
                    {
                        while (true)
                        {
                            IOEvent ev;
                            try
                            {
                                if (!await enumerator.MoveNextAsync())
                                    break;
                                ev = enumerator.Current;
                            }
                            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                            {
                                cancelled = true;
                                break;
                            }
                            yield return ev;
                        }
                    }
                    finally
                    {
                        await enumerator.DisposeAsync();
                    }

                    if (cancelled)
                        break;

                    if (ip.IsStopped || state.Quit)
                    {
                        NotifyInstructionPointerTerminated(ip.Id);
                        ip.StackStack.ReleaseQuota();
                        ReleaseSemanticsQuota(ip);
                        ips.Remove(node);
                    }
                    else if (!state.SuppressAdvance && !ip.SuppressAdvanceRequested)
                    {
                        ip.Position = _space.Advance(ip.Position, ip.Delta);
                    }

                    node = nextNode;
                }
            }
        }
        finally
        {
            while (ips.Count > 0)
            {
                var remaining = ips.First!.Value;
                NotifyInstructionPointerTerminated(remaining.Id);
                remaining.StackStack.ReleaseQuota();
                ReleaseSemanticsQuota(remaining);
                ips.RemoveFirst();
            }
        }

        yield return new EndEvent(state.ExitCode);
    }
}
