# Esolang.Funge.Fingerprints.Turt

Provides the `TURT` fingerprint (`0x54555254`) for Funge-98: simple turtle graphics library with SVG export.

## Instructions

| Instruction | Stack Effect | Description |
|---|---|---|
| `A` | `— heading` | Query current heading in degrees (`0` = East, increasing clockwise). |
| `B` | `distance —` | Move backward by `distance` units. |
| `C` | `rgb —` | Set 24-bit RGB pen colour. |
| `D` | `flag —` | Show display (`0` = off, `1` = on). Reflects for other values. |
| `E` | `— pen` | Query pen state (`0` = up, `1` = down). |
| `F` | `distance —` | Move forward by `distance` units. |
| `H` | `angle —` | Set heading in degrees (`0` = East). |
| `I` | `—` | Render current drawing as SVG (invokes callback if configured and/or writes to `OutputPath`, defaulting to `funge_TURT.svg`). |
| `L` | `angle —` | Turn left (counter-clockwise) by `angle` degrees. |
| `N` | `rgb —` | Clear paper and set 24-bit RGB background colour. |
| `P` | `state —` | Set pen position (`0` = up, `1` = down). Reflects for other values. |
| `Q` | `— x y` | Query current turtle position. |
| `R` | `angle —` | Turn right (clockwise) by `angle` degrees. |
| `T` | `x y —` | Teleport to `(x, y)` without drawing (`0 0 T` returns to origin). |
| `U` | `— minX minY maxX maxY` | Query drawable coordinate bounds. |

## References

- [cfunge TURT implementation](https://github.com/VorpalBlade/cfunge/blob/master/src/fingerprints/TURT/TURT.c)
- [RC/Funge-98 Fingerprint Registry](https://esolangs.org/wiki/Funge-98_fingerprint_list)
