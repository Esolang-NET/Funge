namespace Esolang.Funge.Fingerprints.ThreeDsp;

/// <summary>
/// Provides the standard Funge-98 <c>3DSP</c> fingerprint (handprint <c>0x33445350</c>).
/// </summary>
public sealed partial class ThreeDeeSpaceFingerprint(string? name = null) : IFingerprint
{
    /// <summary>
    /// Gets the default name of the fingerprint, which is <c>"3DSP"</c>.
    /// </summary>
    public const string NAME = "3DSP";

    /// <inheritdoc/>
    public int Handprint { get; } = FingerprintHandprint.Compute(name ?? NAME);

    // Float vec3 operands are three plain cells (float bits, popped z, y, x):
    // the original handlers did not require IFungeVectorContext for them, so
    // they are declared as Cell operands rather than VectorOperand (which
    // would make the adapter reflect without a vector context). Only the
    // matrix address operands, originally popped via PopVector(), are
    // VectorOperand; the adapter then checks the vector capability before
    // popping, as the original TryGetSpaceVector check did. When the space
    // capability is missing the adapter has already popped, so handlers
    // push the operands back before reflecting to restore the stack state
    // the original pre-pop capability check left behind.
    static float F(int bits) => FloatHelper.FromBits(bits);

    static void PushFloat(IFungeExecutionContext ctx, float value)
        => ctx.Push(FloatHelper.ToBits(value));

    // Push vec3: push x, y, z (z on top)
    static void PushVec3(IFungeExecutionContext ctx, float x, float y, float z)
    {
        PushFloat(ctx, x);
        PushFloat(ctx, y);
        PushFloat(ctx, z);
    }

    static void RestoreVector(IFungeExecutionContext ctx, VectorOperand vector)
    {
        ctx.Push(vector.X);
        ctx.Push(vector.Y);
        ctx.Push(vector.Z);
    }

    // Read 4x4 matrix from funge space at (x0,y0,z0): cell at (x0+col, y0+row, z0)
    static float[,] ReadMatrix(IFungeSpaceContext space, int x0, int y0, int z0)
    {
        var m = new float[4, 4];
        for (var row = 0; row < 4; row++)
            for (var col = 0; col < 4; col++)
                m[row, col] = FloatHelper.FromBits(space.GetCell(x0 + col, y0 + row, z0));
        return m;
    }

    // Write 4x4 matrix to funge space at (x0,y0,z0)
    static void WriteMatrix(IFungeSpaceContext space, int x0, int y0, int z0, float[,] m)
    {
        for (var row = 0; row < 4; row++)
            for (var col = 0; col < 4; col++)
                space.SetCell(x0 + col, y0 + row, z0, FloatHelper.ToBits(m[row, col]));
    }

    [FingerprintInstruction('A', Description = "Add vectors")]
    static void Add(IFungeExecutionContext ctx, int bz, int by, int bx, int az, int ay, int ax)
        => PushVec3(ctx, F(ax) + F(bx), F(ay) + F(by), F(az) + F(bz));

    [FingerprintInstruction('B', Description = "Subtract vectors")]
    static void Subtract(IFungeExecutionContext ctx, int bz, int by, int bx, int az, int ay, int ax)
        => PushVec3(ctx, F(ax) - F(bx), F(ay) - F(by), F(az) - F(bz));

    [FingerprintInstruction('C', Description = "Cross product")]
    static void Cross(IFungeExecutionContext ctx, int bz, int by, int bx, int az, int ay, int ax)
        => PushVec3(ctx,
            F(ay) * F(bz) - F(az) * F(by),
            F(az) * F(bx) - F(ax) * F(bz),
            F(ax) * F(by) - F(ay) * F(bx));

    [FingerprintInstruction('D', Description = "Dot product → FPSP")]
    static void Dot(IFungeExecutionContext ctx, int bz, int by, int bx, int az, int ay, int ax)
        => PushFloat(ctx, F(ax) * F(bx) + F(ay) * F(by) + F(az) * F(bz));

    [FingerprintInstruction('L', Description = "Length → FPSP")]
    static void Length(IFungeExecutionContext ctx, int az, int ay, int ax)
        => PushFloat(ctx, FloatHelper.Sqrt(F(ax) * F(ax) + F(ay) * F(ay) + F(az) * F(az)));

    [FingerprintInstruction('M', Description = "Component-wise multiply")]
    static void ComponentMultiply(IFungeExecutionContext ctx, int bz, int by, int bx, int az, int ay, int ax)
        => PushVec3(ctx, F(ax) * F(bx), F(ay) * F(by), F(az) * F(bz));

    [FingerprintInstruction('N', Description = "Normalize (or zero if zero-length)")]
    static void Normalize(IFungeExecutionContext ctx, int az, int ay, int ax)
    {
        var len = FloatHelper.Sqrt(F(ax) * F(ax) + F(ay) * F(ay) + F(az) * F(az));
        if (len == 0f)
            PushVec3(ctx, 0f, 0f, 0f);
        else
            PushVec3(ctx, F(ax) / len, F(ay) / len, F(az) / len);
    }

    [FingerprintInstruction('P', Effects = FingerprintEffects.SpaceRead | FingerprintEffects.SpaceWrite | FingerprintEffects.MayReflect,
        Description = "Copy 4×4 matrix in space; reflect if no IFungeSpaceContext/VectorContext")]
    static void CopyMatrix(IFungeExecutionContext ctx, VectorOperand dst, VectorOperand src)
    {
        if (ctx is not IFungeSpaceContext space)
        {
            RestoreVector(ctx, src);
            RestoreVector(ctx, dst);
            ctx.Reflect();
            return;
        }

        var m = ReadMatrix(space, src.X, src.Y, src.Z);
        WriteMatrix(space, dst.X, dst.Y, dst.Z, m);
    }

    [FingerprintInstruction('R', Effects = FingerprintEffects.SpaceWrite | FingerprintEffects.MayReflect,
        Description = "Write rotation matrix; reflect if axis not in {1,2,3}")]
    static void RotationMatrix(IFungeExecutionContext ctx, VectorOperand dst, int axis, int angleBits)
    {
        if (ctx is not IFungeSpaceContext space)
        {
            ctx.Push(angleBits);
            ctx.Push(axis);
            RestoreVector(ctx, dst);
            ctx.Reflect();
            return;
        }

        var angle = F(angleBits) * FloatHelper.Pi() / 180f;
        var c = FloatHelper.Cos(angle);
        var s = FloatHelper.Sin(angle);

        var m = new float[4, 4];
        m[3, 3] = 1f;

        switch (axis)
        {
            case 1: // X axis
                m[0, 0] = 1f;
                m[1, 1] = c; m[1, 2] = -s;
                m[2, 1] = s; m[2, 2] = c;
                break;
            case 2: // Y axis
                m[0, 0] = c; m[0, 2] = s;
                m[1, 1] = 1f;
                m[2, 0] = -s; m[2, 2] = c;
                break;
            case 3: // Z axis
                m[0, 0] = c; m[0, 1] = -s;
                m[1, 0] = s; m[1, 1] = c;
                m[2, 2] = 1f;
                break;
            default:
                // The operands stay popped, as in the original handler.
                ctx.Reflect();
                return;
        }

        WriteMatrix(space, dst.X, dst.Y, dst.Z, m);
    }

    [FingerprintInstruction('S', Effects = FingerprintEffects.SpaceWrite | FingerprintEffects.MayReflect,
        Description = "Write scale matrix (diagonal sx,sy,sz,1)")]
    static void ScaleMatrix(IFungeExecutionContext ctx, VectorOperand dst, int sz, int sy, int sx)
    {
        if (ctx is not IFungeSpaceContext space)
        {
            ctx.Push(sx);
            ctx.Push(sy);
            ctx.Push(sz);
            RestoreVector(ctx, dst);
            ctx.Reflect();
            return;
        }

        var m = new float[4, 4];
        m[0, 0] = F(sx);
        m[1, 1] = F(sy);
        m[2, 2] = F(sz);
        m[3, 3] = 1f;
        WriteMatrix(space, dst.X, dst.Y, dst.Z, m);
    }

    [FingerprintInstruction('T', Effects = FingerprintEffects.SpaceWrite | FingerprintEffects.MayReflect, Description = "Write translation matrix")]
    static void TranslationMatrix(IFungeExecutionContext ctx, VectorOperand dst, int oz, int oy, int ox)
    {
        if (ctx is not IFungeSpaceContext space)
        {
            ctx.Push(ox);
            ctx.Push(oy);
            ctx.Push(oz);
            RestoreVector(ctx, dst);
            ctx.Reflect();
            return;
        }

        var m = new float[4, 4];
        m[0, 0] = 1f; m[1, 1] = 1f; m[2, 2] = 1f; m[3, 3] = 1f;
        m[0, 3] = F(ox);
        m[1, 3] = F(oy);
        m[2, 3] = F(oz);
        WriteMatrix(space, dst.X, dst.Y, dst.Z, m);
    }

    [FingerprintInstruction('U', Description = "Duplicate vector")]
    static void Duplicate(IFungeExecutionContext ctx, int az, int ay, int ax)
    {
        PushVec3(ctx, F(ax), F(ay), F(az));
        PushVec3(ctx, F(ax), F(ay), F(az));
    }

    [FingerprintInstruction('V', Description = "Perspective: pop vec, push ax/az, ay/az (az==0 treated as 1)")]
    static void Perspective(IFungeExecutionContext ctx, int az, int ay, int ax)
    {
        var divisor = F(az) == 0f ? 1f : F(az);
        PushFloat(ctx, F(ax) / divisor);
        PushFloat(ctx, F(ay) / divisor);
    }

    [FingerprintInstruction('X', Effects = FingerprintEffects.SpaceRead | FingerprintEffects.MayReflect, Description = "Transform row vector by 4×4 matrix")]
    static void TransformVector(IFungeExecutionContext ctx, VectorOperand src, int az, int ay, int ax)
    {
        if (ctx is not IFungeSpaceContext space)
        {
            ctx.Push(ax);
            ctx.Push(ay);
            ctx.Push(az);
            RestoreVector(ctx, src);
            ctx.Reflect();
            return;
        }

        var m = ReadMatrix(space, src.X, src.Y, src.Z);

        // Treat a as row vector (1x4) with w=1, multiply by matrix M
        var rx = F(ax) * m[0, 0] + F(ay) * m[1, 0] + F(az) * m[2, 0] + m[3, 0];
        var ry = F(ax) * m[0, 1] + F(ay) * m[1, 1] + F(az) * m[2, 1] + m[3, 1];
        var rz = F(ax) * m[0, 2] + F(ay) * m[1, 2] + F(az) * m[2, 2] + m[3, 2];
        PushVec3(ctx, rx, ry, rz);
    }

    [FingerprintInstruction('Y', Effects = FingerprintEffects.SpaceRead | FingerprintEffects.SpaceWrite | FingerprintEffects.MayReflect,
        Description = "Multiply matrices: result = B*A, write to target")]
    static void MultiplyMatrices(IFungeExecutionContext ctx, VectorOperand tgt, VectorOperand sb, VectorOperand sa)
    {
        if (ctx is not IFungeSpaceContext space)
        {
            RestoreVector(ctx, sa);
            RestoreVector(ctx, sb);
            RestoreVector(ctx, tgt);
            ctx.Reflect();
            return;
        }

        var a = ReadMatrix(space, sa.X, sa.Y, sa.Z);
        var b = ReadMatrix(space, sb.X, sb.Y, sb.Z);
        var result = new float[4, 4];

        for (var row = 0; row < 4; row++)
            for (var col = 0; col < 4; col++)
                for (var k = 0; k < 4; k++)
                    result[row, col] += a[row, k] * b[k, col];

        WriteMatrix(space, tgt.X, tgt.Y, tgt.Z, result);
    }

    [FingerprintInstruction('Z', Description = "Scale vector by scalar (FPSP)")]
    static void Scale(IFungeExecutionContext ctx, int nBits, int az, int ay, int ax)
        => PushVec3(ctx, F(nBits) * F(ax), F(nBits) * F(ay), F(nBits) * F(az));
}
