# Local IPC control socket

5DO can host an **opt-in local control socket** so scripts, Stream Deck, OBS, and other
tools can query and control a running desktop session without screen automation.
The socket is a Windows named pipe or a Unix domain socket. It never opens a TCP port,
and every request must present a 256-bit token stored next to the socket.

The command-line client is built in:

```powershell
5do ipc status
5do ipc pause
5do ipc save --slot 4
```

The desktop setting lives in **Settings > Automation > Enable local IPC control socket**.
The setting defaults to off. `--ipc` enables the socket for one launch and `--no-ipc`
disables it, which is useful for automation that must not depend on saved settings.

## Security model

| Property | Implementation |
|---|---|
| Transport | Windows named pipe or Unix domain socket. There is no TCP listener. |
| Local only | Windows pipes use `PipeOptions.CurrentUserOnly`; Unix sockets live in the 5DO data directory with owner-only modes. |
| Authentication | 256-bit random token in `ipc/control.token`, compared with `CryptographicOperations.FixedTimeEquals`. |
| Token storage | `0600` file inside a `0700` directory on Unix; the Windows data directory is scoped to the current user. The token is never written to `settings.json`. |
| Brute force | A connection is closed after `3` invalid tokens. |
| Framing limits | `64 KiB` per request line and `1 MiB` per response line. Oversized requests get a typed error and the connection closes. |
| Idle connections | Closed after 60 seconds. |
| Request timeout | The bundled client waits 30 seconds; `--timeout` changes it from 1 to 600 seconds. |
| Remote access | Impossible by construction. A remote SMB client cannot open the pipe, and the Unix socket has no network address. |

Rotate the token from **Settings > Automation > Rotate token**, then choose **OK**; the
desktop writes the new token and restarts the socket (when enabled) so the server and the
token file always agree. `5do ipc token --rotate` rotates the file directly; a running
desktop keeps its old token until the next settings save or restart. Existing clients must
re-read the token.

## Endpoint and token paths

The endpoint is scoped to the active data directory, so portable mode and named
configuration profiles get independent sockets.

| Platform | Endpoint | Token |
|---|---|---|
| Windows | `\\.\pipe\5do-control-<scope>` | `%LOCALAPPDATA%\5DO\ipc\control.token` |
| Linux | `$XDG_DATA_HOME/5DO/ipc/control.sock` (usually `~/.local/share/5DO/ipc/control.sock`) | the same data directory |
| macOS | `~/Library/Application Support/5DO/ipc/control.sock` | the same data directory |

`<scope>` is the first eight bytes of the SHA-256 of the absolute data directory, in
lowercase hexadecimal. `FIVEDO_DATA_DIR` overrides the data directory, `FIVEDO_PROFILE`
selects a named profile, and `FIVEDO_PORTABLE=1` stores everything beside the executable.
Use `5do ipc info` to print the exact endpoint and token path for the current environment.

If the Unix socket path would exceed 100 bytes, the server places it under the system
temporary directory instead: `<temp>/5do-<scope>/control.sock`.

## Wire protocol

Frames are UTF-8 JSON objects, one per line, terminated by `\n`. JSON inside a frame must
not contain literal newlines. The server answers exactly one response per request and
processes requests sequentially per connection; connections are independent, so a polling
client and a control client can stay open at the same time.

### Request

```json
{"id":1,"token":"<43-character token>","protocol":1,"command":"status"}
```

| Field | Type | Required | Meaning |
|---|---|---|---|
| `id` | integer | no | Correlation id echoed in the response. Defaults to `0`. |
| `token` | string | first request | Bearer token. Once a connection authenticates, later requests may omit it. |
| `protocol` | integer | no | Wire version. Defaults to `1`; any other value is rejected. |
| `command` | string | yes | Command name, case-insensitive. |
| `slot` | integer | `save`, `load` | Zero-based save slot (`0` through `99`; the session validates its own count). |
| `target` | string | `cheat`, `patch` | Cheat name or patch identifier. |
| `enabled` | boolean | `cheat`, `patch` | Requested state. |
| `disc` | string | `start` | Absolute disc image path to open before starting. |

A client that opens a connection per command can send the token on that one request and
skip a separate handshake:

```powershell
$token = 5do ipc token
5do ipc call ('{"id":1,"token":"' + $token + '","command":"pause"}')
```

### Response

```json
{"id":1,"ok":true,"protocol":1,"result":{"running":true,"paused":false}}
```

| Field | Type | Meaning |
|---|---|---|
| `id` | integer | Echoed request id. |
| `ok` | boolean | Whether the command succeeded. |
| `protocol` | integer | Wire version, currently `1`. |
| `result` | object | Command-specific payload when `ok` is `true`. |
| `error` | object | `{"code": "...", "message": "..."}` when `ok` is `false`. |

`result` and `error` are omitted when they do not apply.

### Error codes

| Code | Meaning |
|---|---|
| `unauthorized` | The token is missing or wrong. The connection may be closed after repeated failures. |
| `protocol.invalid_json` | The request line is not valid JSON. The connection closes. |
| `protocol.unsupported_version` | The `protocol` field is not `1`. The connection closes. |
| `protocol.frame_too_large` | The request line exceeds 64 KiB. The connection closes. |
| `protocol.unknown_command` | The command name is not supported. The connection stays open. |
| `protocol.invalid_argument` | A required field is missing or out of range. The connection stays open. |
| `session.not_running` | No game is loaded, so the command cannot run. |
| `session.faulted` | The emulation core stopped because of a fault. |
| `session.netplay` | A netplay session prevents the command. |
| `session.hardcore` | RetroAchievements hardcore mode prevents the command. |
| `slot.unavailable` | The requested save slot is empty or cannot be read. |
| `target.not_found` | The cheat or patch identifier does not exist. |
| `command.unsupported` | The command is known but this build cannot service it yet. |
| `internal.error` | An unexpected failure. Details are in the 5DO log. |

## Commands

| Command | Arguments | Result |
|---|---|---|
| `hello` | none | `application`, `version`, `protocol`, `endpoint`, `running`, `game` |
| `ping` | none | `protocol` |
| `status` | none | `running`, `paused`, `faulted`, `game`, `disc`, `frame`, `presentedFrames`, `fps`, `targetFps`, `presentedFps`, `speed`, `saveSlot`, `saveSlotCount` |
| `game` | none | `title`, `discPath`, `gameId`, `region`, `running`, `paused`, `frame` |
| `frame` | none | `frame`, `presentedFrames` |
| `fps` | none | `fps`, `targetFps`, `presentedFps` |
| `paused` | none | `paused` |
| `start` | optional `disc` | `running`, `paused` |
| `stop` | none | `running`, `paused` |
| `pause` | none | `running`, `paused` |
| `resume` | none | `running`, `paused` |
| `save` | optional `slot` | `slot`, `path`, `frame` |
| `load` | optional `slot` | `slot`, `path`, `frame` |
| `screenshot` | none | `path`, `width`, `height` |
| `cheats` | none | array of `id`, `name`, `description`, `enabled` |
| `cheat` | `target`, `enabled` | the updated cheat |
| `patches` | none | array of `id`, `name`, `description`, `group`, `enabled` |
| `patch` | `target`, `enabled` | the updated patch |

Notes:

- `start` with a `disc` opens the image and starts emulation. Without `disc`, it resumes
  the loaded game; if no game is loaded the server returns `session.not_running`.
- `save` and `load` use the selected slot in the current game's per-game slot directory
  when `slot` is omitted.
- `screenshot` writes through the active presenter (Direct3D, OpenGL, Vulkan, or the CPU
  frame) and waits for the file before responding.
- Cheat identifiers are the cheat names shown in the cheat editor. Toggling persists
  `cheats/<gameId>.json` and applies on the next frame.
- Runtime game patch identifiers are the stable entry IDs from the patch document.
  `patches` lists the resolved per-game and shared entries; `patch` persists the enabled
  flag and the change applies on the next disc boot. Per-game entries take precedence when
  an ID exists in both documents.
- `status.saveSlot` in JSON is zero-based. The text output prints it one-based.

## CLI reference

```
5do ipc info [--json]
5do ipc token [--rotate] [--json]
5do ipc status|game|frame|paused|fps [--json]
5do ipc start [--disc path]|stop|pause|resume [--json]
5do ipc save|load [--slot N] [--json]
5do ipc screenshot|cheats|patches [--json]
5do ipc cheat <name> --enable|--disable [--json]
5do ipc patch <id> --enable|--disable [--json]
5do ipc call <json> [--json]
```

`--json` prints the complete response envelope (compact, one line) so scripts can read
`ok`, `result`, and typed `error` fields. Without `--json`, the client prints a compact
human summary. Exit codes are `0` on success, `1` on a failed command or connection, and
`2` for an unknown `ipc` subcommand.

`--token` overrides the token file, and `--timeout` changes the response timeout.

## Examples

### Stream Deck

Create a **System > Open** action that runs:

```
5do ipc pause
```

Use one action per control (pause, resume, save, screenshot). Point the action at the
installed `5do` executable, or use the bundled path inside the application folder. For
portable installs, set `FIVEDO_DATA_DIR` in the action environment if the data directory is
not the default.

### OBS

OBS scripts can shell out to the CLI, or speak the protocol directly. This PowerShell
snippet polls the session and prints the frame counter:

```powershell
while ($true) {
    $status = 5do ipc status --json | ConvertFrom-Json
    if ($status.ok) { Write-Host ("frame {0} {1:0.0} fps" -f $status.result.frame, $status.result.fps) }
    Start-Sleep -Seconds 1
}
```

A raw client on Linux can use `socat`:

```bash
token=$(5do ipc token)
socket="$HOME/.local/share/5DO/ipc/control.sock"
printf '{"id":1,"token":"%s","command":"status"}\n' "$token" | socat - UNIX-CONNECT:"$socket"
```

### Scripted save and screenshot

```powershell
5do ipc save --slot 0
5do ipc screenshot
$shot = (5do ipc screenshot --json | ConvertFrom-Json).result.path
Copy-Item $shot "$env:USERPROFILE\Pictures\5do-last.png"
```

The screenshot result carries the absolute path, so scripts never guess the file name.

## Troubleshooting

| Symptom | Check |
|---|---|
| `5DO is not listening ... Is the desktop running with IPC control enabled?` | Enable **Settings > Automation**, restart the desktop, and run `5do ipc info`. |
| `No IPC control token was found` | The desktop has not created the token yet; start it once with the setting enabled. |
| `unauthorized` from a custom client | Re-read `5do ipc token`; a rotation invalidates old clients. |
| Two profiles interfere | The endpoint is derived from the data directory. Print `5do ipc info` with the same `FIVEDO_DATA_DIR`/`FIVEDO_PROFILE` the desktop uses. |
| A stale Unix socket file remains after a crash | The next start removes it when no process is listening. |

The socket is a developer and streaming integration surface. It exposes the same state the
desktop UI already shows; it does not add remote play, network access, or telemetry.
