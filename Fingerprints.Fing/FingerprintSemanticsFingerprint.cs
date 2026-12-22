
using Esolang.Funge;

// FING declares its instructions by hand (FingerprintBuilder)
// instead of [FingerprintInstruction] methods, so the generator
// never sees it and cannot embed the autoload catalog declaration
// from the NAME constant; this one is written by hand, like NULL's.
[assembly: FingerprintExport(
    typeof(Esolang.Funge.Fingerprints.Fing.FingerprintSemanticsFingerprint),
    Esolang.Funge.Fingerprints.Fing.FingerprintSemanticsFingerprint.NAME)]

namespace Esolang.Funge.Fingerprints.Fing;

/// <summary>
/// Provides the standard Funge-98 <c>FING</c> fingerprint (handprint <c>0x46494E47</c>).
/// </summary>
public sealed partial class FingerprintSemanticsFingerprint(string? name = null) : IFingerprint
{
    /// <summary>
    /// Gets the default name of the fingerprint, which is <c>"FING"</c>.
    /// </summary>
    public const string NAME = "FING";

    /// <inheritdoc/>
    public int Handprint { get; } = FingerprintHandprint.Compute(name ?? NAME);

    IReadOnlyDictionary<char, FingerprintInstructionDefinition>? _instructions;

    /// <inheritdoc/>
    public IReadOnlyDictionary<char, FingerprintInstructionDefinition> Instructions
        => _instructions ??= new FingerprintBuilder()
            .Add('X', new FingerprintInstructionDescriptor([FingerprintOperand.Cell, FingerprintOperand.Cell], FingerprintEffects.Semantics | FingerprintEffects.MayReflect, "second first — Swap the top semantics of letters first and second. Empty stacks are treated as a reflecting semantic."), SwapSemantics)
            .Add('Y', new FingerprintInstructionDescriptor([FingerprintOperand.Cell], FingerprintEffects.Semantics | FingerprintEffects.MayReflect, "letter — Drop (pop) the top semantic from letter's semantics stack."), DropSemantic)
            .Add('Z', new FingerprintInstructionDescriptor([FingerprintOperand.Cell, FingerprintOperand.Cell], FingerprintEffects.Semantics | FingerprintEffects.MayReflect, "src dst — Copy (push) the top semantic of src onto dst's semantics stack. If src has no loaded semantic, pushes a reflecting semantic."), CopySemantic)
            .BuildInstructions();

    static readonly FingerprintInstructionDefinition ReflectSemantic =
        FingerprintInstructionDefinition.Reflect;

    static bool TryPopLetter(IFungeExecutionContext ctx, out char letter)
    {
        var n = ctx.Pop();
        if (n is >= 0 and <= 25)
        {
            letter = (char)('A' + n);
            return true;
        }
        if (n is >= 'A' and <= 'Z')
        {
            letter = (char)n;
            return true;
        }

        letter = default;
        return false;
    }

    static void SwapSemantics(IFungeExecutionContext ctx)
    {
        if (ctx is not IFungeSemanticsContext semantics)
        {
            ctx.Reflect();
            return;
        }

        var firstValid = TryPopLetter(ctx, out var first);
        var secondValid = TryPopLetter(ctx, out var second);
        if (!firstValid || !secondValid)
        {
            ctx.Reflect();
            return;
        }

        var op1 = semantics.PopSemantic(first) ?? ReflectSemantic;
        var op2 = semantics.PopSemantic(second) ?? ReflectSemantic;
        semantics.PushSemantic(second, op1);
        semantics.PushSemantic(first, op2);
    }

    static void DropSemantic(IFungeExecutionContext ctx)
    {
        if (ctx is not IFungeSemanticsContext semantics)
        {
            ctx.Reflect();
            return;
        }

        if (!TryPopLetter(ctx, out var letter))
        {
            ctx.Reflect();
            return;
        }

        _ = semantics.PopSemantic(letter);
    }

    static void CopySemantic(IFungeExecutionContext ctx)
    {
        if (ctx is not IFungeSemanticsContext semantics)
        {
            ctx.Reflect();
            return;
        }

        var dstValid = TryPopLetter(ctx, out var dst);
        var srcValid = TryPopLetter(ctx, out var src);
        if (!srcValid || !dstValid)
        {
            ctx.Reflect();
            return;
        }

        var op = semantics.PeekSemantic(src) ?? ReflectSemantic;
        semantics.PushSemantic(dst, op);
    }
}
