using System.Text;
using FingerprintInstruction = System.Func<Esolang.Funge.IFungeExecutionContext, System.Threading.Tasks.ValueTask>;

namespace Esolang.Funge.Fingerprints.File;

sealed class TestContext : IFungeExecutionContext, IFungeInstructionPointerContext, IFungeVectorContext, IFungeSpaceContext, IFungeStorageOffsetContext
{
    readonly Stack<int> _stack = new();
    readonly Dictionary<(int X, int Y, int Z), int> _cells = [];

    public bool Reflected { get; set; }
    public int InstructionPointerId { get; set; }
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

    public string PopString()
    {
        var sb = new StringBuilder();
        int c;
        while ((c = Pop()) != 0)
            sb.Insert(0, (char)c);
        return sb.ToString();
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

    public void PushString(string value)
    {
        Push(0);
        for (var i = 0; i < value.Length; i++)
            Push(value[i]);
    }
}

// Instruction-pointer identity only: no buffer vector / storage offset.
sealed class IpOnlyContext : IFungeExecutionContext, IFungeInstructionPointerContext
{
    readonly Stack<int> _stack = new();
    public bool Reflected { get; set; }
    public int InstructionPointerId { get; set; }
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
}

// Everything except funge-space access (for R/W's space check).
sealed class NoSpaceContext : IFungeExecutionContext, IFungeInstructionPointerContext, IFungeVectorContext, IFungeStorageOffsetContext
{
    readonly Stack<int> _stack = new();
    public bool Reflected { get; set; }
    public int InstructionPointerId { get; set; }
    public (int X, int Y, int Z) StorageOffset { get; set; }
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
}

public class FileFingerprintTests
{
    static async Task<FingerprintInstruction> Instruction(FileFingerprint fp, char ch)
    {
        await Assert.That(fp.Instructions.TryGetValue(ch, out var instr)).IsTrue();
        return instr.Handler;
    }

    [Test]
    public async Task Handprint_IsFileMagic()
        => await Assert.That(new FileFingerprint().Handprint).IsEqualTo(0x46494C45);

    [Test]
    public async Task Open_Close_And_Tell_Work()
    {
        var path = Path.GetTempFileName();
        try
        {
            using var fp = new FileFingerprint();
            var ctx = new TestContext { StorageOffset = (10, 20, 30) };
            ctx.PushVector(2, 0, 0);
            ctx.Push(1);
            ctx.PushString(path);

            await (await Instruction(fp, 'O'))(ctx);

            await Assert.That(ctx.Reflected).IsFalse();
            var handle = ctx.Pop();
            await Assert.That(handle).IsGreaterThan(0);

            ctx.Push(handle);
            await (await Instruction(fp, 'L'))(ctx);
            await Assert.That(ctx.Pop()).IsEqualTo(0);
            await Assert.That(ctx.Pop()).IsEqualTo(handle);

            ctx.Push(handle);
            await (await Instruction(fp, 'C'))(ctx);
            await Assert.That(ctx.Reflected).IsFalse();
        }
        finally
        {
            if (System.IO.File.Exists(path))
                System.IO.File.Delete(path);
        }
    }

    [Test]
    public async Task Put_And_Get_String_FollowSpecStackContract()
    {
        var path = Path.GetTempFileName();
        try
        {
            using var fp = new FileFingerprint();
            var ctx = new TestContext();
            ctx.PushVector(0, 0, 0);
            ctx.Push(4);
            ctx.PushString(path);
            await (await Instruction(fp, 'O'))(ctx);
            var handle = ctx.Pop();

            ctx.Push(handle);
            ctx.PushString("foo\nbar\nbaz");
            await (await Instruction(fp, 'P'))(ctx);
            await Assert.That(ctx.Pop()).IsEqualTo(handle);

            ctx.Push(handle);
            ctx.Push(0);
            ctx.Push(0);
            await (await Instruction(fp, 'S'))(ctx);
            await Assert.That(ctx.Pop()).IsEqualTo(handle);

            ctx.Push(handle);
            await (await Instruction(fp, 'G'))(ctx);
            var length = ctx.Pop();
            await Assert.That(ctx.PopString()).IsEqualTo("foo\n");
            await Assert.That(length).IsEqualTo(4);
            await Assert.That(ctx.Pop()).IsEqualTo(handle);
        }
        finally
        {
            if (System.IO.File.Exists(path))
                System.IO.File.Delete(path);
        }
    }

    [Test]
    public async Task Read_And_Write_Bytes_UseConfiguredBuffer()
    {
        var path = Path.GetTempFileName();
        try
        {
            System.IO.File.WriteAllBytes(path, Encoding.ASCII.GetBytes("bar\nbaz"));
            using var fp = new FileFingerprint();
            var readCtx = new TestContext { StorageOffset = (10, 20, 30) };
            readCtx.PushVector(2, 0, 0);
            readCtx.Push(0);
            readCtx.PushString(path);
            await (await Instruction(fp, 'O'))(readCtx);
            var readHandle = readCtx.Pop();

            readCtx.Push(readHandle);
            readCtx.Push(7);
            await (await Instruction(fp, 'R'))(readCtx);
            await Assert.That(readCtx.Pop()).IsEqualTo(readHandle);
            await Assert.That(readCtx.GetCell(12, 20, 30)).IsEqualTo('b');
            await Assert.That(readCtx.GetCell(13, 20, 30)).IsEqualTo('a');
            await Assert.That(readCtx.GetCell(18, 20, 30)).IsEqualTo('z');
            readCtx.Push(readHandle);
            await (await Instruction(fp, 'C'))(readCtx);

            var writePath = path + ".copy";
            var writeCtx = new TestContext { StorageOffset = (10, 20, 30) };
            for (var i = 0; i < 7; i++)
                writeCtx.SetCell(12 + i, 20, 30, readCtx.GetCell(12 + i, 20, 30));
            writeCtx.PushVector(2, 0, 0);
            writeCtx.Push(4);
            writeCtx.PushString(writePath);
            await (await Instruction(fp, 'O'))(writeCtx);
            var writeHandle = writeCtx.Pop();

            writeCtx.Push(writeHandle);
            writeCtx.Push(7);
            await (await Instruction(fp, 'W'))(writeCtx);
            await Assert.That(writeCtx.Pop()).IsEqualTo(writeHandle);
            writeCtx.Push(writeHandle);
            await (await Instruction(fp, 'C'))(writeCtx);
            await Assert.That(System.IO.File.ReadAllText(writePath)).IsEqualTo("bar\nbaz");
            System.IO.File.Delete(writePath);
        }
        finally
        {
            if (System.IO.File.Exists(path))
                System.IO.File.Delete(path);
        }
    }

    [Test]
    public async Task Seek_MovesFilePointer()
    {
        var path = Path.GetTempFileName();
        try
        {
            System.IO.File.WriteAllText(path, "abcdef");
            using var fp = new FileFingerprint();
            var ctx = new TestContext();
            ctx.PushVector(0, 0, 0);
            ctx.Push(3);
            ctx.PushString(path);
            await (await Instruction(fp, 'O'))(ctx);
            var handle = ctx.Pop();

            ctx.Push(handle);
            ctx.Push(0);
            ctx.Push(2);
            await (await Instruction(fp, 'S'))(ctx);
            await Assert.That(ctx.Pop()).IsEqualTo(handle);

            ctx.Push(handle);
            await (await Instruction(fp, 'L'))(ctx);
            await Assert.That(ctx.Pop()).IsEqualTo(2);
        }
        finally
        {
            if (System.IO.File.Exists(path))
                System.IO.File.Delete(path);
        }
    }

    [Test]
    public async Task Delete_RemovesExistingFile()
    {
        var path = Path.GetTempFileName();
        using var fp = new FileFingerprint();
        var ctx = new TestContext();
        ctx.PushString(path);

        await (await Instruction(fp, 'D'))(ctx);

        await Assert.That(ctx.Reflected).IsFalse();
        await Assert.That(System.IO.File.Exists(path)).IsFalse();
    }

    [Test]
    public async Task MissingBufferCapability_Reflects()
    {
        using var fp = new FileFingerprint();
        var ctx = new CoreOnlyContext();
        ctx.Push(1);
        ctx.PushString("file.tmp");

        await (await Instruction(fp, 'O'))(ctx);

        await Assert.That(ctx.Reflected).IsTrue();
    }

    [Test]
    public async Task Handles_AreScopedPerInstructionPointer_AndCopiedOnClone()
    {
        var path = Path.GetTempFileName();
        try
        {
            System.IO.File.WriteAllText(path, "abcdef");
            using var fp = new FileFingerprint();
            var parent = new TestContext { InstructionPointerId = 1 };
            parent.PushVector(0, 0, 0);
            parent.Push(3);
            parent.PushString(path);
            await (await Instruction(fp, 'O'))(parent);
            var handle = parent.Pop();

            parent.Push(handle);
            parent.Push(0);
            parent.Push(2);
            await (await Instruction(fp, 'S'))(parent);
            await Assert.That(parent.Pop()).IsEqualTo(handle);

            fp.OnInstructionPointerCloned(1, 2);
            var child = new TestContext { InstructionPointerId = 2 };
            child.Push(handle);
            await (await Instruction(fp, 'L'))(child);
            await Assert.That(child.Pop()).IsEqualTo(2);
            await Assert.That(child.Pop()).IsEqualTo(handle);

            child.Push(handle);
            parent.Push(handle);
            parent.Push(0);
            parent.Push(1);
            await (await Instruction(fp, 'S'))(parent);
            await Assert.That(parent.Pop()).IsEqualTo(handle);

            child.Push(handle);
            await (await Instruction(fp, 'L'))(child);
            await Assert.That(child.Pop()).IsEqualTo(2);
            await Assert.That(child.Pop()).IsEqualTo(handle);

            fp.OnInstructionPointerTerminated(1);
            child.Push(handle);
            await (await Instruction(fp, 'L'))(child);
            await Assert.That(child.Pop()).IsEqualTo(2);
            await Assert.That(child.Pop()).IsEqualTo(handle);
        }
        finally
        {
            if (System.IO.File.Exists(path))
                System.IO.File.Delete(path);
        }
    }

    static bool IsUnix => Environment.OSVersion.Platform == PlatformID.Unix;

    static async Task<int> OpenHandle(FileFingerprint fp, TestContext ctx, string path, int flags)
    {
        ctx.PushVector(0, 0, 0);
        ctx.Push(flags);
        ctx.PushString(path);
        await (await Instruction(fp, 'O'))(ctx);
        await Assert.That(ctx.Reflected).IsFalse();
        return ctx.Pop();
    }

    static void SafeDispose(FileFingerprint fp)
    {
        try
        {
            fp.Dispose();
        }
        catch (IOException)
        {
            // Flushing a failing device (e.g. /dev/full) can throw again on dispose.
        }
    }

    [Test]
    public async Task Open_InvalidFlagsMissingFileAndDirectory_Reflect()
    {
        var path = Path.GetTempFileName();
        try
        {
            using var fp = new FileFingerprint();

            var badFlags = new TestContext();
            badFlags.PushVector(0, 0, 0);
            badFlags.Push(99);
            badFlags.PushString(path);
            await (await Instruction(fp, 'O'))(badFlags);
            await Assert.That(badFlags.Reflected).IsTrue();

            var missing = new TestContext();
            missing.PushVector(0, 0, 0);
            missing.Push(0);
            missing.PushString(path + ".missing");
            await (await Instruction(fp, 'O'))(missing);
            await Assert.That(missing.Reflected).IsTrue();

            var directory = new TestContext();
            directory.PushVector(0, 0, 0);
            directory.Push(1);
            directory.PushString(Path.GetTempPath());
            await (await Instruction(fp, 'O'))(directory);
            await Assert.That(directory.Reflected).IsTrue();
        }
        finally
        {
            if (System.IO.File.Exists(path))
                System.IO.File.Delete(path);
        }
    }

    [Test]
    public async Task Open_WithoutBufferCapability_Reflects()
    {
        using var fp = new FileFingerprint();
        var ctx = new IpOnlyContext();
        ctx.Push(1);
        ctx.PushString("file.tmp");
        await (await Instruction(fp, 'O'))(ctx);
        await Assert.That(ctx.Reflected).IsTrue();
    }

    [Test]
    public async Task Instructions_WithoutInstructionPointerContext_Reflect()
    {
        using var fp = new FileFingerprint();
        foreach (var ch in "CGLPRSW")
        {
            var ctx = new CoreOnlyContext();
            await (await Instruction(fp, ch))(ctx);
            await Assert.That(ctx.Reflected).IsTrue();
        }
    }

    [Test]
    public async Task Open_WithoutCapabilities_PushesVectorBackAndReflects()
    {
        // Filename and flags are consumed (as before the migration);
        // the buffer vector cells remain on the stack.
        using var fp = new FileFingerprint();
        foreach (var ctx in new IFungeExecutionContext[] { new CoreOnlyContext(), new IpOnlyContext() })
        {
            ctx.Push(1);
            ctx.Push(2);
            ctx.Push(3);
            ctx.Push(4); // flags
            ctx.Push(0);
            foreach (var c in "file.tmp")
                ctx.Push(c);
            await (await Instruction(fp, 'O'))(ctx);
            await Assert.That(ctx.Pop()).IsEqualTo(3);
            await Assert.That(ctx.Pop()).IsEqualTo(2);
            await Assert.That(ctx.Pop()).IsEqualTo(1);
        }
    }

    [Test]
    public async Task Descriptors_DeclareOperandsAndEffects()
    {
        using var fp = new FileFingerprint();
        await Assert.That(fp.Instructions.Count).IsEqualTo(9);
        foreach (var definition in fp.Instructions.Values)
            await Assert.That(definition.Descriptor.IsUnknown).IsFalse();
        // G/L peek the handle, so they declare no popped operands.
        await Assert.That(fp.Instructions['G'].Descriptor.Operands.Count).IsEqualTo(0);
        await Assert.That(fp.Instructions['L'].Descriptor.Operands.Count).IsEqualTo(0);
        var open = fp.Instructions['O'].Descriptor;
        await Assert.That(open.Operands[0]).IsEqualTo(FingerprintOperand.String0);
        await Assert.That(open.Operands.Count).IsEqualTo(5);
        await Assert.That(fp.Instructions['R'].Descriptor.Effects).IsEqualTo(
            FingerprintEffects.FileSystem | FingerprintEffects.SpaceWrite | FingerprintEffects.MayReflect);
    }

    [Test]
    public async Task InvalidHandle_ReflectsForEveryInstruction()
    {
        using var fp = new FileFingerprint();

        async Task Check(char ch, Action<TestContext> arrange)
        {
            var ctx = new TestContext();
            arrange(ctx);
            await (await Instruction(fp, ch))(ctx);
            await Assert.That(ctx.Reflected).IsTrue();
        }

        await Check('C', ctx => ctx.Push(999));
        await Check('G', ctx => ctx.Push(999));
        await Check('L', ctx => ctx.Push(999));
        await Check('P', ctx => { ctx.Push(999); ctx.PushString("x"); });
        await Check('R', ctx => { ctx.Push(999); ctx.Push(1); });
        await Check('S', ctx => { ctx.Push(999); ctx.Push(0); ctx.Push(0); });
        await Check('W', ctx => { ctx.Push(999); ctx.Push(1); });
    }

    [Test]
    public async Task WrongDirectionAndBadCounts_Reflect()
    {
        var path = Path.GetTempFileName();
        try
        {
            System.IO.File.WriteAllText(path, "abc");
            using var fp = new FileFingerprint();

            // Write-only handle cannot be read.
            var writeCtx = new TestContext();
            var writeHandle = await OpenHandle(fp, writeCtx, path, 1);
            writeCtx.Push(writeHandle);
            await (await Instruction(fp, 'G'))(writeCtx);
            await Assert.That(writeCtx.Reflected).IsTrue();

            var readBytesCtx = new TestContext();
            readBytesCtx.Push(writeHandle);
            readBytesCtx.Push(1);
            await (await Instruction(fp, 'R'))(readBytesCtx);
            await Assert.That(readBytesCtx.Reflected).IsTrue();

            // Read-only handle cannot be written.
            var readCtx = new TestContext { InstructionPointerId = 1 };
            var readHandle = await OpenHandle(fp, readCtx, path, 0);
            readCtx.Push(readHandle);
            readCtx.PushString("x");
            await (await Instruction(fp, 'P'))(readCtx);
            await Assert.That(readCtx.Reflected).IsTrue();

            var writeBytesCtx = new TestContext { InstructionPointerId = 1 };
            writeBytesCtx.Push(readHandle);
            writeBytesCtx.Push(1);
            await (await Instruction(fp, 'W'))(writeBytesCtx);
            await Assert.That(writeBytesCtx.Reflected).IsTrue();

            // Non-positive counts reflect even with a usable handle.
            var zeroRead = new TestContext { InstructionPointerId = 1 };
            zeroRead.Push(readHandle);
            zeroRead.Push(0);
            await (await Instruction(fp, 'R'))(zeroRead);
            await Assert.That(zeroRead.Reflected).IsTrue();

            var negativeWrite = new TestContext();
            negativeWrite.Push(writeHandle);
            negativeWrite.Push(-1);
            await (await Instruction(fp, 'W'))(negativeWrite);
            await Assert.That(negativeWrite.Reflected).IsTrue();
        }
        finally
        {
            if (System.IO.File.Exists(path))
                System.IO.File.Delete(path);
        }
    }

    [Test]
    [Arguments(2)]
    [Arguments(5)]
    public async Task AppendModes_WriteAtEnd(int flags)
    {
        var path = Path.GetTempFileName();
        try
        {
            System.IO.File.WriteAllText(path, "abc");
            using var fp = new FileFingerprint();
            var ctx = new TestContext();
            var handle = await OpenHandle(fp, ctx, path, flags);

            ctx.Push(handle);
            ctx.PushString("X");
            await (await Instruction(fp, 'P'))(ctx);
            await Assert.That(ctx.Reflected).IsFalse();
            await Assert.That(ctx.Pop()).IsEqualTo(handle);

            // Byte writes append too.
            ctx.SetCell(0, 0, 0, 'Y');
            ctx.Push(handle);
            ctx.Push(1);
            await (await Instruction(fp, 'W'))(ctx);
            await Assert.That(ctx.Reflected).IsFalse();
            await Assert.That(ctx.Pop()).IsEqualTo(handle);

            ctx.Push(handle);
            await (await Instruction(fp, 'C'))(ctx);
            await Assert.That(System.IO.File.ReadAllText(path)).IsEqualTo("abcXY");
        }
        finally
        {
            if (System.IO.File.Exists(path))
                System.IO.File.Delete(path);
        }
    }

    [Test]
    public async Task GetString_HandlesCrLfCrLfAndEof()
    {
        var path = Path.GetTempFileName();
        try
        {
            System.IO.File.WriteAllBytes(path, Encoding.ASCII.GetBytes("a\r\nb\rcd\neof"));
            using var fp = new FileFingerprint();
            var ctx = new TestContext();
            var handle = await OpenHandle(fp, ctx, path, 0);

            foreach (var expected in new[] { "a\r\n", "b\r", "cd\n", "eof" })
            {
                ctx.Push(handle);
                await (await Instruction(fp, 'G'))(ctx);
                await Assert.That(ctx.Reflected).IsFalse();
                var length = ctx.Pop();
                await Assert.That(ctx.PopString()).IsEqualTo(expected);
                await Assert.That(length).IsEqualTo(expected.Length);
                await Assert.That(ctx.Pop()).IsEqualTo(handle);
            }
        }
        finally
        {
            if (System.IO.File.Exists(path))
                System.IO.File.Delete(path);
        }
    }

    [Test]
    public async Task Seek_ModesAndErrors()
    {
        var path = Path.GetTempFileName();
        try
        {
            System.IO.File.WriteAllText(path, "abcdef");
            using var fp = new FileFingerprint();
            var ctx = new TestContext();
            var handle = await OpenHandle(fp, ctx, path, 3);

            async Task Seek(int mode, int offset)
            {
                ctx.Push(handle);
                ctx.Push(mode);
                ctx.Push(offset);
                await (await Instruction(fp, 'S'))(ctx);
                await Assert.That(ctx.Pop()).IsEqualTo(handle);
            }

            async Task<long> Location()
            {
                ctx.Push(handle);
                await (await Instruction(fp, 'L'))(ctx);
                var position = ctx.Pop();
                await Assert.That(ctx.Pop()).IsEqualTo(handle);
                return position;
            }

            await Seek(1, 2);   // current + 2
            await Assert.That(await Location()).IsEqualTo(2);
            await Seek(2, -1);  // end - 1
            await Assert.That(await Location()).IsEqualTo(5);
            await Seek(0, 0);   // begin
            await Assert.That(await Location()).IsEqualTo(0);

            ctx.Reflected = false;
            await Seek(9, 0);   // invalid mode
            await Assert.That(ctx.Reflected).IsTrue();

            ctx.Reflected = false;
            await Seek(0, -1);  // before start of file
            await Assert.That(ctx.Reflected).IsTrue();
        }
        finally
        {
            if (System.IO.File.Exists(path))
                System.IO.File.Delete(path);
        }
    }

    [Test]
    public async Task ReadBytes_ShortRead_ReflectsButWritesCells()
    {
        var path = Path.GetTempFileName();
        try
        {
            System.IO.File.WriteAllText(path, "ab");
            using var fp = new FileFingerprint();
            var ctx = new TestContext();
            var handle = await OpenHandle(fp, ctx, path, 0);

            ctx.Push(handle);
            ctx.Push(5);
            await (await Instruction(fp, 'R'))(ctx);
            await Assert.That(ctx.Reflected).IsTrue();
            await Assert.That(ctx.Pop()).IsEqualTo(handle);
            await Assert.That(ctx.GetCell(0, 0, 0)).IsEqualTo('a');
            await Assert.That(ctx.GetCell(1, 0, 0)).IsEqualTo('b');
        }
        finally
        {
            if (System.IO.File.Exists(path))
                System.IO.File.Delete(path);
        }
    }

    [Test]
    public async Task ReadWriteBytes_WithoutSpaceContext_Reflect()
    {
        var path = Path.GetTempFileName();
        try
        {
            using var fp = new FileFingerprint();
            var ctx = new NoSpaceContext();
            ctx.PushVector(0, 0, 0);
            ctx.Push(4);
            ctx.PushString(path);
            await (await Instruction(fp, 'O'))(ctx);
            await Assert.That(ctx.Reflected).IsFalse();
            var handle = ctx.Pop();

            ctx.Push(handle);
            ctx.Push(1);
            await (await Instruction(fp, 'W'))(ctx);
            await Assert.That(ctx.Reflected).IsTrue();
            await Assert.That(ctx.Pop()).IsEqualTo(handle);

            ctx.Reflected = false;
            ctx.Push(handle);
            ctx.Push(1);
            await (await Instruction(fp, 'R'))(ctx);
            await Assert.That(ctx.Reflected).IsTrue();
        }
        finally
        {
            if (System.IO.File.Exists(path))
                System.IO.File.Delete(path);
        }
    }

    [Test]
    public async Task Delete_MissingFile_Reflects()
    {
        using var fp = new FileFingerprint();
        var ctx = new TestContext();
        ctx.PushString(Path.Combine(Path.GetTempPath(), $"funge_file_missing_{Guid.NewGuid():N}"));
        await (await Instruction(fp, 'D'))(ctx);
        await Assert.That(ctx.Reflected).IsTrue();
    }

    [Test]
    public async Task Delete_UndeletableFile_Reflects()
    {
        // /proc files exist but cannot be unlinked.
        if (!IsUnix || !System.IO.File.Exists("/proc/self/status"))
            return;

        using var fp = new FileFingerprint();
        var ctx = new TestContext();
        ctx.PushString("/proc/self/status");
        await (await Instruction(fp, 'D'))(ctx);
        await Assert.That(ctx.Reflected).IsTrue();
    }

    [Test]
    public async Task GetLocation_PositionBeyondInt32_Reflects()
    {
        var path = Path.GetTempFileName();
        try
        {
            using var fp = new FileFingerprint();
            var ctx = new TestContext();
            var handle = await OpenHandle(fp, ctx, path, 3);

            // Seeking beyond EOF is allowed; the position then exceeds int range.
            ctx.Push(handle);
            ctx.Push(0);
            ctx.Push(int.MaxValue);
            await (await Instruction(fp, 'S'))(ctx);
            await Assert.That(ctx.Pop()).IsEqualTo(handle);
            ctx.Push(handle);
            ctx.Push(1);
            ctx.Push(10);
            await (await Instruction(fp, 'S'))(ctx);
            await Assert.That(ctx.Pop()).IsEqualTo(handle);
            await Assert.That(ctx.Reflected).IsFalse();

            ctx.Push(handle);
            await (await Instruction(fp, 'L'))(ctx);
            await Assert.That(ctx.Reflected).IsTrue();
        }
        finally
        {
            if (System.IO.File.Exists(path))
                System.IO.File.Delete(path);
        }
    }

    [Test]
    public async Task CloneTerminateUnknownIds_AndDoubleDispose_AreNoOps()
    {
        var fp = new FileFingerprint();
        fp.OnInstructionPointerCloned(123, 456);
        fp.OnInstructionPointerTerminated(123);
        fp.Dispose();
        fp.Dispose();
        await Assert.That(fp.Handprint).IsEqualTo(0x46494C45);
    }

    [Test]
    public async Task Clone_DeletedFile_Throws()
    {
        // Deleting a still-open file is a Unix behaviour; on Windows the
        // share mode prevents it.
        if (!IsUnix)
            return;

        var keptPath = Path.GetTempFileName();
        var deletedPath = Path.GetTempFileName();
        var fp = new FileFingerprint();
        try
        {
            System.IO.File.WriteAllText(keptPath, "keep");
            System.IO.File.WriteAllText(deletedPath, "gone");
            var parent = new TestContext { InstructionPointerId = 1 };
            var keptHandle = await OpenHandle(fp, parent, keptPath, 0);
            var deletedHandle = await OpenHandle(fp, parent, deletedPath, 0);
            await Assert.That(deletedHandle).IsGreaterThan(keptHandle);

            System.IO.File.Delete(deletedPath);

            // Reopening the deleted file for the child fails; the partial
            // copy (the kept handle) is disposed before rethrowing.
            Assert.Throws<FileNotFoundException>(() => fp.OnInstructionPointerCloned(1, 2));

            // The parent's handles are unaffected.
            parent.Push(keptHandle);
            await (await Instruction(fp, 'L'))(parent);
            await Assert.That(parent.Reflected).IsFalse();
            await Assert.That(parent.Pop()).IsEqualTo(0);
        }
        finally
        {
            SafeDispose(fp);
            if (System.IO.File.Exists(keptPath))
                System.IO.File.Delete(keptPath);
            if (System.IO.File.Exists(deletedPath))
                System.IO.File.Delete(deletedPath);
        }
    }

    [Test]
    public async Task DeviceErrors_Reflect()
    {
        // /dev/full fails every write with ENOSPC and /proc/self/mem fails
        // reads at offset 0 with EIO; both are deterministic on Linux.
        if (!IsUnix || !System.IO.File.Exists("/dev/full") || !System.IO.File.Exists("/proc/self/mem"))
            return;

        // PutString: a write larger than the stream buffer flushes and fails.
        var putFp = new FileFingerprint();
        try
        {
            var ctx = new TestContext();
            var handle = await OpenHandle(putFp, ctx, "/dev/full", 1);
            ctx.Push(handle);
            ctx.PushString(new string('x', 8192));
            await (await Instruction(putFp, 'P'))(ctx);
            await Assert.That(ctx.Reflected).IsTrue();
        }
        finally
        {
            SafeDispose(putFp);
        }

        // WriteBytes: same failing device through the buffer cells.
        var writeFp = new FileFingerprint();
        try
        {
            var ctx = new TestContext();
            var handle = await OpenHandle(writeFp, ctx, "/dev/full", 1);
            ctx.Push(handle);
            ctx.Push(8192);
            await (await Instruction(writeFp, 'W'))(ctx);
            await Assert.That(ctx.Reflected).IsTrue();
        }
        finally
        {
            SafeDispose(writeFp);
        }

        // Close: a small buffered write only fails when Dispose flushes it.
        var closeFp = new FileFingerprint();
        try
        {
            var ctx = new TestContext();
            var handle = await OpenHandle(closeFp, ctx, "/dev/full", 1);
            ctx.Push(handle);
            ctx.PushString("hi");
            await (await Instruction(closeFp, 'P'))(ctx);
            await Assert.That(ctx.Reflected).IsFalse();
            await Assert.That(ctx.Pop()).IsEqualTo(handle);

            ctx.Push(handle);
            await (await Instruction(closeFp, 'C'))(ctx);
            await Assert.That(ctx.Reflected).IsTrue();
        }
        finally
        {
            SafeDispose(closeFp);
        }

        // GetString / ReadBytes: reads from /proc/self/mem fail.
        var readFp = new FileFingerprint();
        try
        {
            var ctx = new TestContext();
            var handle = await OpenHandle(readFp, ctx, "/proc/self/mem", 0);

            ctx.Push(handle);
            await (await Instruction(readFp, 'G'))(ctx);
            await Assert.That(ctx.Reflected).IsTrue();
            await Assert.That(ctx.Pop()).IsEqualTo(handle);

            ctx.Reflected = false;
            ctx.Push(handle);
            ctx.Push(4);
            await (await Instruction(readFp, 'R'))(ctx);
            await Assert.That(ctx.Reflected).IsTrue();
        }
        finally
        {
            SafeDispose(readFp);
        }
    }

    [Test]
    public async Task StateCapture_DeclinesWhileHandleOpen_ThenCapturesCounters()
    {
        var path = Path.GetTempFileName();
        try
        {
            using var fp = new FileFingerprint();
            var ctx = new TestContext();
            var handle = await OpenHandle(fp, ctx, path, 1);

            await Assert.That(fp.TryCaptureState(out var declined)).IsFalse();
            await Assert.That(declined.Count).IsEqualTo(0);
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => Task.Run(() => fp.RestoreState([])));

            ctx.Push(handle);
            await (await Instruction(fp, 'C'))(ctx);
            await Assert.That(fp.TryCaptureState(out var entries)).IsTrue();
            await Assert.That(entries.Count).IsEqualTo(1);
            // Next handle counter survives the round trip.
            await Assert.That(entries[0].Values[0]).IsEqualTo(handle + 1);

            using var restored = new FileFingerprint();
            restored.RestoreState(entries);
            var restoredCtx = new TestContext();
            var restoredHandle = await OpenHandle(restored, restoredCtx, path, 1);
            await Assert.That(restoredHandle).IsEqualTo(handle + 1);
        }
        finally
        {
            if (System.IO.File.Exists(path))
                System.IO.File.Delete(path);
        }
    }

    [Test]
    public async Task StateCapture_InvalidEntries_Throw()
    {
        using var fp = new FileFingerprint();
        await Assert.ThrowsAsync<ArgumentNullException>(
            () => Task.Run(() => fp.RestoreState(null!)));
        await Assert.ThrowsAsync<ArgumentException>(
            () => Task.Run(() => fp.RestoreState([new FingerprintStateEntry(-1, [1])])));
        await Assert.ThrowsAsync<ArgumentException>(
            () => Task.Run(() => fp.RestoreState([new FingerprintStateEntry(1, [])])));
        await Assert.ThrowsAsync<ArgumentException>(
            () => Task.Run(() => fp.RestoreState([new FingerprintStateEntry(1, [0])])));
        await Assert.ThrowsAsync<ArgumentException>(
            () => Task.Run(() => fp.RestoreState(
                [new FingerprintStateEntry(1, [1]), new FingerprintStateEntry(1, [2])])));
    }

}
