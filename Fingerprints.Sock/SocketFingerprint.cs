using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Sockets;

namespace Esolang.Funge.Fingerprints.Sock;

/// <summary>
/// Provides the standard Funge-98 <c>SOCK</c> fingerprint (handprint <c>0x534F434B</c>).
/// </summary>
public sealed partial class SocketFingerprint(string? name = null) : IFingerprint, IDisposable, IFingerprintStateCapture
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

    [FingerprintInstruction('A', Effects = FingerprintEffects.Network | FingerprintEffects.Blocking | FingerprintEffects.MayReflect,
        Description = "handle — remoteport remoteaddr newhandle — Accept an incoming connection on handle.")]
    void Accept(int handle, IFungeExecutionContext ctx)
    {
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

    [FingerprintInstruction('B', Effects = FingerprintEffects.Network | FingerprintEffects.MayReflect,
        Description = "handle family port addr — Bind handle to IPv4 addr and port (family = 2 for AF_INET).")]
    void Bind(int addr, int port, int famValue, int handle, IFungeExecutionContext ctx)
    {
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

    [FingerprintInstruction('C', Effects = FingerprintEffects.Network | FingerprintEffects.Blocking | FingerprintEffects.MayReflect,
        Description = "handle family port addr — Connect handle to IPv4 addr and port (family = 2 for AF_INET).")]
    void Connect(int addr, int port, int famValue, int handle, IFungeExecutionContext ctx)
    {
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

    [FingerprintInstruction('I', Effects = FingerprintEffects.MayReflect,
        Description = "addr_0gnirts — addr — Convert dotted-quad IPv4 string to 32-bit integer address. Reflects on invalid format.")]
    static void ParseIpv4Address(string text, IFungeExecutionContext ctx)
    {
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

    [FingerprintInstruction('K', Effects = FingerprintEffects.Network | FingerprintEffects.MayReflect, Description = "handle — Shutdown and close handle.")]
    void Kill(int handle, IFungeExecutionContext ctx)
    {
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

    [FingerprintInstruction('L', Effects = FingerprintEffects.Network | FingerprintEffects.MayReflect,
        Description = "backlog handle — Put handle into listening mode with backlog.")]
    void Listen(int handle, int backlog, IFungeExecutionContext ctx)
    {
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

    [FingerprintInstruction('O', Effects = FingerprintEffects.Network | FingerprintEffects.MayReflect,
        Description = "value option handle — Set socket option (1=SO_DEBUG, 2=SO_REUSEADDR, 3=SO_KEEPALIVE, 4=SO_DONTROUTE, 5=SO_BROADCAST, 6=SO_OOBINLINE).")]
    void SetOption(int handle, int option, int value, IFungeExecutionContext ctx)
    {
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

    [FingerprintInstruction('R', Effects = FingerprintEffects.Network | FingerprintEffects.SpaceWrite | FingerprintEffects.Blocking | FingerprintEffects.MayReflect,
        Description = "target_v size handle — nread — Receive up to size bytes into funge-space along +X starting at target_v + storageOffset.")]
    void Receive(int handle, int size, VectorOperand target, IFungeExecutionContext ctx)
    {
        if (ctx is not IFungeSpaceContext space
            || ctx is not IFungeStorageOffsetContext storageOffset)
        {
            // The pre-migration handler checked capabilities before
            // popping; the adapter has already popped the operands (and
            // required the vector capability), so push them back in
            // reverse pop order before reflecting.
            ((IFungeVectorContext)ctx).PushVector(target.X, target.Y, target.Z);
            ctx.Push(size);
            ctx.Push(handle);
            ctx.Reflect();
            return;
        }

        var (targetX, targetY, targetZ) = (target.X, target.Y, target.Z);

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

    [FingerprintInstruction('S', Effects = FingerprintEffects.Network | FingerprintEffects.MayReflect,
        Description = "family type protocol — handle — Create a socket (family: 1=AF_UNIX, 2=AF_INET; type: 1=SOCK_DGRAM, 2=SOCK_STREAM; protocol: 1=TCP, 2=UDP).")]
    void CreateSocket(int protoValue, int typeValue, int famValue, IFungeExecutionContext ctx)
    {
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

    [FingerprintInstruction('W', Effects = FingerprintEffects.Network | FingerprintEffects.SpaceRead | FingerprintEffects.Blocking | FingerprintEffects.MayReflect,
        Description = "source_v size handle — nwritten — Send size bytes read from funge-space along +X starting at source_v + storageOffset.")]
    void Write(int handle, int size, VectorOperand source, IFungeExecutionContext ctx)
    {
        if (ctx is not IFungeSpaceContext space
            || ctx is not IFungeStorageOffsetContext storageOffset)
        {
            // The pre-migration handler checked capabilities before
            // popping; the adapter has already popped the operands (and
            // required the vector capability), so push them back in
            // reverse pop order before reflecting.
            ((IFungeVectorContext)ctx).PushVector(source.X, source.Y, source.Z);
            ctx.Push(size);
            ctx.Push(handle);
            ctx.Reflect();
            return;
        }

        var (sourceX, sourceY, sourceZ) = (source.X, source.Y, source.Z);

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

    // Open sockets are live connections and cannot be captured as
    // values: capture declines while any socket is open, so the host
    // gives up serializing the execution instead of losing the
    // connection. With none open, only the next-handle counter remains
    // (a single key -1 entry).
    /// <inheritdoc/>
    public bool TryCaptureState(out IReadOnlyList<FingerprintStateEntry> entries)
    {
        lock (_sync)
        {
            if (_sockets.Count > 0)
            {
                entries = [];
                return false;
            }
            entries = [new FingerprintStateEntry(-1, [_nextHandle])];
            return true;
        }
    }

    /// <inheritdoc/>
    public void RestoreState(IReadOnlyList<FingerprintStateEntry> entries)
    {
        if (entries is null)
            throw new ArgumentNullException(nameof(entries));
        lock (_sync)
        {
            if (_sockets.Count > 0)
                throw new InvalidOperationException(
                    "Cannot restore SOCK state while sockets are open.");
            if (entries.Count != 1
                || entries[0].Key != -1
                || entries[0].Values.Count != 1
                || entries[0].Values[0] is < 1 or > int.MaxValue)
                throw new ArgumentException("Invalid SOCK state entry.", nameof(entries));
            _nextHandle = (int)entries[0].Values[0];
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
