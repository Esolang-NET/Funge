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

public class SocketFingerprintTests
{
    static async Task<FingerprintInstruction> Instruction(SocketFingerprint fp, char ch)
    {
        await Assert.That(fp.Instructions.TryGetValue(ch, out var instr)).IsTrue();
        Assert.NotNull(instr);
        return instr;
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
}
