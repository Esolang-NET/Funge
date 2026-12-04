# Esolang.Funge.Fingerprints.Fing

Provides the `FING` fingerprint (`0x46494E47`) for Funge-98: operate on single fingerprint semantics.

## Instructions

Instruction letters can be specified either as `0`–`25` (`0 = 'A'`, ..., `25 = 'Z'`) or as ASCII `'A'`–`'Z'` (`65`–`90`). Invalid letter specifiers reflect.

| Instruction | Stack Effect | Description |
|---|---|---|
| `X` | `second first —` | Swap the top semantics of letters `first` and `second`. Empty stacks are treated as a reflecting semantic. |
| `Y` | `letter —` | Drop (pop) the top semantic from `letter`'s semantics stack. |
| `Z` | `src dst —` | Copy (push) the top semantic of `src` onto `dst`'s semantics stack. If `src` has no loaded semantic, pushes a reflecting semantic. |

## References

- [cfunge FING implementation](https://github.com/VorpalBlade/cfunge/blob/master/src/fingerprints/FING/FING.c)
- [RC/Funge-98 Fingerprint Registry](https://esolangs.org/wiki/Funge-98_fingerprint_list)
