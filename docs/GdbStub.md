# ARM60 GDB stub

5DO can host an **opt-in local GDB remote stub** for 3DO homebrew development. It lets
`gdb-multiarch` connect to the running ARM60 core to inspect registers and memory, set
execution breakpoints, single-step, and continue. There is no debugger UI in 5DO; this is
a developer transport alongside the CLI tracing and diagnostics tools.

The stub is disabled by default and binds only to the IPv4 loopback interface
(`127.0.0.1`). It is not a network service and has no authentication, so do not expose the
port to other machines.

## Enabling it

### CLI

```powershell
5do run game.chd --bios panafz1.bin --gdb 1234
```

`--gdb <port>` starts the stub and waits for the first `gdb-multiarch` connection before
running frames. If `--frames` is omitted, the run is unbounded and paced with `--realtime`
so the interactive session does not exit before you can inspect it. An explicit
`--frames N` keeps the normal frame limit:

```powershell
5do run homebrew.iso --bios panafz1.bin --frames 120 --gdb 1234
```

The CLI prints the loopback endpoint on stderr. Port `0` asks the operating system for an
ephemeral port and prints the selected port.

### Desktop

**Settings > Automation > Enable local GDB stub (ARM60)** and **GDB port** (default
`1234`, range `1-65535`). The setting is saved in `settings.json` as `GdbStubEnabled` and
`GdbStubPort`. The stub listens while emulation is running; pausing, stopping, or closing
the game stops the listener. Changing the setting or port takes effect from the next
settings apply or emulation start.

## Attaching

The ARM60 is big-endian, so tell GDB the target byte order before or after connecting:

```text
gdb-multiarch -q
(gdb) set architecture arm
(gdb) set endian big
(gdb) target remote 127.0.0.1:1234
```

The stub starts halted. Typical commands:

```text
(gdb) info registers
(gdb) x/8i $pc
(gdb) x/16wx 0x00002000
(gdb) break *0x03000004
(gdb) continue
(gdb) stepi
(gdb) set $r0 = 0x12345678
(gdb) detach
```

`info registers` and the `g`/`p` packets expose `r0`-`r15` (with `r13` as `sp`, `r14` as
`lr`, and `r15` as `pc`) plus `cpsr`. Register and memory values use big-endian byte
order. `p19` reads CPSR because the CPSR register number is 25 (`0x19`) in the target
description.

## Supported protocol surface

- `qSupported`, `qXfer:features:read:target.xml`, `qAttached`, `qC`, `qfThreadInfo`,
  `qsThreadInfo`, `qOffsets`.
- `?` stop reason; `S05` for attach, breakpoint, and single-step stops; `S02` for an
  interrupted (Ctrl-C) stop.
- `g`/`G` all registers, `p`/`P` one register.
- `m`/`M` and `X` CPU-visible memory read/write.
- `Z0`/`Z1` and `z0`/`z1` execution breakpoints (address-matched on the host; guest code is
  not patched).
- `c`/`s`, `vCont;c`/`vCont;s`, Ctrl-C interrupt, `H`, `T`, `D` detach, and `k`.
- Unknown or unsupported packets receive an empty response.

## Breakpoints and the JIT

While the GDB stub is installed, `CoreRunner` and the CLI pass its per-instruction hook to
`FiveDoMachine.RunFrame`. The machine therefore uses the interpreter path instead of the
managed JIT, so every instruction reaches the breakpoint check and JIT blocks cannot skip
a stop. Breakpoint changes also clear compiled JIT blocks explicitly. When the stub is not
enabled, normal emulation keeps the configured `interpreter`/`jit` backend.

Run-ahead is disabled while a debugger stub is attached, and rewind/fast-forward are not
intended to be used while a debugger is stopped. The desktop pause/stop path disconnects a
stopped debugger so the core thread cannot remain blocked.

## Memory and limitations

- Memory reads/writes use the ARM60 CPU byte bus. RAM, ROM, and NVRAM byte accesses work
  normally; MMIO register windows can read side-effect-free snapshots through the bus on
  word paths, but byte reads/writes to MMIO are not a substitute for guest driver writes.
  Use CLI `--dump-ram`, hardware dumps, and traces for deep MMIO diagnostics.
- ARM state only. The 3DO ARM60 has no Thumb instruction set and no FPU register file.
- One CPU, no SMP, no watchpoints or conditional breakpoints.
- The register/memory state is the architectural state at an instruction boundary; the
  CPU cycle counter is not restored by debugger writes.
- Audio/video presentation pauses while the core thread is stopped at a breakpoint. That is
  expected for an interactive debugger session.
- A real `gdb-multiarch` binary is not bundled with 5DO; install it from your platform's
  toolchain/package manager.

## Tests and acceptance

`ArmGdbStubTests` covers packet framing/escaping, target XML and feature discovery,
register read/write in big-endian layout, memory read/write, execution breakpoints,
single-step and continue on interpreter and JIT-configured machines, Ctrl-C interruption
and detach, and `CoreRunner` stop unblocking while a debugger is attached. The tests use a
small synthetic homebrew ROM loaded through the normal BIOS path.

Real-client acceptance was run on 2026-12-17 under WSL2 Ubuntu 22.04 with GNU
`gdb-multiarch` 12.1 against the Jingles Defense homebrew disc (`jdef.iso`, 59,506,688
bytes, disc hash `9ebf124fb4c17ee161e43b33d9d96c79`) and `panafz1.bin` BIOS (MD5
`fa6dd45914493386c96ad75e93c7ff21`):

```text
FiveDo.Cli run jdef.iso --bios panafz1.bin --allow-unsigned-discs --audio null \
  --frames 300 --realtime --gdb 1234 --nvram /tmp/jdef.nvram
(gdb) set architecture arm
(gdb) set endian big
(gdb) target remote 127.0.0.1:1234
```

Observed with `gdb-multiarch` 12.1:

- Target connected with no protocol errors; initial stop `pc=0x03000000`, `cpsr=0x13`.
- `info registers` showed `r0`-`r12`, `sp`, `lr`, `pc`, and `cpsr`; `x/6i $pc` and
  `x/8bx $pc` read the BIOS instruction bytes `e1 a0 10 01 ...`.
- `set $r0 = 0x12345678`, `set {unsigned int}0x00002000 = 0xdeadbeef`, and `x/1wx
  0x00002000` round-tripped `0xdeadbeef`.
- `stepi` advanced PC from `0x03000000` to `0x03000004`; a breakpoint at `0x03000008`
  with `continue` stopped at `0x03000008`; a second `stepi` reached `0x0300000c` with
  `r0 = 0x12345678` and the RAM write intact.
- `detach` resumed the CLI run, which completed 300 frames in 6.217 s (final PC
  `0x0000072C`, frame hash `0xACE174D4`) with exit code 0.
