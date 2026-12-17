using System.Text;
using FingerprintInstruction = System.Func<Esolang.Funge.IFungeExecutionContext, System.Threading.Tasks.ValueTask>;

namespace Esolang.Funge.Fingerprints.Sock;

sealed class TestContext :
    IFungeExecutionContext,
    IFungeVectorContext,
    IFungeSpaceContext,
    IFungeStorageOffsetContext
{
    readonly Stack<int> _stack = new();
    readonly Dictionary<(int X, int Y, int Z), int> _cells = [];

    public bool Reflected { get; set; }
    public (int X, int Y, int Z) StorageOffset { get; set; }
    public int Dimensions => 3;

    public void Push(int value) => _stack.Push(value);
    public int Pop() => _stack.Count > 0 ? _stack.Pop() : 0;
    public int Peek() => _stack.Count > 0 ? _stack.Peek() : 0;
    public void Reflect() => Reflected = true;

    public void PushString(string value)
    {
        Push(0);
        for (var i = 0; i < value.Length; i++)
            Push(value[i]);
    }

    public (int X, int Y, int Z) PopVector()
    {
        var z = Pop();
        var y = Pop();
        var x = Pop();
        return (x, y, z);
    }

    public void PushVector(int x, int y, int z)
    {
        Push(x);
        Push(y);
        Push(z);
    }

    public int GetCell(int x, int y, int z) => _cells.TryGetValue((x, y, z), out var value) ? value : ' ';
    public void SetCell(int x, int y, int z, int value) => _cells[(x, y, z)] = value;
}

sealed class CoreOnlyContext : IFungeExecutionContext
{
    readonly Stack<int> _stack = new();
    public bool Reflected { get; set; }
    public void Push(int value) => _stack.Push(value);
    public int Pop() => _stack.Count > 0 ? _stack.Pop() : 0;
    public int Peek() => _stack.Count > 0 ? _stack.Peek() : 0;
    public void Reflect() => Reflected = true;
}


sealed class VectorOnlyContext : IFungeExecutionContext, IFungeVectorContext
{
    readonly Stack<int> _stack = new();
    public bool Reflected { get; set; }
    public void Push(int value) => _stack.Push(value);
    public int Pop() => _stack.Count > 0 ? _stack.Pop() : 0;
    public int Peek() => _stack.Count > 0 ? _stack.Peek() : 0;
    public void Reflect() => Reflected = true;
    public (int X, int Y, int Z) PopVector()
    {
        var z = Pop();
        var y = Pop();
        var x = Pop();
        return (x, y, z);
    }
    public void PushVector(int x, int y, int z)
    {
        Push(x);
        Push(y);
        Push(z);
    }
}

public class SocketFingerprintTests
{
    static async Task<FingerprintInstruction> Instruction(SocketFingerprint fp, char ch)
    {
        await Assert.That(fp.Instructions.TryGetValue(ch, out var instr)).IsTrue();
        return instr.Handler;
    }

    [Test]
    public async Task Handprint_IsSockMagic()
    {
        using var fp = new SocketFingerprint();
        await Assert.That(fp.Handprint).IsEqualTo(0x534F434B);
    }

    [Test]
    public async Task ParseIpv4Address_ValidAndInvalid()
    {
        using var fp = new SocketFingerprint();
        var parseIp = await Instruction(fp, 'I');

        var ctx = new TestContext();
        ctx.PushString("127.0.0.1");
        await parseIp(ctx);
        await Assert.That(ctx.Reflected).IsFalse();
        var addr = ctx.Pop();
        await Assert.That(addr).IsNotEqualTo(0);

        var bad = new TestContext();
        bad.PushString("not.an.ip");
        await parseIp(bad);
        await Assert.That(bad.Reflected).IsTrue();
    }

    [Test]
    public async Task LoopbackTcpServerAndClient_SendReceiveAndClose()
    {
        using var fp = new SocketFingerprint();
        var create = await Instruction(fp, 'S');
        var setOpt = await Instruction(fp, 'O');
        var parseIp = await Instruction(fp, 'I');
        var bind = await Instruction(fp, 'B');
        var listen = await Instruction(fp, 'L');
        var accept = await Instruction(fp, 'A');
        var connect = await Instruction(fp, 'C');
        var write = await Instruction(fp, 'W');
        var receive = await Instruction(fp, 'R');
        var kill = await Instruction(fp, 'K');

        var serverCtx = new TestContext { StorageOffset = (2, 1, 0) };
        var clientCtx = new TestContext { StorageOffset = (5, 0, 0) };

        // Parse 127.0.0.1
        serverCtx.PushString("127.0.0.1");
        await parseIp(serverCtx);
        var loopbackAddr = serverCtx.Pop();

        // Create TCP IPv4 server socket: family=2, type=2, protocol=1
        serverCtx.Push(2);
        serverCtx.Push(2);
        serverCtx.Push(1);
        await create(serverCtx);
        await Assert.That(serverCtx.Reflected).IsFalse();
        var serverHandle = serverCtx.Pop();

        // Set SO_REUSEADDR (option=2, value=1)
        serverCtx.Push(1);
        serverCtx.Push(2);
        serverCtx.Push(serverHandle);
        await setOpt(serverCtx);
        await Assert.That(serverCtx.Reflected).IsFalse();

        // Bind to 127.0.0.1:0 (OS-assigned ephemeral port)
        serverCtx.Push(serverHandle);
        serverCtx.Push(2);
        serverCtx.Push(0);
        serverCtx.Push(loopbackAddr);
        await bind(serverCtx);
        await Assert.That(serverCtx.Reflected).IsFalse();

        await Assert.That(fp.TryGetLocalPort(serverHandle, out var port)).IsTrue();
        await Assert.That(port).IsGreaterThan(0);

        // Listen with backlog 4
        serverCtx.Push(4);
        serverCtx.Push(serverHandle);
        await listen(serverCtx);
        await Assert.That(serverCtx.Reflected).IsFalse();

        // Start accept on background thread
        var acceptTask = Task.Run(async () =>
        {
            serverCtx.Push(serverHandle);
            await accept(serverCtx);
        });

        // Create client socket and connect
        clientCtx.Push(2);
        clientCtx.Push(2);
        clientCtx.Push(1);
        await create(clientCtx);
        var clientHandle = clientCtx.Pop();

        clientCtx.Push(clientHandle);
        clientCtx.Push(2);
        clientCtx.Push(port);
        clientCtx.Push(loopbackAddr);
        await connect(clientCtx);
        await Assert.That(clientCtx.Reflected).IsFalse();

        await acceptTask;
        await Assert.That(serverCtx.Reflected).IsFalse();
        var acceptedHandle = serverCtx.Pop();
        var remoteAddr = serverCtx.Pop();
        var remotePort = serverCtx.Pop();
        await Assert.That(acceptedHandle).IsGreaterThan(0);
        await Assert.That(remoteAddr).IsEqualTo(loopbackAddr);
        await Assert.That(remotePort).IsGreaterThan(0);

        // Write "Hi!" from client funge space (offset-relative (1,0,0) -> absolute (6,0,0))
        const string payload = "Hi!";
        for (var i = 0; i < payload.Length; i++)
            clientCtx.SetCell(6 + i, 0, 0, payload[i]);

        clientCtx.PushVector(1, 0, 0);
        clientCtx.Push(payload.Length);
        clientCtx.Push(clientHandle);
        await write(clientCtx);
        await Assert.That(clientCtx.Reflected).IsFalse();
        await Assert.That(clientCtx.Pop()).IsEqualTo(payload.Length);

        // Receive into server funge space (offset-relative (0,0,0) -> absolute (2,1,0))
        serverCtx.PushVector(0, 0, 0);
        serverCtx.Push(payload.Length);
        serverCtx.Push(acceptedHandle);
        await receive(serverCtx);
        await Assert.That(serverCtx.Reflected).IsFalse();
        var nread = serverCtx.Pop();
        await Assert.That(nread).IsEqualTo(payload.Length);

        var received = new StringBuilder();
        for (var i = 0; i < nread; i++)
            received.Append((char)serverCtx.GetCell(2 + i, 1, 0));
        await Assert.That(received.ToString()).IsEqualTo(payload);

        // Kill all sockets
        foreach (var (c, h) in new[] { (clientCtx, clientHandle), (serverCtx, acceptedHandle), (serverCtx, serverHandle) })
        {
            c.Push(h);
            await kill(c);
            await Assert.That(c.Reflected).IsFalse();
        }
    }

    [Test]
    public async Task InvalidArgumentsAndMissingCapabilities_Reflect()
    {
        using var fp = new SocketFingerprint();
        var create = await Instruction(fp, 'S');
        var kill = await Instruction(fp, 'K');
        var receive = await Instruction(fp, 'R');
        var write = await Instruction(fp, 'W');

        var ctx = new TestContext();
        ctx.Push(99);
        ctx.Push(2);
        ctx.Push(1);
        await create(ctx);
        await Assert.That(ctx.Reflected).IsTrue();

        var ctx2 = new TestContext();
        ctx2.Push(9999);
        await kill(ctx2);
        await Assert.That(ctx2.Reflected).IsTrue();

        var core1 = new CoreOnlyContext();
        await receive(core1);
        await Assert.That(core1.Reflected).IsTrue();

        var core2 = new CoreOnlyContext();
        await write(core2);
        await Assert.That(core2.Reflected).IsTrue();
    }

    [Test]
    public async Task ReceiveWrite_WithoutSpaceContexts_PushOperandsBackAndReflect()
    {
        using var fp = new SocketFingerprint();
        foreach (var ch in new[] { 'R', 'W' })
        {
            var ctx = new VectorOnlyContext();
            ctx.PushVector(1, 2, 3);
            ctx.Push(4); // size
            ctx.Push(5); // handle
            await (await Instruction(fp, ch))(ctx);
            await Assert.That(ctx.Reflected).IsTrue();
            await Assert.That(ctx.Pop()).IsEqualTo(5);
            await Assert.That(ctx.Pop()).IsEqualTo(4);
            await Assert.That(ctx.PopVector()).IsEqualTo((1, 2, 3));
        }
    }

    [Test]
    public async Task Descriptors_DeclareOperandsAndEffects()
    {
        using var fp = new SocketFingerprint();
        await Assert.That(fp.Instructions.Count).IsEqualTo(10);
        foreach (var definition in fp.Instructions.Values)
            await Assert.That(definition.Descriptor.IsUnknown).IsFalse();
        var accept = fp.Instructions['A'].Descriptor;
        await Assert.That(accept.Operands[0]).IsEqualTo(FingerprintOperand.Cell);
        await Assert.That(accept.Effects).IsEqualTo(
            FingerprintEffects.Network | FingerprintEffects.Blocking | FingerprintEffects.MayReflect);
        var receive = fp.Instructions['R'].Descriptor;
        await Assert.That(receive.Operands[2]).IsEqualTo(FingerprintOperand.Vector);
    }

    static async Task<int> CreateSocket(SocketFingerprint fp, TestContext ctx, int family, int type, int protocol)
    {
        ctx.Push(family);
        ctx.Push(type);
        ctx.Push(protocol);
        await (await Instruction(fp, 'S'))(ctx);
        await Assert.That(ctx.Reflected).IsFalse();
        return ctx.Pop();
    }

    static async Task<int> LoopbackAddress(SocketFingerprint fp, TestContext ctx)
    {
        ctx.PushString("127.0.0.1");
        await (await Instruction(fp, 'I'))(ctx);
        await Assert.That(ctx.Reflected).IsFalse();
        return ctx.Pop();
    }

    [Test]
    public async Task TryGetLocalPort_UnknownOrUnbound_ReturnsFalse()
    {
        using var fp = new SocketFingerprint();
        await Assert.That(fp.TryGetLocalPort(999, out var unknownPort)).IsFalse();
        await Assert.That(unknownPort).IsEqualTo(0);

        var ctx = new TestContext();
        var handle = await CreateSocket(fp, ctx, 2, 2, 1);
        await Assert.That(fp.TryGetLocalPort(handle, out var unboundPort)).IsFalse();
        await Assert.That(unboundPort).IsEqualTo(0);
    }

    [Test]
    public async Task InvalidHandle_ReflectsForEveryInstruction()
    {
        using var fp = new SocketFingerprint();

        async Task Check(char ch, Action<TestContext> arrange)
        {
            var ctx = new TestContext();
            arrange(ctx);
            await (await Instruction(fp, ch))(ctx);
            await Assert.That(ctx.Reflected).IsTrue();
        }

        await Check('A', ctx => ctx.Push(999));
        await Check('B', ctx => { ctx.Push(999); ctx.Push(2); ctx.Push(0); ctx.Push(0); });
        await Check('C', ctx => { ctx.Push(999); ctx.Push(2); ctx.Push(0); ctx.Push(0); });
        await Check('L', ctx => { ctx.Push(4); ctx.Push(999); });
        await Check('O', ctx => { ctx.Push(1); ctx.Push(2); ctx.Push(999); });
        await Check('R', ctx => { ctx.PushVector(0, 0, 0); ctx.Push(1); ctx.Push(999); });
        await Check('W', ctx => { ctx.PushVector(0, 0, 0); ctx.Push(1); ctx.Push(999); });
    }

    [Test]
    public async Task BindAndConnect_InvalidFamilyOrPort_Reflect()
    {
        using var fp = new SocketFingerprint();
        var ctx = new TestContext();
        var handle = await CreateSocket(fp, ctx, 2, 2, 1);
        var addr = await LoopbackAddress(fp, ctx);

        foreach (var ch in "BC")
        {
            foreach (var (family, port) in new[] { (1, 0), (99, 0), (2, -1), (2, 65536) })
            {
                var attempt = new TestContext();
                attempt.Push(handle);
                attempt.Push(family);
                attempt.Push(port);
                attempt.Push(addr);
                await (await Instruction(fp, ch))(attempt);
                await Assert.That(attempt.Reflected).IsTrue();
            }
        }
    }

    [Test]
    public async Task BindTwice_AndConnectRefused_Reflect()
    {
        using var fp = new SocketFingerprint();
        var ctx = new TestContext();
        var addr = await LoopbackAddress(fp, ctx);

        var server = await CreateSocket(fp, ctx, 2, 2, 1);
        ctx.Push(server);
        ctx.Push(2);
        ctx.Push(0);
        ctx.Push(addr);
        await (await Instruction(fp, 'B'))(ctx);
        await Assert.That(ctx.Reflected).IsFalse();
        await Assert.That(fp.TryGetLocalPort(server, out var port)).IsTrue();

        // Binding an already-bound socket fails.
        var rebind = new TestContext();
        rebind.Push(server);
        rebind.Push(2);
        rebind.Push(0);
        rebind.Push(addr);
        await (await Instruction(fp, 'B'))(rebind);
        await Assert.That(rebind.Reflected).IsTrue();

        // Close the listener, then connecting to its port is refused.
        ctx.Push(server);
        await (await Instruction(fp, 'K'))(ctx);
        await Assert.That(ctx.Reflected).IsFalse();

        var client = await CreateSocket(fp, ctx, 2, 2, 1);
        var connect = new TestContext();
        connect.Push(client);
        connect.Push(2);
        connect.Push(port);
        connect.Push(addr);
        await (await Instruction(fp, 'C'))(connect);
        await Assert.That(connect.Reflected).IsTrue();
    }

    [Test]
    public async Task AcceptAndListen_OnUnsuitableSockets_Reflect()
    {
        using var fp = new SocketFingerprint();
        var ctx = new TestContext();

        // Accept on a socket that is not listening.
        var tcp = await CreateSocket(fp, ctx, 2, 2, 1);
        var accept = new TestContext();
        accept.Push(tcp);
        await (await Instruction(fp, 'A'))(accept);
        await Assert.That(accept.Reflected).IsTrue();

        // Negative backlog.
        var badBacklog = new TestContext();
        badBacklog.Push(-1);
        badBacklog.Push(tcp);
        await (await Instruction(fp, 'L'))(badBacklog);
        await Assert.That(badBacklog.Reflected).IsTrue();

        // Listen on a UDP socket.
        var udp = await CreateSocket(fp, ctx, 2, 1, 2);
        var listen = new TestContext();
        listen.Push(4);
        listen.Push(udp);
        await (await Instruction(fp, 'L'))(listen);
        await Assert.That(listen.Reflected).IsTrue();
    }

    [Test]
    public async Task SetOption_AllOptionsAndInvalidOption()
    {
        using var fp = new SocketFingerprint();
        var ctx = new TestContext();
        var handle = await CreateSocket(fp, ctx, 2, 2, 1);

        // Options 1..6 map to Debug/ReuseAddress/KeepAlive/DontRoute/
        // Broadcast/OutOfBandInline. Some (Debug) need privileges the test
        // process may not have, so only execution is asserted here; a
        // failure must reflect rather than throw.
        for (var option = 1; option <= 6; option++)
        {
            var attempt = new TestContext();
            attempt.Push(1);
            attempt.Push(option);
            attempt.Push(handle);
            await (await Instruction(fp, 'O'))(attempt);
        }

        var invalid = new TestContext();
        invalid.Push(1);
        invalid.Push(99);
        invalid.Push(handle);
        await (await Instruction(fp, 'O'))(invalid);
        await Assert.That(invalid.Reflected).IsTrue();
    }

    [Test]
    public async Task CreateSocket_VariantsAndInvalidCombinations()
    {
        using var fp = new SocketFingerprint();
        var ctx = new TestContext();

        // UDP socket.
        var udp = await CreateSocket(fp, ctx, 2, 1, 2);
        await Assert.That(udp).IsGreaterThan(0);

        // Unix family: the protocol is forced to Unspecified. Creation may
        // be unavailable on some platforms, in which case it reflects.
        var unix = new TestContext();
        unix.Push(1);
        unix.Push(2);
        unix.Push(1);
        await (await Instruction(fp, 'S'))(unix);
        if (!unix.Reflected)
        {
            var unixHandle = unix.Pop();
            unix.Push(unixHandle);
            await (await Instruction(fp, 'K'))(unix);
            await Assert.That(unix.Reflected).IsFalse();
        }

        foreach (var (family, type, protocol) in new[] { (2, 99, 1), (2, 2, 99), (2, 2, 2), (2, 1, 1) })
        {
            var attempt = new TestContext();
            attempt.Push(family);
            attempt.Push(type);
            attempt.Push(protocol);
            await (await Instruction(fp, 'S'))(attempt);
            await Assert.That(attempt.Reflected).IsTrue();
        }
    }

    [Test]
    public async Task ReceiveAndWrite_ZeroNegativeAndUnconnected()
    {
        using var fp = new SocketFingerprint();
        var ctx = new TestContext();
        var handle = await CreateSocket(fp, ctx, 2, 2, 1);

        foreach (var ch in "RW")
        {
            var zero = new TestContext();
            zero.PushVector(0, 0, 0);
            zero.Push(0);
            zero.Push(handle);
            await (await Instruction(fp, ch))(zero);
            await Assert.That(zero.Reflected).IsFalse();
            await Assert.That(zero.Pop()).IsEqualTo(0);

            var negative = new TestContext();
            negative.PushVector(0, 0, 0);
            negative.Push(-1);
            negative.Push(handle);
            await (await Instruction(fp, ch))(negative);
            await Assert.That(negative.Reflected).IsTrue();

            // A TCP socket that was never connected cannot transfer data.
            var unconnected = new TestContext();
            unconnected.PushVector(0, 0, 0);
            unconnected.Push(1);
            unconnected.Push(handle);
            await (await Instruction(fp, ch))(unconnected);
            await Assert.That(unconnected.Reflected).IsTrue();
        }
    }

    [Test]
    public async Task Kill_UnconnectedSocket_ThenKillAgainReflects()
    {
        using var fp = new SocketFingerprint();
        var ctx = new TestContext();
        var handle = await CreateSocket(fp, ctx, 2, 2, 1);

        // Shutdown on an unconnected socket fails internally and is ignored.
        ctx.Push(handle);
        await (await Instruction(fp, 'K'))(ctx);
        await Assert.That(ctx.Reflected).IsFalse();

        ctx.Push(handle);
        await (await Instruction(fp, 'K'))(ctx);
        await Assert.That(ctx.Reflected).IsTrue();
    }

    [Test]
    public async Task Dispose_WithOpenSockets_AndUseAfterDispose()
    {
        var fp = new SocketFingerprint();
        var ctx = new TestContext();
        var handle = await CreateSocket(fp, ctx, 2, 2, 1);
        await CreateSocket(fp, ctx, 2, 1, 2);

        fp.Dispose();
        fp.Dispose();

        await Assert.That(fp.TryGetLocalPort(handle, out _)).IsFalse();

        var kill = new TestContext();
        kill.Push(handle);
        await (await Instruction(fp, 'K'))(kill);
        await Assert.That(kill.Reflected).IsTrue();

        var create = new TestContext();
        create.Push(2);
        create.Push(2);
        create.Push(1);
        await (await Instruction(fp, 'S'))(create);
        await Assert.That(create.Reflected).IsTrue();
    }

    [Test]
    public async Task StateCapture_DeclinesWhileSocketOpen_ThenCapturesCounter()
    {
        using var fp = new SocketFingerprint();
        var ctx = new TestContext();
        var handle = await CreateSocket(fp, ctx, 2, 2, 1);

        await Assert.That(fp.TryCaptureState(out var declined)).IsFalse();
        await Assert.That(declined.Count).IsEqualTo(0);
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => Task.Run(() => fp.RestoreState(
                [new FingerprintStateEntry(-1, [1])])));
        await Assert.That(handle).IsGreaterThan(0);
    }

    [Test]
    public async Task StateCapture_RoundTripsNextHandle()
    {
        using var fp = new SocketFingerprint();
        fp.RestoreState([new FingerprintStateEntry(-1, [7])]);
        await Assert.That(fp.TryCaptureState(out var entries)).IsTrue();
        await Assert.That(entries.Count).IsEqualTo(1);
        await Assert.That(entries[0].Values).IsEquivalentTo([7L]);

        var ctx = new TestContext();
        var handle = await CreateSocket(fp, ctx, 2, 2, 1);
        await Assert.That(handle).IsEqualTo(7);
    }

    [Test]
    public async Task StateCapture_InvalidEntries_Throw()
    {
        using var fp = new SocketFingerprint();
        await Assert.ThrowsAsync<ArgumentNullException>(
            () => Task.Run(() => fp.RestoreState(null!)));
        await Assert.ThrowsAsync<ArgumentException>(
            () => Task.Run(() => fp.RestoreState([])));
        await Assert.ThrowsAsync<ArgumentException>(
            () => Task.Run(() => fp.RestoreState([new FingerprintStateEntry(0, [1])])));
        await Assert.ThrowsAsync<ArgumentException>(
            () => Task.Run(() => fp.RestoreState([new FingerprintStateEntry(-1, [])])));
        await Assert.ThrowsAsync<ArgumentException>(
            () => Task.Run(() => fp.RestoreState([new FingerprintStateEntry(-1, [0])])));
    }

}
