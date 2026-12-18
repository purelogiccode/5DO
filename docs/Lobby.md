# Lobby service (5DO client)

**Status:** protocol v2, 2026-12-17. The lobby server lives in the separate **GameLobby**
solution. This page documents the 5DO client, security policy, and the shared HTTP,
WebSocket, TCP relay, and UDP wire contract. Version 2 adds two-to-four player rooms,
read-only spectator slots, signed/authenticated lobby datagrams, challenge-response relay
authentication, and an end-to-end encrypted netplay transport authenticated by the
TLS-issued room secret.

The service does four jobs:

1. Register rooms and human join codes over HTTP.
2. Exchange room presence and transport state over WebSockets.
3. Discover public UDP endpoints and coordinate NAT hole punching for a host star.
4. Relay the emulator control channel over TCP and the emulator data channel over UDP
   when a direct path is blocked.

It never interprets save states, frame hashes, input packets, guest network frames, or
in-session chat. Chat and inputs are encrypted end-to-end by the emulator client, so the
relay sees only ciphertext.

## 1. What runs where

| Component | Runs on | Responsibility |
| --- | --- | --- |
| `GameLobby.Server` | Windows VPS | Room registry, join codes, WebSocket signaling, TCP control relay, UDP rendezvous, UDP relay; **separate GameLobby solution** |
| `GameLobby.Protocol` | Server | Server-side HTTP/WebSocket models, UDP datagram codec, TCP relay handshake |
| `FiveDo.Lobby.Protocol` | 5DO client | 5DO's own HTTP/WebSocket client models; each emulator keeps its client |
| 5DO | Player PC | TCP state transfer, UDP lockstep input and hashes, desktop lobby dialog and `--lobby` client path |
| XGrid | Player PC | Its own handshake and guest-network framing over the same control/data relays |
| `FiveDo.LobbyProbe` | Any test machine | Headless room/control/UDP probe without a disc or BIOS |

The VPS sees only opaque bytes after the relay handshake. It does not need a 3DO BIOS,
an Xbox BIOS, a game image, or any emulator dependency. Clients do not reference the
GameLobby server project; the wire contract is the integration boundary.

## 2. Server repository and dashboard

- Server source: `GameLobby` repository, `src/GameLobby.Server` and `src/GameLobby.Protocol`.
- Deployment: `GameLobby/packaging/windows/install-lobby-iis.ps1` (separate IIS site and
  app pool) or `install-lobby-service.ps1` (Windows service).
- Admin dashboard: `https://lobby.purelogiccode.com/admin`, ASP.NET Core Identity +
  SQLite, with active rooms/players/connections, request and failure counters, relay
  usage, health, and a 60-minute activity chart.
- Configuration: see GameLobby `docs/Admin.md` and `docs/Lobby.md`.

The 5DO repository no longer contains the server, the IIS/service installers, or the
server tests. The old `src\FiveDo.Lobby` paths in older notes are obsolete.

## 3. 5DO usage

The desktop **Netplay** dialog supports two-player direct IP and online lobby play. Open
the disc and BIOS, start the game, then:

- **Host (desktop):** **Netplay > Host Session...**, select **Use the online lobby**,
  leave the lobby URL at `https://lobby.purelogiccode.com`, and select **Create lobby
  room**. Share the six-character room code. **Transport** selects automatic punching
  with relay fallback, forced relay, or direct only. The host closes the room when
  **Stop Session** is selected.
- **Join (desktop):** **Netplay > Join Session...**, select **Use the online lobby**,
  enter the room code, and select **Join lobby room**.

Both peers must use the same disc, BIOS, and behavior-affecting settings. The desktop uses
its saved settings; a CLI peer must match them (for example, add `--high-res` when the
desktop has **High resolution** enabled, which is the new-settings default, or use the
same `--profile`).

The 5DO CLI also creates/joins lobby rooms directly and supports three/four players plus
read-only spectators:

```powershell
# Host a four-player room with one spectator
5do netplay host game.chd --bios bios/panafz1.bin `
    --players 4 --spectators 1 `
    --lobby https://lobby.purelogiccode.com `
    --frames 3600

# Join as a player (three peers run this against the same code)
5do netplay join X7JTX4 game.chd --bios bios/panafz1.bin `
    --lobby https://lobby.purelogiccode.com `
    --frames 3600

# Join as a read-only spectator
5do netplay join X7JTX4 game.chd --bios bios/panafz1.bin `
    --spectator --lobby https://lobby.purelogiccode.com `
    --frames 3600
```

The host prints a join code, for example:

```text
5DO netplay lobby: room X7JTX4; share the join code; waiting for 3 player(s) and 1 spectator(s).
```

Options:

| Option | Meaning |
| --- | --- |
| `--lobby <url>` | Absolute `https` or `http` lobby URL (`http` requires `--allow-insecure-lobby`) |
| `--allow-insecure-lobby` | Explicit LAN-debug opt-in for plain HTTP/WS (never for production) |
| `--lobby-name <name>` | Display name shown in room status |
| `--lobby-relay` | Force the TCP/UDP relay path |
| `--lobby-direct` | Require direct punching; no relay fallback |
| `--lobby-timeout <seconds>` | Direct-punch deadline before relay fallback (default 3) |
| `--players 2..4` | Host player count (default 2; above 2 requires `--lobby`) |
| `--spectators 0..2` | Host read-only spectator slots (requires `--lobby`) |
| `--spectator` | Join as a read-only spectator instead of a player |
| `--netkey <64-hex>` | Optional 256-bit pre-shared key for direct-IP authentication |
| `--plaintext-lan` | Explicit LAN-debug opt-out from netplay transport encryption |

The host uses the lobby TCP relay for state transfer and the UDP rendezvous for input and
hash traffic. Joins connect to the host; the host relays every player's inputs and
hashes to the other players and spectators. Spectators receive the state and the same
frame stream but never send input. If direct punching does not produce a game packet
within the deadline, both sides switch to the relay automatically. `--lobby-relay` is
useful for validating the relay path; `--lobby-direct` is useful for debugging NAT
behavior.

The resulting JSON includes `lobby`, `roomCode`, and `transport` in addition to the
direct-IP fields.

**Validated 2026-12-17 (local GameLobby v2):** four 5DO players and one spectator
completed a 120-frame Wolfenstein 3D (USA) session on the forced relay path and a
90-frame session on the direct path. All five peers reported the same frame hash
(`0x76175DC5`, audio `0xBC2453C5` for 120 frames; `0x110E7DC5`, audio `0x62608645` for
90 frames). The control/state channel and UDP game traffic were encrypted and
authenticated; the spectator matched the host stream without sending inputs.

**Validated 2026-12-18 (production v2 cross-NAT reconnect, `NET-02`):** the production
GameLobby VPS was updated to protocol v2 with protocol bounds 2 and the
`lobby.purelogiccode.com` origin certificate moved to CertifyTheWeb-managed Let's
Encrypt auto-renewal (HTTP-01, automatic IIS SNI rebinding). A Windows x64 host and the
Azure `linuxarm-test` join (Road Rash USA, `panafz1.bin`) each completed 3,000 frames
after a 12-second join pause and reconnect over the direct path (room `9NJVEE`) and
the forced-relay path (room `K4T9L5`): both peers reported `ok=true`, `reconnects=1`,
and frame hash `0x83C07082`. A targeted router-level UDP blackhole of the lobby
rendezvous/relay ports also reconnected and completed 3,000 frames (room `VQVLK5`,
same frame hash). The fresh run exposed a join-side frame-accounting bug after rebase:
the join accumulated pre-reconnect frames and stopped one frame short with a
mismatched hash. The rebased host state frame now determines remaining progress
(`NetplayReconnectAccountingTests`; netplay filter 95/95). `FiveDo.LobbyProbe --relay`
with `--emulator xgrid` completed production room `YXH79Y` on `path=Relay`.

**Validated 2026-11-29:** the deployed GameLobby service passed 600-frame sessions in
both directions on the LAN, forced-relay sessions on the LAN, and cross-NAT sessions
between Windows x64 and Azure linux-arm64 on direct and relay paths. A Windows desktop
host and Linux X11 desktop join also ran past 3,000 frames. See
[Compatibility.md](Compatibility.md) §10.21 for room codes and hashes. The 2026-11-29
reconnect run resumed at frame 1717 but left the host at 2,999 when the join exited.
The completion handshake now keeps the finishing peer pumping resend requests for two
seconds and defers the other peer's completion until the final frame is applied, so the
race is fixed in code and covered by a lost-final-input test; the 2026-12-18 run above
closed the cross-NAT acceptance line.

## 4. Emulator-agnostic control plane

Rooms carry the following tags:

| Field | Example | Meaning |
| --- | --- | --- |
| `emulator` | `5do` or `xgrid` | Emulator family |
| `protocolVersion` | `2` | The emulator-facing handshake version |
| `contentId` | disc or title id | Opaque content identity |
| `contentHash` | optional | Optional content fingerprint |
| `maxPlayers` | `2`-`4` | Player slots; host is 0, joins 1-3 |
| `maxSpectators` | `0`-`2` | Read-only spectator slots, encoded as 128-129 |
| `playerSlot` | `0`-`3` or `128`-`129` | Host, join, or read-only spectator |

The lobby rejects a join when `emulator`, `protocolVersion`, `contentId`, or a supplied
`contentHash` does not match the room. The emulator still performs its own full state and
content validation; the lobby check is only an early UX rejection.

### 4.1 HTTP API

| Method | Path | Purpose |
| --- | --- | --- |
| `GET` | `/healthz` | Health, room count, UDP port, uptime |
| `POST` | `/v1/rooms` | Create a room and return the host token |
| `POST` | `/v1/rooms/{code}/join` | Join a room and return a slot token |
| `GET` | `/v1/rooms/{code}` | Public room status |
| `DELETE` | `/v1/rooms/{code}` | Close a room with the host bearer token |
| `GET` | `/v1/signal` | WebSocket signaling upgrade |

Create:

```http
POST /v1/rooms
Content-Type: application/json

{
  "emulator": "5do",
  "protocolVersion": 2,
  "contentId": "T2K-USA",
  "contentHash": "0x1234567890abcdef",
  "displayName": "Alice",
  "maxPlayers": 4,
  "maxSpectators": 1
}
```

The response contains `room.joinCode`, `hostToken`, `roomSecret`, `room.udpRoomId`, and
these endpoints:

```json
{
  "room": {
    "udpRoomId": "1c55f1a4cd7ed5d1",
    "joinCode": "YRERN9",
    "emulator": "5do",
    "protocolVersion": 2,
    "contentId": "T2K-USA",
    "maxPlayers": 4,
    "maxSpectators": 1,
    "signal": { "host": "lobby.example.com", "port": 8080 },
    "signalPath": "/v1/signal",
    "controlRelay": { "host": "lobby.example.com", "port": 40000 },
    "udpRendezvous": { "host": "lobby.example.com", "port": 5700 },
    "udpRelay": { "host": "lobby.example.com", "port": 41000 },
    "expiresAt": "2026-11-27T18:00:00Z"
  },
  "hostToken": "857574888d93464cb3d1a39d0e05583e",
  "roomSecret": "<64 lowercase hex digits>"
}
```

Join uses the same metadata plus an optional `slotToken` for a reconnect and an optional
`"spectator": true`. It returns `room`, `slotToken`, `slot`, `isSpectator`, and
`roomSecret`. The room secret is delivered only over the TLS API and is not written to
snapshots or logs.

Errors are structured:

```json
{ "code": "content_mismatch", "message": "The room content identity does not match." }
```

### 4.2 WebSocket signaling

Connect to `wss://<host>:<port>/v1/signal?room=<joinCode>` and send the slot token in
`Authorization: Bearer <slotToken>`. The legacy `?token=` query is accepted for existing
probes; new clients should use the header so tokens do not appear in URL logs. Plain
`ws://` requires the explicit LAN-debug opt-in.

Server messages:

| `type` | Meaning |
| --- | --- |
| `welcome` | Initial room snapshot and assigned slot |
| `peer-joined` | The other slot joined |
| `peer-left` | The other slot left |
| `transport` | A peer reported `auto`, `direct`, or `relay` |
| `ready` | A peer reported readiness |
| `closed` | The room closed |
| `pong` | Reply to a client `ping` |
| `error` | Invalid or oversized client message |

Client messages:

```json
{ "type": "ready" }
{ "type": "transport", "mode": "direct" }
{ "type": "ping" }
{ "type": "leave" }
```

The 5DO CLI does not require the WebSocket; it uses HTTP for room setup and the relays
for traffic. Desktop shells and XGrid can use the socket for presence and transport
status.

### 4.3 TCP control relay

Each room gets one TCP relay port. The relay is byte-transparent after an authenticated
v2 pre-handshake, so 5DO's encrypted control channel and XGrid's handshake/state payloads
both work unchanged. Tokens never cross the relay.

When a connection is accepted, the relay sends a 24-byte challenge:

```text
0      "5DLC"
4      version (2)
5      kind (1 = challenge)
6-7    reserved
8-23   fresh 16-byte nonce
```

The client answers with a 48-byte proof:

```text
0      "5DLC"
4      version (2)
5      kind (2 = proof)
6      player or spectator slot
7      reserved
8-15   room id (little-endian)
16-47  HMAC-SHA-256(slot token,
           "5DO-relay-proof-v2" || nonce || room id || slot)
```

The relay verifies the proof against the token assigned to that slot. Each connection
gets a fresh challenge, so proof capture/replay fails; a token is bound to its slot and
cannot be used by another peer. One host connection (slot 0) is paired with the next
joining player (slots 1-3) or spectator (slots 128-129); the host opens one relay
connection per expected leaf. Both sides receive a 16-byte paired preamble:

```text
0      "5DLP"
4      version (2)
5      kind (3 = paired)
6      local slot
7      peer slot
8-15   reserved (zero)
```

After the preamble the relay copies bytes in both directions. A reconnect opens a new
pair; the room and its relay port stay alive. The 5DO client then performs its own
encrypted control-channel handshake over the paired byte stream (see §7.5).

### 4.4 UDP rendezvous and relay

The rendezvous/control datagram is 56 bytes, IPv4 only, and HMAC-authenticated with the
slot token:

| Offset | Size | Field |
| --- | --- | --- |
| 0 | 4 | magic `5DOL` |
| 4 | 1 | version `2` |
| 5 | 1 | type |
| 6 | 1 | slot (0-3 player, 128-129 spectator) |
| 7 | 1 | transport mode (`0` auto, `1` direct, `2` relay) |
| 8 | 8 | room id, little-endian |
| 16 | 8 | client replay nonce, little-endian |
| 24 | 16 | truncated HMAC-SHA-256 tag (tag bytes zeroed for computation) |
| 40 | 4 | peer IPv4 address, network order |
| 44 | 2 | peer port, little-endian |
| 46 | 2 | relay port, little-endian |
| 48 | 1 | peer slot owning the advertised endpoint |
| 49-55 | 7 | reserved zero |

The HMAC covers the full 56-byte datagram keyed by the slot token. Each client datagram
uses a new nonce; the server keeps a bounded per-slot replay cache and rejects zero or
reused nonces. Server responses are signed with the recipient slot's token, and the
client verifies them before trusting an endpoint.

Types:

| Type | Direction | Meaning |
| --- | --- | --- |
| `Register` | client to 5700 | Register or refresh the game socket's public endpoint |
| `RegisterAck` | server to client | Registered; includes the host endpoint for a leaf |
| `Peer` | server to client | A peer public endpoint, its slot, and punch nonce |
| `Punch` | client to peer | Open the NAT mapping toward the peer |
| `RelayHello` | client to relay port | Register the game socket at the relay |
| `RelayAck` | relay to client | Relay registration accepted |
| `Bye` | client to server | Leave the room |
| `Keepalive` | client to 5700 | Refresh registration |

The client sends `Register` from the same UDP socket that carries game traffic. The
server records the public source endpoint. The topology is a host star: leaves learn the
host endpoint (slot 0), and the host receives every registered leaf endpoint with its
slot (`PeerSlot`). Both sides punch toward each other. If direct traffic is blocked after
the deadline, clients switch to the relay.

The UDP relay wraps every game datagram in an 8-byte sender envelope: magic `5DOR`,
version `2`, sender slot, and reserved zero bytes. It forwards leaf traffic to the host
and broadcasts host traffic to all registered leaves. The emulator payload remains
opaque. The 5DO client wraps all game payloads with its end-to-end encrypted transport,
so the relay cannot read inputs, hashes, or chat.

## 5. XGrid integration (in the XGrid repository)

Do not edit the XGrid tree from a 5DO change. The shared contract is the HTTP/WebSocket
API, the TCP relay handshake, and the UDP datagram format above. When XGrid integrates:

1. Tag rooms with `emulator: "xgrid"` and an XGrid handshake `protocolVersion`.
2. Use `contentId` for the XBE title id or image identity.
3. Keep the XGrid handshake/state payload on the TCP control relay.
4. Keep guest Ethernet/UDP framing on the UDP direct/relay path. The relay is
   byte-transparent and preserves datagram boundaries.
5. Reuse the same auto/direct/relay decision: direct first, relay after the deadline.
6. Keep XGrid's own state transfer, frame sync, and hashing out of the lobby.

XGrid already has its own netplay client and UI (`NetplaySettings`, `LobbyApiClient`,
and `NetplayViewModel`); keep those changes in the XGrid repository. The GameLobby
server accepts `xgrid` rooms and the same HTTP/WebSocket/relay contract, but 5DO changes
must not edit the XGrid tree.

## 6. Headless probe

`tools/FiveDo.LobbyProbe` exercises the control plane without a disc or BIOS. It creates
or joins a room, opens the WebSocket, pairs the TCP relay, registers UDP endpoints, and
exchanges `PING`/`PONG` datagrams.

Host:

```powershell
dotnet run --project tools\FiveDo.LobbyProbe -c Release -- `
    host --lobby http://127.0.0.1:8080 `
    --emulator xgrid --content probe-test --pings 20 --interval 500
```

Join:

```powershell
dotnet run --project tools\FiveDo.LobbyProbe -c Release -- `
    join --lobby http://127.0.0.1:8080 --code <JOIN_CODE> `
    --emulator xgrid --content probe-test
```

Use `--relay` to force the UDP relay, `--direct` to require punching, `--no-ws` to
skip WebSocket signaling, and `--allow-insecure-lobby` only for explicit plain-HTTP LAN
debugging. The summary prints the path (`Direct` or `Relay`), local and peer endpoints,
and packet counts. The probe signs UDP lobby control datagrams and answers the relay
challenge-response handshake.

## 7. Security and limitations

This is a prototype, not a production matchmaking service.

- Rooms and tokens are in memory only; restarting the service drops every room.
- Tokens are bearer secrets. Use HTTPS and never log tokens; the v2 relay/UDP paths
  prove them by HMAC rather than transmitting them, and the host token must not be
  shared with joining players.
- There is no account system, moderation, or abuse reporting yet. Rate limits and
  per-IP quotas are described in §7.1.
- The UDP protocol is IPv4 only. IPv6 and dual-stack are future work.

### Transport security and threat model

- **TLS policy:** `LobbyApiClient`, `LobbyNetplaySession`, `LobbyTlsPolicy`, and the
  desktop dialog require `https://`/`wss://` and refuse automatic redirects or plain
  protocols by default. Plain HTTP/WS is accepted only with an explicit LAN-debug
  opt-in (`--allow-insecure-lobby` or the desktop checkbox). Server-side
  `Lobby:RequireHttps` rejects non-HTTPS requests with `426`.
- **Version policy:** protocol v2 is required. Older v1 clients fail with a structured
  `protocol_mismatch`/`unsupported_protocol` error rather than silently downgrading.
- **Token handling:** bearer tokens stay in TLS API responses/client memory. UDP control
  messages use HMAC tags with unique nonces and are replay-checked; TCP relay
  connections use fresh one-time challenges with HMAC proofs bound to the slot. Relay
  challenges cannot be replayed and a slot token cannot authenticate another slot.
- **End-to-end encryption:** 5DO control/state and game datagrams are encrypted with
  per-direction AES-256-GCM keys derived from ephemeral P-256 ECDH + HKDF-SHA-256,
  bound to the session/content hash and slot pair. In lobby sessions both sides also
  prove possession of the 256-bit `roomSecret` issued over TLS in their handshake. The
  relay and lobby data plane see ciphertext. Control frames, state transfer, inputs,
  hashes, and chat are all covered; replay windows reject duplicate/out-of-window
  datagrams and tampering fails authentication.
- **Direct IP:** direct-IP sessions encrypt with ephemeral ECDH as well. Without a lobby
  room secret, peer authentication is opportunistic unless both peers pass the same
  `--netkey` 256-bit pre-shared secret. `--plaintext-lan` is the explicit, matching
  opt-out for trusted-LAN debugging; mismatched encryption policies are refused
  (control-channel handshake throws, UDP peers time out rather than downgrade).
- **Explicit limits:** the lobby is trusted to issue `roomSecret` and is trusted not to
  log it; the sandboxed relay sees only ciphertext. Tokens/rooms are in memory and are
  lost on restart. The production VPS remains behind TLS/Cloudflare and the origin lock.
- **Pointer devices and save states:** netplay exchanges only digital controller states
  over the wire; pointer coordinates, light-gun/trackball peripherals, and arbitrary
  PBUS chain devices are not transmitted or assigned online (local device mappings must
  match by player slot). Spectators receive no input/device state beyond the same
  verified frame stream. Save-state transfer is host-to-peer at join/reconnect and
  relies on deterministic machine snapshots; pause/rewind/fast-forward/run-ahead are
  disabled online, and loading a state during a session is not allowed. A reconnect
  rebases a peer onto the host's captured state and resumes at the host's current frame;
  pointer/peripheral mid-session state and save-state provenance across differing local
  device configurations remain out of scope.
- The origin IP is reachable without Cloudflare unless you restrict it. Add IIS IP
  Security/Cloudflare IP allowlisting or Cloudflare Authenticated Origin Pulls before
  treating the origin as private. `TrustCloudflareHeaders` is only trustworthy when
  direct origin access is blocked; otherwise a caller can spoof `CF-Connecting-IP`.
- Relay traffic counts against VPS bandwidth. Size the plan for the expected number of
  simultaneous sessions.
- The service is designed for a small number of rooms (`MaxRooms` default 500). Each
  relayed room consumes one TCP and one UDP port.
- `PublicHost` must be the address players can reach. A private LAN address in the room
  response will not work over the internet.

### 7.1 Rate limits and quotas

| Setting | Default | Effect |
| --- | --- | --- |
| `MaxRooms` | 500 | Global live-room cap |
| `MaxRoomsPerIp` | 5 | Live rooms created by one client IP |
| `RoomCreatePerMinute` | 5 | Room-create requests per IP per minute |
| `RoomJoinPerMinute` | 20 | Join requests per IP per minute |
| `SignalPerMinute` | 10 | WebSocket upgrades per IP per minute |
| `GlobalRequestsPerMinute` | 120 | All HTTP requests per IP per minute |
| `MaxUdpRelayBytesPerSecond` | 1,000,000 | Per-room UDP relay budget; `0` disables |
| `MaxControlRelayMinutes` | 10 | Maximum TCP control relay pair lifetime; `0` disables |
| `MaxRendezvousDatagramsPerSecond` | 5,000 | Global rendezvous datagram budget; `0` disables |
| `MaxRequestBytes` | 65,536 | HTTP request body cap |

HTTP limits return `429` with a JSON body and `Retry-After`. The health endpoint bypasses
all limiters so a monitor is never rate-limited.

`TrustCloudflareHeaders` controls whether `CF-Connecting-IP` is used for the IP
partition. Enable it only when the site is reachable exclusively through Cloudflare; if
the origin is directly reachable, a client can spoof that header. The IIS deployment
scripts set it to `true` by default.

The UDP relay drops packets above the per-room byte budget. The TCP control relay closes
pairs after the configured lifetime. These are abuse caps, not traffic shaping; size them
for the highest expected emulator rate.

### 7.2 Logs and monitoring

- IIS writes HTTP access logs under `C:\inetpub\logs\LogFiles\W3SVC<site-id>`. Find the
  lobby site id with `appcmd list site GameLobby`; see GameLobby `docs/Admin.md`.
- In-process ASP.NET Core errors and warnings are in the Windows `Application` event log:

```powershell
Get-WinEvent -LogName Application -MaxEvents 50 |
    Where-Object { $_.ProviderName -match 'IIS|ASP.NET|Runtime' }
```

- Run the health probe from Task Scheduler every 5 minutes:

```powershell
<GameLobby>\packaging\windows\Test-LobbyHealth.ps1
```

  It exits `0` when `/healthz` reports `status: ok` and `1` otherwise. Point an external
  uptime monitor at `https://lobby.purelogiccode.com/healthz` as the first alert.
- Do not use `Test-NetConnection lobby-direct.purelogiccode.com -Port 40000` as a health
  check: relay listeners exist only while a room is active.
- Cloudflare Analytics shows request volume and error rates. Keep **Full (strict)** TLS
  enabled after the origin certificate is installed.

### 7.3 Origin lock

The origin IP can be reached without Cloudflare unless it is locked down. The app
supports an origin-secret header that blocks direct-origin HTTP/WebSocket requests.

Cloudflare setup:

1. **Rules → Transform Rules → Modify Request Header → Create rule**
2. Expression: `http.host eq "lobby.purelogiccode.com"`
3. Set static header `X-FiveDo-Origin-Secret` to a random value of at least 32
   characters (64 hex characters works well).
4. Deploy the rule.

Store the same value on the VPS and install with the GameLobby installer
(`GameLobby\packaging\windows\install-lobby-iis-package.ps1`):

```powershell
.\install-lobby-iis-package.ps1 `
    -PackagePath C:\Deploy\gamelobby-iis.tar.gz `
    -HostName lobby.purelogiccode.com `
    -RelayHost lobby-direct.purelogiccode.com `
    -CertificateThumbprint <thumbprint> `
    -OriginSecretFile C:\Deploy\lobby-origin-secret.txt `
    -TrustCloudflareHeaders `
    -AdminEmail <admin-email> `
    -AdminPassword <admin-password> `
    -Force
```

The app returns `403 {"code":"forbidden"}` when the header is missing or wrong.
Loopback `/healthz` requests are exempt so the local health probe keeps working.
Enable the app-side secret only after the Cloudflare rule is live; otherwise public
requests will be rejected.

Verify:

```powershell
# Through Cloudflare: 200
Invoke-RestMethod https://lobby.purelogiccode.com/healthz

# Direct origin without the header: 403
curl.exe -k --resolve lobby.purelogiccode.com:443:107.174.146.107 `
    https://lobby.purelogiccode.com/healthz
```

### 7.4 Edge cache and rate limits

5DO clients select the production lobby with
`--lobby https://lobby.purelogiccode.com`; the room response advertises
`lobby-direct.purelogiccode.com` for the TCP/UDP relay endpoints.

The `purelogiccode.com` zone (currently the **Free** plan) carries these Cloudflare rules
for the lobby:

- **Cache bypass** (`http_request_cache_settings`, rule `FiveDo Lobby no-cache`):
  `http.host eq "lobby.purelogiccode.com" and (starts_with(http.request.uri.path, "/v1/") or http.request.uri.path eq "/healthz")`
  with `cache: false`. This covers the room API, WebSocket signaling, and health endpoint.
  Cloudflare may report `cf-cache-status: DYNAMIC` for a bypassed dynamic response; it must
  never report `HIT`.
- **Rate limiting**: the requested 30-requests/1-minute rule requires the Host field and a
  60-second window, which the Free plan does not offer (Free allows the Path field only, a
  10-second window, and one rule). The app-level limits in §7.1 remain the enforcement
  point: room-create 5/min, join 20/min, signal 10/min, global 120/min, with `/healthz`
  exempt. The exact edge rule requires Pro or higher.

Do not enable Bot Fight Mode or Under Attack Mode for this hostname; both can challenge
the 5DO/XGrid API clients. The zone is on `security_level: medium` with Bot Fight Mode off.

**Validated 2026-11-27** through `https://lobby.purelogiccode.com`: room create/join/delete
returned `201/200/204`, WebSocket signaling returned `101` and a `welcome` message, the TCP
control relay paired on `lobby-direct.purelogiccode.com:40000`, and
`FiveDo.LobbyProbe --relay` completed with 7 of 8 UDP ping/pong replies over the relay path
(UDP loss is expected); both peers exited `0`. A direct-origin request without
`X-FiveDo-Origin-Secret` returned `403`, and `CF-Connecting-IP` partitioning is enabled by
`Lobby:TrustCloudflareHeaders=true` in `appsettings.Production.json`.

## 8. Troubleshooting

| Symptom | Check |
| --- | --- |
| `room_not_found` | Join code case, room expiry, service restart |
| `content_mismatch` | Same disc/title, BIOS, and tuning; same `contentHash` |
| Control relay connects but never pairs | Both peers used protocol v2; host opens one relay connection per leaf and both sides answer the one-time challenge |
| UDP path stays `Auto` | Both clients registered from the game socket; UDP 5700 and the relay range are open |
| `protocol_mismatch` / `unsupported_protocol` | Client and lobby use protocol v2; production emulator policy must allow version 2 |
| `The lobby requires HTTPS` / TLS error | Use `https://` and `wss://`; plain HTTP/WS requires explicit `--allow-insecure-lobby` (LAN debug only) |
| Encryption policy / PSK mismatch | Both peers must use the same encryption mode (default encrypted) and, for direct authentication, the same `--netkey` |
| Spectator receives no stream | Host room must reserve `--spectators`; join with `--spectator` |
| Direct fails, relay works | Symmetric NAT or restrictive firewall; expected fallback |
| Relay works but game desyncs | The lobby is transparent; investigate the emulator's own state/hash path |
| Browser WebSocket upgrade fails | Reverse proxy must forward `Upgrade`/`Connection` headers |

The desktop shell trims and uppercases the six-character join code before the request.
`room_not_found`, `room_expired`, `room_full`, `content_mismatch`, `protocol_mismatch`,
`emulator_mismatch`, `unauthorized`, and `room_quota` are expected 4xx rejections: they
show an actionable message and are logged at Information, so a mistyped or expired code
does not generate a bug report. Unexpected 5xx responses remain Error-level.

For local validation without a VPS, use the separate GameLobby solution:

```powershell
dotnet run --project <GameLobby>\src\GameLobby.Server -c Debug --urls http://127.0.0.1:8080
dotnet test <GameLobby>\GameLobby.sln
```

The 5DO client tests remain in `tests\FiveDo.Tests`; the server and dashboard tests live
in GameLobby.
