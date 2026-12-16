using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Sockets;
using System.Text;
using FingerprintInstruction = System.Func<Esolang.Funge.IFungeExecutionContext, System.Threading.Tasks.ValueTask>;

namespace Esolang.Funge.Fingerprints.Sock;

/// <summary>
/// Provides the standard Funge-98 <c>SOCK</c> fingerprint (handprint <c>0x534F434B</c>).
/// </summary>
public sealed class SocketFingerprint(string? name = null) : IFingerprint, IDisposable
{
    readonly object _sync = new();
    readonly Dictionary<int, Socket> _sockets = [];
    int _nextHandle = 1;
    bool _disposed;

    /// <summary>
    /// Gets the default name of the fingerprint, which is <c>"SOCK"</c>.
    /// </summary>
    public const string NAME = "SOCK";

    /// <inheritdoc/>
    public int Handprint { get; } = FingerprintHandprint.Compute(name ?? NAME);

    IReadOnlyDictionary<char, FingerprintInstruction>? _instructions;

    /// <inheritdoc/>
    public IReadOnlyDictionary<char, FingerprintInstruction> Instructions
        => _instructions ??= new FingerprintBuilder()
            .Add('A', Accept)
            .Add('B', Bind)
            .Add('C', Connect)
            .Add('I', ParseIpv4Address)
            .Add('K', Kill)
            .Add('L', Listen)
            .Add('O', SetOption)
            .Add('R', Receive)
            .Add('S', CreateSocket)
            .Add('W', Write)
            .BuildInstructions();

    /// <summary>
    /// Attempts to get the local bound port number for an open IP socket handle.
    /// </summary>
    /// <param name="handle">The socket handle returned by <c>S</c> or <c>A</c>.</param>
    /// <param name="port">When this method returns <see langword="true"/>, contains the local port number.</param>
    /// <returns><see langword="true"/> if the handle refers to a bound IP socket; otherwise, <see langword="false"/>.</returns>
    public bool TryGetLocalPort(int handle, out int port)
    {
        lock (_sync)
        {
            if (_sockets.TryGetValue(handle, out var socket) && socket.LocalEndPoint is IPEndPoint ep)
            {
                port = ep.Port;
                return true;
            }
        }

        port = 0;
        return false;
    }

    static string Pop0gnirts(IFungeExecutionContext ctx)
    {
        var sb = new StringBuilder();
        int c;
        while ((c = ctx.Pop()) != 0)
            sb.Insert(0, (char)c);
        return sb.ToString();
    }

    bool TryGetSocket(int handle, out Socket socket)
    {
        lock (_sync)
        {
            if (!_disposed && _sockets.TryGetValue(handle, out var found))
            {
                socket = found;
                return true;
            }
        }

        socket = null!;
        return false;
    }

    int RegisterSocket(Socket socket)
    {
        lock (_sync)
        {
            if (_disposed)
            {
                socket.Dispose();
                throw new ObjectDisposedException(nameof(SocketFingerprint));
            }

            var handle = _nextHandle++;
            _sockets[handle] = socket;
            return handle;
        }
    }

    static bool TryParseFamily(int value, out AddressFamily family)
    {
        switch (value)
        {
            case 1:
                family = AddressFamily.Unix;
                return true;
            case 2:
                family = AddressFamily.InterNetwork;
                return true;
            default:
                family = AddressFamily.Unspecified;
                return false;
        }
    }

    static bool TryParseIpv4Int(int addr, out IPAddress ip)
    {
        var bytes = BitConverter.GetBytes(addr);
        ip = new IPAddress(bytes);
        return true;
    }

    void Accept(IFungeExecutionContext ctx)
    {
        var handle = ctx.Pop();
        if (!TryGetSocket(handle, out var socket))
        {
            ctx.Reflect();
            return;
        }

        try
        {
            var accepted = socket.Accept();
            var remotePort = 0;
            var remoteAddr = 0;
            if (accepted.RemoteEndPoint is IPEndPoint ep)
            {
                remotePort = ep.Port;
                var bytes = ep.Address.GetAddressBytes();
                if (bytes.Length == 4)
                    remoteAddr = BitConverter.ToInt32(bytes, 0);
            }

            var newHandle = RegisterSocket(accepted);
            ctx.Push(remotePort);
            ctx.Push(remoteAddr);
            ctx.Push(newHandle);
        }
        catch
        {
            ctx.Reflect();
        }
    }

    void Bind(IFungeExecutionContext ctx)
    {
        var addr = ctx.Pop();
        var port = ctx.Pop();
        var famValue = ctx.Pop();
        var handle = ctx.Pop();

        if (!TryGetSocket(handle, out var socket)
            || !TryParseFamily(famValue, out var family)
            || family != AddressFamily.InterNetwork
            || port is < 0 or > 65535)
        {
            ctx.Reflect();
            return;
        }

        try
        {
            TryParseIpv4Int(addr, out var ip);
            socket.Bind(new IPEndPoint(ip, port));
        }
        catch
        {
            ctx.Reflect();
        }
    }

    void Connect(IFungeExecutionContext ctx)
    {
        var addr = ctx.Pop();
        var port = ctx.Pop();
        var famValue = ctx.Pop();
        var handle = ctx.Pop();

        if (!TryGetSocket(handle, out var socket)
            || !TryParseFamily(famValue, out var family)
            || family != AddressFamily.InterNetwork
            || port is < 0 or > 65535)
        {
            ctx.Reflect();
            return;
        }

        try
        {
            TryParseIpv4Int(addr, out var ip);
            socket.Connect(new IPEndPoint(ip, port));
        }
        catch
        {
            ctx.Reflect();
        }
    }

    static void ParseIpv4Address(IFungeExecutionContext ctx)
    {
        var text = Pop0gnirts(ctx);
        if (text.Split('.').Length != 4
            || !IPAddress.TryParse(text, out var ip)
            || ip.AddressFamily != AddressFamily.InterNetwork)
        {
            ctx.Reflect();
            return;
        }

        var bytes = ip.GetAddressBytes();
        ctx.Push(BitConverter.ToInt32(bytes, 0));
    }

    void Kill(IFungeExecutionContext ctx)
    {
        var handle = ctx.Pop();
        Socket? socket;
        lock (_sync)
        {
            if (_disposed || !_sockets.TryGetValue(handle, out socket))
            {
                ctx.Reflect();
                return;
            }
            _sockets.Remove(handle);
        }

        try
        {
            socket.Shutdown(SocketShutdown.Both);
        }
        catch
        {
            // Ignore if socket was not connected.
        }

        socket.Dispose();
    }

    void Listen(IFungeExecutionContext ctx)
    {
        var handle = ctx.Pop();
        var backlog = ctx.Pop();
        if (backlog < 0 || !TryGetSocket(handle, out var socket))
        {
            ctx.Reflect();
            return;
        }

        try
        {
            socket.Listen(backlog);
        }
        catch
        {
            ctx.Reflect();
        }
    }

    void SetOption(IFungeExecutionContext ctx)
    {
        var handle = ctx.Pop();
        var option = ctx.Pop();
        var value = ctx.Pop();

        if (!TryGetSocket(handle, out var socket))
        {
            ctx.Reflect();
            return;
        }

        var optionName = option switch
        {
            1 => SocketOptionName.Debug,
            2 => SocketOptionName.ReuseAddress,
            3 => SocketOptionName.KeepAlive,
            4 => SocketOptionName.DontRoute,
            5 => SocketOptionName.Broadcast,
            6 => SocketOptionName.OutOfBandInline,
            _ => (SocketOptionName)(-1),
        };

        if ((int)optionName == -1)
        {
            ctx.Reflect();
            return;
        }

        try
        {
            socket.SetSocketOption(SocketOptionLevel.Socket, optionName, value);
        }
        catch
        {
            ctx.Reflect();
        }
    }

    void Receive(IFungeExecutionContext ctx)
    {
        if (ctx is not IFungeVectorContext vector
            || ctx is not IFungeSpaceContext space
            || ctx is not IFungeStorageOffsetContext storageOffset)
        {
            ctx.Reflect();
            return;
        }

        var handle = ctx.Pop();
        var size = ctx.Pop();
        var (targetX, targetY, targetZ) = vector.PopVector();

        if (size < 0 || !TryGetSocket(handle, out var socket))
        {
            ctx.Reflect();
            return;
        }

        var (offsetX, offsetY, offsetZ) = storageOffset.StorageOffset;
        var baseX = targetX + offsetX;
        var baseY = targetY + offsetY;
        var baseZ = targetZ + offsetZ;

        try
        {
            if (size == 0)
            {
                ctx.Push(0);
                return;
            }

            var buffer = new byte[size];
            var received = socket.Receive(buffer, 0, size, SocketFlags.None);
            for (var i = 0; i < received; i++)
                space.SetCell(baseX + i, baseY, baseZ, buffer[i]);
            ctx.Push(received);
        }
        catch
        {
            ctx.Reflect();
        }
    }

    void CreateSocket(IFungeExecutionContext ctx)
    {
        var protoValue = ctx.Pop();
        var typeValue = ctx.Pop();
        var famValue = ctx.Pop();

        if (!TryParseFamily(famValue, out var family))
        {
            ctx.Reflect();
            return;
        }

        var socketType = typeValue switch
        {
            1 => SocketType.Dgram,
            2 => SocketType.Stream,
            _ => (SocketType)(-1),
        };

        if ((int)socketType == -1)
        {
            ctx.Reflect();
            return;
        }

        var protocolType = protoValue switch
        {
            1 => ProtocolType.Tcp,
            2 => ProtocolType.Udp,
            _ => (ProtocolType)(-1),
        };

        if ((int)protocolType == -1)
        {
            ctx.Reflect();
            return;
        }

        if (family == AddressFamily.Unix)
            protocolType = ProtocolType.Unspecified;

        try
        {
            var socket = new Socket(family, socketType, protocolType);
            var handle = RegisterSocket(socket);
            ctx.Push(handle);
        }
        catch
        {
            ctx.Reflect();
        }
    }

    void Write(IFungeExecutionContext ctx)
    {
        if (ctx is not IFungeVectorContext vector
            || ctx is not IFungeSpaceContext space
            || ctx is not IFungeStorageOffsetContext storageOffset)
        {
            ctx.Reflect();
            return;
        }

        var handle = ctx.Pop();
        var size = ctx.Pop();
        var (sourceX, sourceY, sourceZ) = vector.PopVector();

        if (size < 0 || !TryGetSocket(handle, out var socket))
        {
            ctx.Reflect();
            return;
        }

        var (offsetX, offsetY, offsetZ) = storageOffset.StorageOffset;
        var baseX = sourceX + offsetX;
        var baseY = sourceY + offsetY;
        var baseZ = sourceZ + offsetZ;

        try
        {
            if (size == 0)
            {
                ctx.Push(0);
                return;
            }

            var buffer = new byte[size];
            for (var i = 0; i < size; i++)
                buffer[i] = unchecked((byte)space.GetCell(baseX + i, baseY, baseZ));
            var sent = socket.Send(buffer, 0, size, SocketFlags.None);
            ctx.Push(sent);
        }
        catch
        {
            ctx.Reflect();
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        List<Socket> toDispose;
        lock (_sync)
        {
            if (_disposed)
                return;
            _disposed = true;
            toDispose = [.. _sockets.Values];
            _sockets.Clear();
        }

        foreach (var socket in toDispose)
            DisposeQuietly(socket);
    }

    // Socket.Dispose does not throw for sockets owned by this instance;
    // the guard only ensures one failing socket cannot prevent the rest
    // from being disposed, so the catch is unreachable in tests.
    [ExcludeFromCodeCoverage]
    static void DisposeQuietly(Socket socket)
    {
        try
        {
            socket.Dispose();
        }
        catch
        {
            // Ignore errors during cleanup.
        }
    }
}
