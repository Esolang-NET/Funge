# Esolang.Funge.Fingerprints.Mode

Provides the standard Funge-98 `MODE` fingerprint (`0x4D4F4445`) for toggling per-IP execution modes.

## Instructions

All four modes are independent per-IP boolean flags (initialized to `false`) and are copied to child IPs created by `t`. Requires `IFungeModeContext`; if unavailable, all instructions reflect.

| Instruction | Mode | Description |
|---|---|---|
| `H` | Hovermode | Toggles hovermode. When active, cardinal direction instructions (`>`, `<`, `^`, `v`, `h`, `l`, `_`, `|`, `m`) add their unit vector to the IP's delta instead of replacing it. |
| `I` | Invertmode | Toggles invertmode. When active, values pushed onto the TOSS are inserted at the bottom of the stack instead of the top. |
| `Q` | Queuemode | Toggles queuemode. When active, values popped from the TOSS are removed from the bottom of the stack instead of the top. |
| `S` | Switchmode | Toggles switchmode. When active, executing `[`, `]`, `{`, `}`, `(`, or `)` replaces the cell in funge-space with its matching opposite bracket (`[`↔`]`, `{`↔`}`, `(`↔`)`). |

## Notes

- Hovermode applies to the cardinal direction instructions (`>`, `<`, `^`, `v`, `h`, `l`, `_`, `|`, `m`). Absolute delta (`x`), rotations (`[`, `]`, `w`), reflection (`r`), and random direction (`?`) keep their normal semantics.
- Switchmode does not modify the cell under `k` when a bracket is executed indirectly as the operand of `k`.

## References

- [Cat's Eye Technologies MODE specification](https://catseye.tc/node/MODE)
- [RC/Funge-98 Fingerprint Registry](https://esolangs.org/wiki/Funge-98_fingerprint_list)
- [Mycology conformance test suite](https://github.com/Deewiant/Mycology)
