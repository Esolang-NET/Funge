# Esolang.Funge.Fingerprints.Sock

Provides the `SOCK` fingerprint (`0x534F434B`) for Funge-98: TCP/IP socket networking extensions.

## Instructions

| Instruction | Stack Effect | Description |
|---|---|---|
| `A` | `handle — remoteport remoteaddr newhandle` | Accept an incoming connection on `handle`. |
| `B` | `handle family port addr —` | Bind `handle` to IPv4 `addr` and `port` (`family = 2` for `AF_INET`). |
| `C` | `handle family port addr —` | Connect `handle` to IPv4 `addr` and `port` (`family = 2` for `AF_INET`). |
| `I` | `addr_0gnirts — addr` | Convert dotted-quad IPv4 string to 32-bit integer address. Reflects on invalid format. |
| `K` | `handle —` | Shutdown and close `handle`. |
| `L` | `backlog handle —` | Put `handle` into listening mode with `backlog`. |
| `O` | `value option handle —` | Set socket option (`1=SO_DEBUG`, `2=SO_REUSEADDR`, `3=SO_KEEPALIVE`, `4=SO_DONTROUTE`, `5=SO_BROADCAST`, `6=SO_OOBINLINE`). |
| `R` | `target_v size handle — nread` | Receive up to `size` bytes into funge-space along `+X` starting at `target_v + storageOffset`. |
| `S` | `family type protocol — handle` | Create a socket (`family`: `1=AF_UNIX`, `2=AF_INET`; `type`: `1=SOCK_DGRAM`, `2=SOCK_STREAM`; `protocol`: `1=TCP`, `2=UDP`). |
| `W` | `source_v size handle — nwritten` | Send `size` bytes read from funge-space along `+X` starting at `source_v + storageOffset`. |

## Notes

- `SocketFingerprint` implements `IDisposable` and closes all open sockets when disposed.
- `R` and `W` use storage-offset-relative coordinates and traverse along `+X`.

## References

- [PyFunge SOCK fingerprint](https://pythonhosted.org/PyFunge/fingerprint/SOCK.html)
- [cfunge SOCK implementation](https://github.com/VorpalBlade/cfunge/blob/master/src/fingerprints/SOCK/SOCK.c)
