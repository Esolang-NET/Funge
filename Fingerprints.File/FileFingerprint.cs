namespace Esolang.Funge.Fingerprints.File;

/// <summary>
/// Provides the standard Funge-98 <c>FILE</c> fingerprint (handprint <c>0x46494C45</c>).
/// </summary>
/// <remarks>
/// <para>
/// The FILE fingerprint provides file I/O operations.
/// File handles are managed per instruction pointer within the fingerprint instance;
/// dispose the instance to release any remaining open handles.
/// </para>
/// <para>
/// Supported instructions:
/// <list type="table">
///   <listheader><term>Instruction</term><description>Behaviour</description></listheader>
///   <item><term><c>C</c></term><description>Close file. Pop handle.</description></item>
///   <item><term><c>D</c></term><description>Delete file. Pop 0gnirts filename. Reflect on error.</description></item>
///   <item><term><c>G</c></term><description>Get string. Peek handle. Push 0gnirts and byte count. Reflect on error.</description></item>
///   <item><term><c>L</c></term><description>Get location. Peek handle. Push current file position. Reflect on error.</description></item>
///   <item><term><c>O</c></term><description>Open file. Pop 0gnirts filename, flags, and buffer vector. Push handle. Reflect on error.</description></item>
///   <item><term><c>P</c></term><description>Put string. Pop 0gnirts, peek handle, and write to file. Reflect on error.</description></item>
///   <item><term><c>R</c></term><description>Read bytes. Pop count, peek handle, and copy bytes into the configured buffer vector. Reflect on short read or error.</description></item>
///   <item><term><c>S</c></term><description>Seek. Pop offset and mode, peek handle, and reposition the stream. Reflect on error.</description></item>
///   <item><term><c>W</c></term><description>Write bytes. Pop count, peek handle, and write bytes from the configured buffer vector. Reflect on error.</description></item>
/// </list>
/// </para>
/// </remarks>
public sealed partial class FileFingerprint(string? name = null) : IFingerprint, IFungeInstructionPointerLifecycle, IDisposable, IFingerprintStateCapture
{
    sealed class FileHandle(
        string path,
        Stream stream,
        int flags,
        int bufferX,
        int bufferY,
        int bufferZ,
        bool appendOnWrite)
    {
        public string Path { get; } = path;
        public Stream Stream { get; } = stream;
        public int Flags { get; } = flags;
        public int BufferX { get; } = bufferX;
        public int BufferY { get; } = bufferY;
        public int BufferZ { get; } = bufferZ;
        public bool AppendOnWrite { get; } = appendOnWrite;
    }

    sealed class InstructionPointerFileState
    {
        public int NextHandle { get; set; } = 1;
        public Dictionary<int, FileHandle> Handles { get; } = [];
    }

    readonly Dictionary<int, InstructionPointerFileState> _statesByInstructionPointer = [];
    bool _disposed;
    /// <summary>
    /// Gets the default name of the fingerprint, which is <c>"FILE"</c>.
    /// </summary>
    public const string NAME = "FILE";

    /// <inheritdoc/>
    public int Handprint { get; } = FingerprintHandprint.Compute(name ?? NAME);

    static void Push0gnirts(IFungeExecutionContext ctx, string value)
    {
        ctx.Push(0);
        for (var i = 0; i < value.Length; i++)
            ctx.Push(value[i]);
    }

    static bool TryGetSpaceContext(IFungeExecutionContext ctx, out IFungeSpaceContext space)
    {
        if (ctx is not IFungeSpaceContext foundSpace)
        {
            space = null!;
            ctx.Reflect();
            return false;
        }

        space = foundSpace;
        return true;
    }

    static byte[] StringToBytes(string value)
        => [.. value.Select(static ch => (byte)(ch & 0xFF))];

    static string BytesToString(byte[] bytes, int count)
        => new([.. bytes.Take(count).Select(static b => (char)b)]);

    static bool IsRecoverableFileException(Exception exception)
        => exception is IOException
            or UnauthorizedAccessException
            or NotSupportedException
            or ObjectDisposedException
            or ArgumentException;

    static bool TryReadLine(Stream stream, out byte[] bytes)
    {
        bytes = [];
        using var buffer = new MemoryStream();
        try
        {
            while (true)
            {
                var value = stream.ReadByte();
                switch (value)
                {
                    case -1:
                        bytes = buffer.ToArray();
                        return true;
                    case '\r':
                        buffer.WriteByte((byte)value);
                        var next = stream.ReadByte();
                        if (next == '\n')
                            buffer.WriteByte((byte)next);
                        else if (next >= 0 && stream.CanSeek)
                            stream.Position--;

                        bytes = buffer.ToArray();
                        return true;
                    case '\n':
                        buffer.WriteByte((byte)value);
                        bytes = buffer.ToArray();
                        return true;
                    default:
                        buffer.WriteByte((byte)value);
                        break;
                }
            }
        }
        catch (Exception ex) when (IsRecoverableFileException(ex))
        {
            return false;
        }
    }

    static void SeekToWritePosition(FileHandle handle)
    {
        if (handle.AppendOnWrite && handle.Stream.CanSeek)
            handle.Stream.Seek(0, SeekOrigin.End);
    }

    static Stream CreateStream(string path, int flags, out bool appendOnWrite)
    {
        appendOnWrite = false;
        return flags switch
        {
            0 => new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite),
            1 => new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.ReadWrite),
            2 => CreateAppendWriteStream(path, out appendOnWrite),
            3 => new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite),
            4 => new FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.ReadWrite),
            5 => CreateAppendReadWriteStream(path, out appendOnWrite),
            _ => throw new ArgumentOutOfRangeException(nameof(flags)),
        };

        static Stream CreateAppendWriteStream(string path, out bool appendOnWrite)
        {
            var stream = new FileStream(path, FileMode.OpenOrCreate, FileAccess.Write, FileShare.ReadWrite);
            stream.Seek(0, SeekOrigin.Begin);
            appendOnWrite = true;
            return stream;
        }

        static Stream CreateAppendReadWriteStream(string path, out bool appendOnWrite)
        {
            var stream = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite);
            stream.Seek(0, SeekOrigin.Begin);
            appendOnWrite = true;
            return stream;
        }
    }

    // Does not reflect on a missing instruction-pointer capability: the
    // generated adapter has already popped the declared operands, while
    // the pre-migration handlers checked the capability before popping,
    // so callers push their operands back before reflecting.
    bool TryGetInstructionPointerState(IFungeExecutionContext ctx, out InstructionPointerFileState state)
    {
        if (ctx is not IFungeInstructionPointerContext instructionPointer)
        {
            state = null!;
            return false;
        }

        var instructionPointerId = instructionPointer.InstructionPointerId;

        if (!_statesByInstructionPointer.TryGetValue(instructionPointerId, out var existingState))
        {
            state = new InstructionPointerFileState();
            _statesByInstructionPointer[instructionPointerId] = state;
        }
        else
        {
            state = existingState;
        }

        return true;
    }

    // The buffer vector is declared as three cells (z, y, x in pop
    // order), not VectorOperand: the adapter checks the vector
    // capability before popping anything, while the pre-migration
    // handler popped the filename and flags first and only then checked
    // capabilities, leaving the vector on the stack when reflecting.
    // Declaring the cells keeps that stack state reproducible by
    // pushing the vector cells back on the reflect paths below.
    [FingerprintInstruction('O', Effects = FingerprintEffects.FileSystem | FingerprintEffects.MayReflect,
        Description = "Open a file with a buffer vector captured from Va + storage offset.")]
    void OpenFile(string filename, int flags, int bufferZ, int bufferY, int bufferX, IFungeExecutionContext ctx)
    {
        if (!TryGetInstructionPointerState(ctx, out var state)
            || ctx is not IFungeVectorContext
            || ctx is not IFungeStorageOffsetContext offset)
        {
            ctx.Push(bufferX);
            ctx.Push(bufferY);
            ctx.Push(bufferZ);
            ctx.Reflect();
            return;
        }

        var (offsetX, offsetY, offsetZ) = offset.StorageOffset;
        var originX = bufferX + offsetX;
        var originY = bufferY + offsetY;
        var originZ = bufferZ + offsetZ;

        try
        {
            var stream = CreateStream(filename, flags, out var appendOnWrite);
            var handle = state.NextHandle++;
            state.Handles[handle] = new FileHandle(filename, stream, flags, originX, originY, originZ, appendOnWrite);
            ctx.Push(handle);
        }
        catch (Exception ex) when (IsRecoverableFileException(ex) || ex is ArgumentOutOfRangeException)
        {
            ctx.Reflect();
        }
    }

    [FingerprintInstruction('C', Effects = FingerprintEffects.FileSystem | FingerprintEffects.MayReflect, Description = "Close a file handle.")]
    void CloseFile(int handle, IFungeExecutionContext ctx)
    {
        if (!TryGetInstructionPointerState(ctx, out var state))
        {
            ctx.Push(handle);
            ctx.Reflect();
            return;
        }

        if (!state.Handles.TryGetValue(handle, out var fileHandle))
        {
            ctx.Reflect();
            return;
        }

        try
        {
            fileHandle.Stream.Dispose();
            state.Handles.Remove(handle);
        }
        catch (Exception ex) when (IsRecoverableFileException(ex))
        {
            ctx.Reflect();
        }
    }

    [FingerprintInstruction('G', Effects = FingerprintEffects.FileSystem | FingerprintEffects.MayReflect,
        Description = "Read one line from a handle and push it as 0gnirts plus its byte length.")]
    void GetString(IFungeExecutionContext ctx)
    {
        if (!TryGetInstructionPointerState(ctx, out var state))
        {
            ctx.Reflect();
            return;
        }

        var handle = ctx.Peek();
        if (!state.Handles.TryGetValue(handle, out var fileHandle) || !fileHandle.Stream.CanRead)
        {
            ctx.Reflect();
            return;
        }

        if (!TryReadLine(fileHandle.Stream, out var bytes))
        {
            ctx.Reflect();
            return;
        }

        Push0gnirts(ctx, BytesToString(bytes, bytes.Length));
        ctx.Push(bytes.Length);
    }

    [FingerprintInstruction('L', Effects = FingerprintEffects.FileSystem | FingerprintEffects.MayReflect,
        Description = "Push the current file position for a handle.")]
    void GetLocation(IFungeExecutionContext ctx)
    {
        if (!TryGetInstructionPointerState(ctx, out var state))
        {
            ctx.Reflect();
            return;
        }

        var handle = ctx.Peek();
        if (!state.Handles.TryGetValue(handle, out var fileHandle) || !fileHandle.Stream.CanSeek)
        {
            ctx.Reflect();
            return;
        }

        try
        {
            ctx.Push(checked((int)fileHandle.Stream.Position));
        }
        catch (Exception ex) when (IsRecoverableFileException(ex) || ex is OverflowException)
        {
            ctx.Reflect();
        }
    }

    [FingerprintInstruction('P', Effects = FingerprintEffects.FileSystem | FingerprintEffects.MayReflect, Description = "Write a 0gnirts to a handle.")]
    void PutString(string value, IFungeExecutionContext ctx)
    {
        if (!TryGetInstructionPointerState(ctx, out var state))
        {
            Push0gnirts(ctx, value);
            ctx.Reflect();
            return;
        }

        var handle = ctx.Peek();
        if (!state.Handles.TryGetValue(handle, out var fileHandle) || !fileHandle.Stream.CanWrite)
        {
            ctx.Reflect();
            return;
        }

        try
        {
            SeekToWritePosition(fileHandle);
            var bytes = StringToBytes(value);
            fileHandle.Stream.Write(bytes, 0, bytes.Length);
        }
        catch (Exception ex) when (IsRecoverableFileException(ex))
        {
            ctx.Reflect();
        }
    }

    [FingerprintInstruction('D', Effects = FingerprintEffects.FileSystem | FingerprintEffects.MayReflect, Description = "Delete a file by path.")]
    static void DeleteFile(string filename, IFungeExecutionContext ctx)
    {
        try
        {
            if (!System.IO.File.Exists(filename))
            {
                ctx.Reflect();
                return;
            }

            System.IO.File.Delete(filename);
        }
        catch (Exception ex) when (IsRecoverableFileException(ex))
        {
            ctx.Reflect();
        }
    }

    [FingerprintInstruction('R', Effects = FingerprintEffects.FileSystem | FingerprintEffects.SpaceWrite | FingerprintEffects.MayReflect,
        Description = "Read n bytes from a handle into the configured buffer vector in funge-space.")]
    void ReadBytes(int count, IFungeExecutionContext ctx)
    {
        if (!TryGetInstructionPointerState(ctx, out var state))
        {
            ctx.Push(count);
            ctx.Reflect();
            return;
        }

        var handle = ctx.Peek();
        if (count <= 0 || !state.Handles.TryGetValue(handle, out var fileHandle) || !fileHandle.Stream.CanRead)
        {
            ctx.Reflect();
            return;
        }

        if (!TryGetSpaceContext(ctx, out var space))
            return;

        try
        {
            var buffer = new byte[count];
            var bytesRead = fileHandle.Stream.Read(buffer, 0, count);
            for (var i = 0; i < bytesRead; i++)
                space.SetCell(fileHandle.BufferX + i, fileHandle.BufferY, fileHandle.BufferZ, buffer[i]);
            if (bytesRead != count)
                ctx.Reflect();
        }
        catch (Exception ex) when (IsRecoverableFileException(ex))
        {
            ctx.Reflect();
        }
    }

    [FingerprintInstruction('S', Effects = FingerprintEffects.FileSystem | FingerprintEffects.MayReflect,
        Description = "Seek a handle using mode 0/1/2 = begin/current/end.")]
    void Seek(int offset, int mode, IFungeExecutionContext ctx)
    {
        if (!TryGetInstructionPointerState(ctx, out var state))
        {
            ctx.Push(mode);
            ctx.Push(offset);
            ctx.Reflect();
            return;
        }

        var handle = ctx.Peek();
        if (!state.Handles.TryGetValue(handle, out var fileHandle) || !fileHandle.Stream.CanSeek)
        {
            ctx.Reflect();
            return;
        }

        try
        {
            var origin = mode switch
            {
                0 => SeekOrigin.Begin,
                1 => SeekOrigin.Current,
                2 => SeekOrigin.End,
                _ => throw new ArgumentOutOfRangeException(nameof(mode)),
            };
            fileHandle.Stream.Seek(offset, origin);
        }
        catch (Exception ex) when (IsRecoverableFileException(ex) || ex is ArgumentOutOfRangeException)
        {
            ctx.Reflect();
        }
    }

    [FingerprintInstruction('W', Effects = FingerprintEffects.FileSystem | FingerprintEffects.SpaceRead | FingerprintEffects.MayReflect,
        Description = "Write n bytes from the configured buffer vector in funge-space to a handle.")]
    void WriteBytes(int count, IFungeExecutionContext ctx)
    {
        if (!TryGetInstructionPointerState(ctx, out var state))
        {
            ctx.Push(count);
            ctx.Reflect();
            return;
        }

        var handle = ctx.Peek();
        if (count <= 0 || !state.Handles.TryGetValue(handle, out var fileHandle) || !fileHandle.Stream.CanWrite)
        {
            ctx.Reflect();
            return;
        }

        if (!TryGetSpaceContext(ctx, out var space))
            return;

        try
        {
            SeekToWritePosition(fileHandle);
            var buffer = new byte[count];
            for (var i = 0; i < count; i++)
                buffer[i] = (byte)(space.GetCell(fileHandle.BufferX + i, fileHandle.BufferY, fileHandle.BufferZ) & 0xFF);
            fileHandle.Stream.Write(buffer, 0, buffer.Length);
        }
        catch (Exception ex) when (IsRecoverableFileException(ex))
        {
            ctx.Reflect();
        }
    }

    /// <inheritdoc/>
    public void OnInstructionPointerCloned(int parentInstructionPointerId, int childInstructionPointerId)
    {
        if (!_statesByInstructionPointer.TryGetValue(parentInstructionPointerId, out var parentState))
            return;

        var childState = new InstructionPointerFileState
        {
            NextHandle = parentState.NextHandle,
        };

        try
        {
            foreach (var (handle, fileHandle) in parentState.Handles)
            {
                var stream = CreateStream(fileHandle.Path, fileHandle.Flags, out _);
                if (stream.CanSeek && fileHandle.Stream.CanSeek)
                    stream.Seek(fileHandle.Stream.Position, SeekOrigin.Begin);
                childState.Handles[handle] = new FileHandle(
                    fileHandle.Path,
                    stream,
                    fileHandle.Flags,
                    fileHandle.BufferX,
                    fileHandle.BufferY,
                    fileHandle.BufferZ,
                    fileHandle.AppendOnWrite);
            }
        }
        catch
        {
            foreach (var handle in childState.Handles.Values)
                handle.Stream.Dispose();
            throw;
        }

        _statesByInstructionPointer[childInstructionPointerId] = childState;
    }

    /// <inheritdoc/>
    public void OnInstructionPointerTerminated(int instructionPointerId)
    {
        if (!_statesByInstructionPointer.TryGetValue(instructionPointerId, out var state))
            return;

        foreach (var handle in state.Handles.Values)
            handle.Stream.Dispose();
        _statesByInstructionPointer.Remove(instructionPointerId);
    }

    // Open handles hold live streams and cannot be captured as values:
    // capture declines while any handle is open, so the host gives up
    // serializing the execution instead of losing the files. With no
    // handle open, only the per-IP next-handle counters remain.
    /// <inheritdoc/>
    public bool TryCaptureState(out IReadOnlyList<FingerprintStateEntry> entries)
    {
        if (_statesByInstructionPointer.Values.Any(static state => state.Handles.Count > 0))
        {
            entries = [];
            return false;
        }
        entries = [.. _statesByInstructionPointer
            .OrderBy(static pair => pair.Key)
            .Select(static pair => new FingerprintStateEntry(pair.Key, [pair.Value.NextHandle]))];
        return true;
    }

    /// <inheritdoc/>
    public void RestoreState(IReadOnlyList<FingerprintStateEntry> entries)
    {
        if (entries is null)
            throw new ArgumentNullException(nameof(entries));
        if (_statesByInstructionPointer.Values.Any(static state => state.Handles.Count > 0))
            throw new InvalidOperationException(
                "Cannot restore FILE state while file handles are open.");
        var counters = new Dictionary<int, int>();
        foreach (var entry in entries)
        {
            if (entry.Key is < 0 or > int.MaxValue
                || entry.Values.Count != 1
                || entry.Values[0] is < 1 or > int.MaxValue
                || counters.ContainsKey((int)entry.Key))
                throw new ArgumentException("Invalid FILE state entry.", nameof(entries));
            counters[(int)entry.Key] = (int)entry.Values[0];
        }
        _statesByInstructionPointer.Clear();
        foreach (var pair in counters)
            _statesByInstructionPointer[pair.Key] =
                new InstructionPointerFileState { NextHandle = pair.Value };
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        foreach (var state in _statesByInstructionPointer.Values)
            foreach (var handle in state.Handles.Values)
                handle.Stream.Dispose();
        _statesByInstructionPointer.Clear();
    }
}
#if NETSTANDARD2_0
static class KeyValuePairExtensions
{
    public static void Deconstruct<K, V>(this KeyValuePair<K, V> kvp, out K key, out V value)
       => (key, value) = (kvp.Key, kvp.Value);
}
#endif
