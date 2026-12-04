# Esolang.Funge.Fingerprints.Subr

Provides the `SUBR` fingerprint (`0x53554252`) for Funge-98: subroutine call, return, and jump extensions.

## Instructions

| Instruction | Stack Effect | Description |
|---|---|---|
| `A` | `—` | Switch to absolute addressing mode (default). Target vectors are absolute funge-space coordinates. |
| `C` | `a1 ... an pos_v n — origpos_v origdelta_v a1 ... an` | Call subroutine at `pos_v` (plus storage offset in relative mode), moving `n` arguments above saved return position/delta, setting delta to `(1, 0, 0)` and executing `pos_v` on the next tick. Reflects if `n < 0`. |
| `J` | `pos_v —` | Jump to `pos_v` (plus storage offset in relative mode) without pushing return info, setting delta to `(1, 0, 0)` and executing `pos_v` on the next tick. |
| `O` | `—` | Switch to relative addressing mode. Target vectors are added to the IP's storage offset. |
| `R` | `origpos_v origdelta_v a1 ... an n — a1 ... an` | Return from subroutine by restoring saved `origpos_v` and `origdelta_v` and keeping `n` return values on top of the stack. Execution resumes at the cell after the caller `C`. Reflects if `n < 0`. |

## Notes

- Addressing mode (`A` / `O`) is tracked per instruction pointer and copied on `t` via `IFungeInstructionPointerLifecycle`.
- Both `C` and `J` call `IFungePositionContext.SuppressAdvance()` so the cell at the target vector is executed directly on the next tick.

## References

- [PyFunge SUBR fingerprint](https://pythonhosted.org/PyFunge/fingerprint/SUBR.html)
- [cfunge SUBR implementation](https://github.com/VorpalBlade/cfunge/blob/master/src/fingerprints/SUBR/SUBR.c)
