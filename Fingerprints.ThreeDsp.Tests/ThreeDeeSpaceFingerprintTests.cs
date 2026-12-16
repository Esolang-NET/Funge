using FingerprintInstruction = System.Func<Esolang.Funge.IFungeExecutionContext, System.Threading.Tasks.ValueTask>;
namespace Esolang.Funge.Fingerprints.ThreeDsp;

sealed class TestContext : IFungeExecutionContext, IFungeVectorContext, IFungeSpaceContext
{
    readonly Stack<int> _stack = new();
    readonly Dictionary<(int, int, int), int> _space = [];
    public bool Reflected { get; set; }

    public void Push(int value) => _stack.Push(value);
    public int Pop() => _stack.Count > 0 ? _stack.Pop() : 0;
    public int Peek() => _stack.Count > 0 ? _stack.Peek() : 0;
    public void Reflect() => Reflected = true;

    public int Dimensions => 3;
    public int GetCell(int x, int y, int z) => _space.TryGetValue((x, y, z), out var v) ? v : 0;
    public void SetCell(int x, int y, int z, int value) => _space[(x, y, z)] = value;

    public (int X, int Y, int Z) PopVector()
    {
        var z = Pop(); var y = Pop(); var x = Pop();
        return (x, y, z);
    }

    public void PushVector(int x, int y, int z) { Push(x); Push(y); Push(z); }
}

sealed class BasicContext : IFungeExecutionContext
{
    readonly Stack<int> _stack = new();
    public bool Reflected { get; set; }
    public void Push(int value) => _stack.Push(value);
    public int Pop() => _stack.Count > 0 ? _stack.Pop() : 0;
    public int Peek() => _stack.Count > 0 ? _stack.Peek() : 0;
    public void Reflect() => Reflected = true;
}


// Vector without space capability (matrix handlers restore operands).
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
        var z = Pop(); var y = Pop(); var x = Pop();
        return (x, y, z);
    }

    public void PushVector(int x, int y, int z) { Push(x); Push(y); Push(z); }
}

public class ThreeDeeSpaceFingerprintTests
{
    static async Task<FingerprintInstruction> Instruction(ThreeDeeSpaceFingerprint fp, char ch)
    {
        await Assert.That(fp.Instructions.TryGetValue(ch, out var instr)).IsTrue();
        return instr.Handler;
    }

    static int SingleToInt32Bits(float value)
    {
#if NETSTANDARD2_1_OR_GREATER || NET5_0_OR_GREATER || NETCOREAPP3_0_OR_GREATER
        return BitConverter.SingleToInt32Bits(value);
#else
        var bytes = BitConverter.GetBytes(value);
        return BitConverter.ToInt32(bytes, 0);
#endif
    }

    static float Int32BitsToSingle(int bits)
    {
#if NETSTANDARD2_1_OR_GREATER || NET5_0_OR_GREATER || NETCOREAPP3_0_OR_GREATER
        return BitConverter.Int32BitsToSingle(bits);
#else
        var bytes = BitConverter.GetBytes(bits);
        return BitConverter.ToSingle(bytes, 0);
#endif
    }

    static void PushFloat(TestContext ctx, float value)
        => ctx.Push(SingleToInt32Bits(value));

    static float PopFloat(TestContext ctx)
        => Int32BitsToSingle(ctx.Pop());

    static void PushVec3(TestContext ctx, float x, float y, float z)
    {
        PushFloat(ctx, x);
        PushFloat(ctx, y);
        PushFloat(ctx, z);
    }

    static (float X, float Y, float Z) PopVec3(TestContext ctx)
    {
        var z = PopFloat(ctx);
        var y = PopFloat(ctx);
        var x = PopFloat(ctx);
        return (x, y, z);
    }

    [Test]
    public async Task Handprint_IsCorrect()
        => await Assert.That(new ThreeDeeSpaceFingerprint().Handprint).IsEqualTo(0x33445350);

    [Test]
    public async Task Instruction_A_AddVectors()
    {
        var fp = new ThreeDeeSpaceFingerprint();
        var ctx = new TestContext();
        PushVec3(ctx, 1f, 2f, 3f);
        PushVec3(ctx, 4f, 5f, 6f);
        await (await Instruction(fp, 'A'))(ctx);
        var (rX, rY, rZ) = PopVec3(ctx);
        await Assert.That(rX).IsEqualTo(5f).Within(0.0001f);
        await Assert.That(rY).IsEqualTo(7f).Within(0.0001f);
        await Assert.That(rZ).IsEqualTo(9f).Within(0.0001f);
        await Assert.That(ctx.Reflected).IsFalse();
    }

    [Test]
    public async Task Instruction_B_SubtractVectors()
    {
        var fp = new ThreeDeeSpaceFingerprint();
        var ctx = new TestContext();
        PushVec3(ctx, 5f, 7f, 9f);
        PushVec3(ctx, 1f, 2f, 3f);
        await (await Instruction(fp, 'B'))(ctx);
        var (rX, rY, rZ) = PopVec3(ctx);
        await Assert.That(rX).IsEqualTo(4f).Within(0.0001f);
        await Assert.That(rY).IsEqualTo(5f).Within(0.0001f);
        await Assert.That(rZ).IsEqualTo(6f).Within(0.0001f);
        await Assert.That(ctx.Reflected).IsFalse();
    }

    [Test]
    public async Task Instruction_D_DotProduct()
    {
        var fp = new ThreeDeeSpaceFingerprint();
        var ctx = new TestContext();
        PushVec3(ctx, 1f, 0f, 0f);
        PushVec3(ctx, 1f, 0f, 0f);
        await (await Instruction(fp, 'D'))(ctx);
        await Assert.That(PopFloat(ctx)).IsEqualTo(1.0f).Within(0.0001f);
        await Assert.That(ctx.Reflected).IsFalse();
    }

    [Test]
    public async Task Instruction_L_Length()
    {
        var fp = new ThreeDeeSpaceFingerprint();
        var ctx = new TestContext();
        PushVec3(ctx, 3f, 4f, 0f);
        await (await Instruction(fp, 'L'))(ctx);
        await Assert.That(PopFloat(ctx)).IsEqualTo(5f).Within(0.0001f);
        await Assert.That(ctx.Reflected).IsFalse();
    }

    [Test]
    public async Task Instruction_N_Normalize()
    {
        var fp = new ThreeDeeSpaceFingerprint();
        var ctx = new TestContext();
        PushVec3(ctx, 3f, 0f, 0f);
        await (await Instruction(fp, 'N'))(ctx);
        var (rX, rY, rZ) = PopVec3(ctx);
        await Assert.That(rX).IsEqualTo(1.0f).Within(0.0001f);
        await Assert.That(rY).IsEqualTo(0.0f).Within(0.0001f);
        await Assert.That(rZ).IsEqualTo(0.0f).Within(0.0001f);
        await Assert.That(ctx.Reflected).IsFalse();
    }

    [Test]
    public async Task Instruction_U_Duplicate()
    {
        var fp = new ThreeDeeSpaceFingerprint();
        var ctx = new TestContext();
        PushVec3(ctx, 1f, 2f, 3f);
        await (await Instruction(fp, 'U'))(ctx);
        var (v1X, _, _) = PopVec3(ctx);
        var (v2X, _, _) = PopVec3(ctx);
        await Assert.That(v1X).IsEqualTo(1f).Within(0.0001f);
        await Assert.That(v2X).IsEqualTo(1f).Within(0.0001f);
        await Assert.That(ctx.Reflected).IsFalse();
    }

    [Test]
    public async Task Instruction_Z_Scale()
    {
        var fp = new ThreeDeeSpaceFingerprint();
        var ctx = new TestContext();
        PushVec3(ctx, 1f, 2f, 3f);
        PushFloat(ctx, 2f);
        await (await Instruction(fp, 'Z'))(ctx);
        var (rX, rY, rZ) = PopVec3(ctx);
        await Assert.That(rX).IsEqualTo(2f).Within(0.0001f);
        await Assert.That(rY).IsEqualTo(4f).Within(0.0001f);
        await Assert.That(rZ).IsEqualTo(6f).Within(0.0001f);
        await Assert.That(ctx.Reflected).IsFalse();
    }

    [Test]
    public async Task Instruction_C_CrossProduct()
    {
        var fp = new ThreeDeeSpaceFingerprint();
        var ctx = new TestContext();
        PushVec3(ctx, 1f, 0f, 0f); // a
        PushVec3(ctx, 0f, 1f, 0f); // b
        await (await Instruction(fp, 'C'))(ctx);
        var (rX, rY, rZ) = PopVec3(ctx);
        // (1,0,0) x (0,1,0) = (0,0,1)
        await Assert.That(rX).IsEqualTo(0f).Within(0.0001f);
        await Assert.That(rY).IsEqualTo(0f).Within(0.0001f);
        await Assert.That(rZ).IsEqualTo(1f).Within(0.0001f);
        await Assert.That(ctx.Reflected).IsFalse();
    }

    [Test]
    public async Task Instruction_P_NoContexts_Reflects()
    {
        var fp = new ThreeDeeSpaceFingerprint();
        var ctx = new BasicContext();
        await (await Instruction(fp, 'P'))(ctx);
        await Assert.That(ctx.Reflected).IsTrue();
    }

    [Test]
    public async Task Instruction_M_ComponentMultiply()
    {
        var fp = new ThreeDeeSpaceFingerprint();
        var ctx = new TestContext();
        PushVec3(ctx, 1f, 2f, 3f);
        PushVec3(ctx, 4f, 5f, 6f);
        await (await Instruction(fp, 'M'))(ctx);
        var (rX, rY, rZ) = PopVec3(ctx);
        await Assert.That(rX).IsEqualTo(4f).Within(0.0001f);
        await Assert.That(rY).IsEqualTo(10f).Within(0.0001f);
        await Assert.That(rZ).IsEqualTo(18f).Within(0.0001f);
        await Assert.That(ctx.Reflected).IsFalse();
    }

    [Test]
    public async Task Instruction_N_NormalizeZeroVector_StaysZero()
    {
        var fp = new ThreeDeeSpaceFingerprint();
        var ctx = new TestContext();
        PushVec3(ctx, 0f, 0f, 0f);
        await (await Instruction(fp, 'N'))(ctx);
        var (rX, rY, rZ) = PopVec3(ctx);
        await Assert.That(rX).IsEqualTo(0f).Within(0.0001f);
        await Assert.That(rY).IsEqualTo(0f).Within(0.0001f);
        await Assert.That(rZ).IsEqualTo(0f).Within(0.0001f);
    }

    [Test]
    public async Task Instruction_V_PerspectiveDivide()
    {
        var fp = new ThreeDeeSpaceFingerprint();
        var ctx = new TestContext();
        PushVec3(ctx, 4f, 6f, 2f);
        await (await Instruction(fp, 'V'))(ctx);
        var y = PopFloat(ctx);
        var x = PopFloat(ctx);
        await Assert.That(x).IsEqualTo(2f).Within(0.0001f);
        await Assert.That(y).IsEqualTo(3f).Within(0.0001f);

        // z == 0 divides by 1 instead of producing infinity.
        PushVec3(ctx, 4f, 6f, 0f);
        await (await Instruction(fp, 'V'))(ctx);
        y = PopFloat(ctx);
        x = PopFloat(ctx);
        await Assert.That(x).IsEqualTo(4f).Within(0.0001f);
        await Assert.That(y).IsEqualTo(6f).Within(0.0001f);
        await Assert.That(ctx.Reflected).IsFalse();
    }

    static void SetMatrixCell(TestContext ctx, int originX, int originY, int row, int col, float value)
        => ctx.SetCell(originX + col, originY + row, 0, SingleToInt32Bits(value));

    static float GetMatrixCell(TestContext ctx, int originX, int originY, int row, int col)
        => Int32BitsToSingle(ctx.GetCell(originX + col, originY + row, 0));

    static void SetIdentity(TestContext ctx, int originX, int originY)
    {
        for (var i = 0; i < 4; i++)
            SetMatrixCell(ctx, originX, originY, i, i, 1f);
    }

    [Test]
    public async Task Instruction_P_CopyMatrix()
    {
        var fp = new ThreeDeeSpaceFingerprint();
        var ctx = new TestContext();
        SetIdentity(ctx, 0, 0);
        SetMatrixCell(ctx, 0, 0, 0, 3, 7f);
        ctx.PushVector(0, 0, 0);   // source (below)
        ctx.PushVector(10, 10, 0); // destination (on top)
        await (await Instruction(fp, 'P'))(ctx);
        await Assert.That(ctx.Reflected).IsFalse();
        await Assert.That(GetMatrixCell(ctx, 10, 10, 0, 0)).IsEqualTo(1f).Within(0.0001f);
        await Assert.That(GetMatrixCell(ctx, 10, 10, 0, 3)).IsEqualTo(7f).Within(0.0001f);
        await Assert.That(GetMatrixCell(ctx, 10, 10, 3, 3)).IsEqualTo(1f).Within(0.0001f);
    }

    [Test]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    public async Task Instruction_R_RotationMatrix_PerAxis(int axis)
    {
        var fp = new ThreeDeeSpaceFingerprint();
        var ctx = new TestContext();
        PushFloat(ctx, 90f);       // angle (below)
        ctx.Push(axis);            // axis
        ctx.PushVector(0, 0, 0);   // destination (on top)
        await (await Instruction(fp, 'R'))(ctx);
        await Assert.That(ctx.Reflected).IsFalse();
        // The rotation axis itself is preserved and w stays 1; a 90 degree
        // rotation has cos ~= 0 and |sin| ~= 1 off the diagonal.
        await Assert.That(GetMatrixCell(ctx, 0, 0, axis - 1, axis - 1)).IsEqualTo(1f).Within(0.0001f);
        await Assert.That(GetMatrixCell(ctx, 0, 0, 3, 3)).IsEqualTo(1f).Within(0.0001f);
        var offDiagonal = 0f;
        for (var row = 0; row < 3; row++)
            for (var col = 0; col < 3; col++)
                if (row != col)
                    offDiagonal += Math.Abs(GetMatrixCell(ctx, 0, 0, row, col));
        await Assert.That(offDiagonal).IsEqualTo(2f).Within(0.001f);
    }

    [Test]
    public async Task Instruction_R_InvalidAxis_Reflects()
    {
        var fp = new ThreeDeeSpaceFingerprint();
        var ctx = new TestContext();
        PushFloat(ctx, 45f);
        ctx.Push(9);
        ctx.PushVector(0, 0, 0);
        await (await Instruction(fp, 'R'))(ctx);
        await Assert.That(ctx.Reflected).IsTrue();
    }

    [Test]
    public async Task Instruction_S_ScaleMatrix()
    {
        var fp = new ThreeDeeSpaceFingerprint();
        var ctx = new TestContext();
        PushVec3(ctx, 2f, 3f, 4f); // scale (below)
        ctx.PushVector(0, 0, 0);   // destination (on top)
        await (await Instruction(fp, 'S'))(ctx);
        await Assert.That(ctx.Reflected).IsFalse();
        await Assert.That(GetMatrixCell(ctx, 0, 0, 0, 0)).IsEqualTo(2f).Within(0.0001f);
        await Assert.That(GetMatrixCell(ctx, 0, 0, 1, 1)).IsEqualTo(3f).Within(0.0001f);
        await Assert.That(GetMatrixCell(ctx, 0, 0, 2, 2)).IsEqualTo(4f).Within(0.0001f);
        await Assert.That(GetMatrixCell(ctx, 0, 0, 3, 3)).IsEqualTo(1f).Within(0.0001f);
    }

    [Test]
    public async Task Instruction_T_TranslationMatrix()
    {
        var fp = new ThreeDeeSpaceFingerprint();
        var ctx = new TestContext();
        PushVec3(ctx, 5f, 6f, 7f); // offset (below)
        ctx.PushVector(0, 0, 0);   // destination (on top)
        await (await Instruction(fp, 'T'))(ctx);
        await Assert.That(ctx.Reflected).IsFalse();
        await Assert.That(GetMatrixCell(ctx, 0, 0, 0, 0)).IsEqualTo(1f).Within(0.0001f);
        await Assert.That(GetMatrixCell(ctx, 0, 0, 0, 3)).IsEqualTo(5f).Within(0.0001f);
        await Assert.That(GetMatrixCell(ctx, 0, 0, 1, 3)).IsEqualTo(6f).Within(0.0001f);
        await Assert.That(GetMatrixCell(ctx, 0, 0, 2, 3)).IsEqualTo(7f).Within(0.0001f);
        await Assert.That(GetMatrixCell(ctx, 0, 0, 3, 3)).IsEqualTo(1f).Within(0.0001f);
    }

    [Test]
    public async Task Instruction_X_TransformVector()
    {
        var fp = new ThreeDeeSpaceFingerprint();
        var ctx = new TestContext();
        SetIdentity(ctx, 0, 0);
        // Translation row (row vector convention): w row adds (10, 20, 30).
        SetMatrixCell(ctx, 0, 0, 3, 0, 10f);
        SetMatrixCell(ctx, 0, 0, 3, 1, 20f);
        SetMatrixCell(ctx, 0, 0, 3, 2, 30f);
        PushVec3(ctx, 1f, 2f, 3f); // vector (below)
        ctx.PushVector(0, 0, 0);   // matrix source (on top)
        await (await Instruction(fp, 'X'))(ctx);
        await Assert.That(ctx.Reflected).IsFalse();
        var (rX, rY, rZ) = PopVec3(ctx);
        await Assert.That(rX).IsEqualTo(11f).Within(0.0001f);
        await Assert.That(rY).IsEqualTo(22f).Within(0.0001f);
        await Assert.That(rZ).IsEqualTo(33f).Within(0.0001f);
    }

    [Test]
    public async Task Instruction_Y_MultiplyMatrices()
    {
        var fp = new ThreeDeeSpaceFingerprint();
        var ctx = new TestContext();
        // A = scale (2, 3, 4) at (0, 0); B = identity at (10, 0); target (20, 0).
        SetMatrixCell(ctx, 0, 0, 0, 0, 2f);
        SetMatrixCell(ctx, 0, 0, 1, 1, 3f);
        SetMatrixCell(ctx, 0, 0, 2, 2, 4f);
        SetMatrixCell(ctx, 0, 0, 3, 3, 1f);
        SetIdentity(ctx, 10, 0);
        ctx.PushVector(0, 0, 0);   // A (below)
        ctx.PushVector(10, 0, 0);  // B
        ctx.PushVector(20, 0, 0);  // target (on top)
        await (await Instruction(fp, 'Y'))(ctx);
        await Assert.That(ctx.Reflected).IsFalse();
        await Assert.That(GetMatrixCell(ctx, 20, 0, 0, 0)).IsEqualTo(2f).Within(0.0001f);
        await Assert.That(GetMatrixCell(ctx, 20, 0, 1, 1)).IsEqualTo(3f).Within(0.0001f);
        await Assert.That(GetMatrixCell(ctx, 20, 0, 2, 2)).IsEqualTo(4f).Within(0.0001f);
        await Assert.That(GetMatrixCell(ctx, 20, 0, 3, 3)).IsEqualTo(1f).Within(0.0001f);
    }

    [Test]
    public async Task MatrixInstructions_NoSpaceContext_Reflect()
    {
        var fp = new ThreeDeeSpaceFingerprint();
        foreach (var ch in "PRSTXY")
        {
            var ctx = new BasicContext();
            await (await Instruction(fp, ch))(ctx);
            await Assert.That(ctx.Reflected).IsTrue();
        }
    }

    [Test]
    public async Task MatrixInstructions_VectorWithoutSpace_RestoresStackAndReflects()
    {
        var fp = new ThreeDeeSpaceFingerprint();
        foreach (var ch in "PRSTXY")
        {
            var ctx = new VectorOnlyContext();
            for (var i = 1; i <= 9; i++)
                ctx.Push(i);
            await (await Instruction(fp, ch))(ctx);
            await Assert.That(ctx.Reflected).IsTrue();
            for (var i = 9; i >= 1; i--)
                await Assert.That(ctx.Pop()).IsEqualTo(i);
        }
    }

    [Test]
    public async Task Descriptors_DeclareOperandsAndEffects()
    {
        var fp = new ThreeDeeSpaceFingerprint();
        // c = Cell, v = Vector, in pop order.
        var expected = new Dictionary<char, (string Operands, FingerprintEffects Effects)>
        {
            ['A'] = ("cccccc", FingerprintEffects.None),
            ['B'] = ("cccccc", FingerprintEffects.None),
            ['C'] = ("cccccc", FingerprintEffects.None),
            ['D'] = ("cccccc", FingerprintEffects.None),
            ['L'] = ("ccc", FingerprintEffects.None),
            ['M'] = ("cccccc", FingerprintEffects.None),
            ['N'] = ("ccc", FingerprintEffects.None),
            ['P'] = ("vv", FingerprintEffects.SpaceRead | FingerprintEffects.SpaceWrite | FingerprintEffects.MayReflect),
            ['R'] = ("vcc", FingerprintEffects.SpaceWrite | FingerprintEffects.MayReflect),
            ['S'] = ("vccc", FingerprintEffects.SpaceWrite | FingerprintEffects.MayReflect),
            ['T'] = ("vccc", FingerprintEffects.SpaceWrite | FingerprintEffects.MayReflect),
            ['U'] = ("ccc", FingerprintEffects.None),
            ['V'] = ("ccc", FingerprintEffects.None),
            ['X'] = ("vccc", FingerprintEffects.SpaceRead | FingerprintEffects.MayReflect),
            ['Y'] = ("vvv", FingerprintEffects.SpaceRead | FingerprintEffects.SpaceWrite | FingerprintEffects.MayReflect),
            ['Z'] = ("cccc", FingerprintEffects.None),
        };
        await Assert.That(fp.Instructions.Count).IsEqualTo(expected.Count);
        foreach (var (ch, (operands, effects)) in expected)
        {
            var descriptor = fp.Instructions[ch].Descriptor;
            await Assert.That(descriptor.IsUnknown).IsFalse();
            var actual = string.Concat(descriptor.Operands.Select(
                static o => o.Kind == FingerprintOperandKind.Vector ? "v" : "c"));
            await Assert.That(actual).IsEqualTo(operands);
            await Assert.That(descriptor.Effects).IsEqualTo(effects);
        }
    }
}
