# RetroAchievements

5DO includes a managed RetroAchievements client. It identifies the loaded 3DO disc,
loads the achievement and leaderboard definitions for that game, evaluates them against
the emulated console's main RAM, shows unlock/progress notifications, and submits unlocks
and leaderboard scores to [retroachievements.org](https://retroachievements.org).

The feature is optional and disabled by default. It requires a RetroAchievements account
and an internet connection while playing.

---

## 1. Setup

1. Open **Configuration > RetroAchievements...**.
2. Enter your RetroAchievements username and password (or an existing API token).
3. Select **Sign in**. The returned API token is stored in the operating-system secure
   store (Windows DPAPI, macOS Keychain, or libsecret) so later launches do not need the
   password. It is not written to `settings.json`.
4. Leave **Enable RetroAchievements** checked and boot a supported 3DO disc.

The same window shows the achievement list for the current disc, the current hardcore
score, the softcore score, the disc hash, and the rich-presence string. The status bar
also shows a compact `RA ...` progress summary.

The settings are also available directly in `settings.json`:

| Key | Meaning |
|---|---|
| `RetroAchievementsEnabled` | Master switch. |
| `RetroAchievementsUsername` | Account name. |

The API token is not a settings key. It is stored through Windows DPAPI, the macOS
Keychain, or libsecret; legacy `RetroAchievementsToken` values are migrated on load and
removed from `settings.json`. If no secure backend exists, the token is memory-only for
that session.

The optional web API key used for official leaderboard-entry pages is also not a
settings key. It is stored through the same secure backends in `ra-web-api-key.dat` and
is never serialized to `settings.json`. It is separate from the Connect login token and
is entered in the RetroAchievements window.
| `RetroAchievementsHardcore` | Use hardcore unlocks and rules. |
| `RetroAchievementsShowNotifications` | Unlock and game-identification toasts. |
| `RetroAchievementsShowProgressNotifications` | Measured-progress toasts. |
| `RetroAchievementsShowRichPresence` | Show rich presence in the status bar/window. |
| `RetroAchievementsShowLeaderboardNotifications` | Leaderboard start/cancel/submit toasts. |
| `RetroAchievementsScreenshotOnUnlock` | Write a tagged screenshot when an achievement unlocks. |
| `RetroAchievementsIncludeUnofficial` | Activate unofficial achievements locally; excluded from totals and awards. |
| `RetroAchievementsHost` | Web API host; leave the default unless you use a compatible server. |

---

## 2. Hardcore mode

> **Approval status.** RetroAchievements must recognize the `5DO/<version>` client before
> hardcore unlocks count. Until then, the server injects the zero-point
> `Warning: Unknown Emulator` achievement and treats hardcore unlocks as casual. The shell
> labels the mode `RA hardcore (pending)`. See
> [RetroAchievementsCompliance.md](RetroAchievementsCompliance.md).

While hardcore is active, 5DO blocks:

- loading save states (including the save-slot manager's load action and quick-menu load),
- rewind,
- slowdown and frame advance,
- cheats and an already-loaded cheat set,
- movie/TAS playback and recording,
- input recording, the movie editor, and the input timeline.

Creating save states, deleting states, fast-forward, and reset remain available. The
save-slot manager still opens in hardcore, but its **Load** button and double-click load
are disabled; **Save Current** and **Delete** work normally. RetroAchievements permits
fast-forward and allows creating states for debugging while forbidding their use during
hardcore play.

Rich presence is always submitted in hardcore even when the local display option is off.
Leaderboards remain active in both modes, but score entries are submitted only from a
hardcore session; in casual they are tracked locally without being posted. Only local
leaderboard toasts can be hidden.

Enabling hardcore while a game is running stops TAS/input tools, resets the emulated
machine, and then starts the new hardcore session from the reset state. Switching
hardcore → casual is allowed without a reset. Reset itself is always allowed. The mode is
global, not per-game.

Casual and hardcore unlocks are tracked separately. An achievement unlocked only in
casual remains active in a hardcore session so it can be earned again for hardcore credit;
a hardcore unlock counts for both modes.

---

## 3. Game identification

The 3DO hash is computed from the first data track's 2048-byte user-data sectors, using
the Opera filesystem volume header and the `LaunchMe` entry. It is the same hash that
`rc_hash` produces for RetroAchievements and it works for `.cue`, `.bin`, `.iso`, and
`.chd` images because 5DO hashes through its normal `IDiscSource` reader.

The implementation was verified against RAHasher 1.8.3 on real CHD images; for example
*Need for Speed (EU/US)* hashes to `1f7f88098b52fd76c5a9fe4d6c3a3171` and resolves to
RetroAchievements game 1008.

A disc with no registered set reports **"No achievements for this disc"**. A hash that
the server does not recognize reports the same message; it does not stop emulation.

### Live validation (2026-11-15)

A live softcore session against *Gex* (game 1009, hash
`f51d8d468bb19f621777fedd3e025365`) loaded 45 official achievements and the 3,515-character
rich-presence script. The managed engine then unlocked **Unfinished Dance** (579967) from a
synthetic RAM frame sequence, and the award endpoint accepted it (softcore score `0 -> 1`).
Login, game data (`r=patch`), session start, rich-presence ping, and a hardcore session
start also succeeded.

Warning achievements (IDs at or above `101000000`) are client notices, not real
achievements. The service excludes them from activation, totals, and unlock imports, as
rcheevos' `rc_client` does.

---

### Library details progress

The library **Details** pane can load progress for a disc without booting it. It computes
the 3DO hash from the image, resolves the game, fetches achievement definitions and user
unlocks with the signed-in account, and shows official achievement and point totals. This
is a read-only lookup: it does not start a session, award achievements, or change the
running machine. Disabled, signed-out, unrecognized-disc, and offline states are reported
inline.

## 4. Memory map

RetroAchievements' 3DO memory map exposes **Main RAM** at `0x000000-0x1FFFFF` as
`SYSTEM_RAM`. 5DO presents the same raw byte array that Opera exposes to RetroArch:
32-bit words in host byte order, with the CPU-visible byte at `address ^ 3` on
little-endian hosts. `MachineAchievementMemory` caps reads at 2 MiB, so an expanded
4/8/14 MB DRAM configuration does not change the addresses achievement authors used.

Achievement definitions are evaluated on the core thread, once per emulated frame.
Fast-forward evaluates each hidden emulated frame; run-ahead's speculative frames are
excluded so the hit counts do not double-count a replayed frame.

---

## 5. What is supported

- Official core achievements, including measured progress (`0/10`).
- `ResetIf`, `PauseIf`, `AddSource`, `SubSource`, `AddAddress`, `Remember`/`recall`,
  `AddHits`/`SubHits`, `AndNext`/`OrNext`, `ResetNextIf`, BCD/inverted operands, floats,
  delta/prior values, and indirect memory reads.
- Leaderboards: start/cancel/submit triggers and score submission.
- Rich presence: lookup tables, formats, conditional displays, ASCII/Unicode macros.
- Session start, existing unlock import, achievement awards with bounded retries,
  periodic rich-presence pings, and score updates.
- A durable offline unlock queue. Pending awards are checksummed, written atomically to
  `retroachievements-pending.json` in the 5DO data directory, and retried every 30
  seconds, after login, and when the matching game session starts. The queue never stores
  the API token and keeps entries for up to 30 days.
- A durable offline leaderboard-score queue. Hardcore scores that cannot reach the server
  are checksummed and written atomically to
  `retroachievements-leaderboard-pending.json`, then retried every 30 seconds, after
  login, and after a successful direct submission clears older entries for that board.
  The client preserves the completion age with the `o` request parameter. Entries expire
  after 30 days and are capped at 500.
- Mode-specific session imports: a hardcore session only treats hardcore unlocks as
  complete, so casual-only achievements can be earned again with hardcore credit.
- Save-state progress persistence: achievement hit counts, measured values, trigger state,
  delta/prior memory references, and active leaderboard attempts are stored in a dedicated
  `RetroAchievements` section of the `.tdos` state and restored on load. The section is
  applied only when the game hash, achievement/leaderboard IDs, and definition hashes all
  match; otherwise it is discarded and the runtime resets normally.
- Unlock, progress, leaderboard, game-identification, and error notifications on the
  existing OSD queue.
- Optional screenshot-on-unlock. The RetroAchievements window stores
  `RetroAchievementsScreenshotOnUnlock`; when enabled, an unlock writes a quiet,
  achievement-tagged capture (`<game>-<stamp>-achievement-<id>-f<frame>.<format>`) through
  the active presenter with the normal sidecar metadata.
- Unlock notifications and the achievements window show achievement badges alongside the
  text. Unlocks also show a four-second in-game overlay with the badge, title, and points.
  Badges load asynchronously from the RetroAchievements media host, use a bounded
  in-memory cache, and reject non-HTTP URLs.
- Optional unofficial achievement activation. The **Include unofficial** option activates
  unofficial definitions in the local runtime so they can unlock in the achievements
  list. They never enter official totals or the award queue; their status reads
  `Unofficial` or `Unofficial (unlocked)`.
- An achievements window and a dedicated Leaderboards tab. The achievements tab shows
  locked/unlocked badge images, title, description, points, progress, unlock state,
  pending-sync count, and unsupported-definition markers. The Leaderboards tab lists each
  board's description, value format, lower-is-better direction, current local attempt
  value, and active/idle/hidden status. **View entries** loads the official top entries
  through the separately stored web API key, and **Open leaderboard page** launches the
  official page. Badges load asynchronously from the
  RetroAchievements media host, use a bounded in-memory cache, and reject non-HTTP URLs.

### Current limitations

- Only the core achievement set returned by the compatibility endpoint is used. Bonus,
  specialty, and exclusive subsets are separate game IDs, and the documented web API has
  no endpoint that lists them; selection remains blocked until such an endpoint or a
  maintained local mapping exists.
- Unofficial achievements are listed by default but not activated; enable **Include
  unofficial** to activate them locally. Their unlocks are not submitted to the server.
- Hardcore credit is pending RetroAchievements client approval. Casual mode is fully
  usable now.
- Offline queueing covers achievement unlocks and hardcore leaderboard scores. A queued
  score is retried while the same user remains signed in; a permanent server rejection is
  dropped with a log entry instead of retrying forever.
- Save-state progress is keyed to the current definitions. Applying a state after the
  achievement set changes resets hit counts rather than guessing at incompatible progress.
- Hardcore mode still blocks loading save states, so progress persistence is a casual-mode
  feature. Creating states remains allowed.
- Pending unlocks for a game sync when that game's session is active again. A queue entry
  for a game you do not reopen remains pending until it expires after 30 days.
- The achievement window shows badges and unlock toasts include them; the larger unlock
  overlay and compact toast together cover the in-game presentation. Full-screen
  RetroArch-style animations are not implemented.
- The Leaderboards tab lists definitions and the current local attempt value. **View
  entries** loads up to the top 50 remote entries through the separately stored web API
  key; **Open leaderboard page** remains available for the full official page.
- The API token is stored in the platform secure store. On a system without DPAPI,
  Keychain, or libsecret the token is not persisted; sign in again for each session. Use
  a dedicated token and protect the data directory if other users share the machine.

---

## 6. Troubleshooting

| Symptom | Check |
|---|---|
| The status bar says `RA: signed out` | Open the RetroAchievements window and sign in. |
| `No achievements for this disc` | The hash is valid but the game has no set, or the disc revision is not registered. |
| Login fails | Check the password/token and that the system clock is correct. The server rejects expired tokens. |
| Unlocks stay local | The window shows `N pending sync`; the queue survives restarts and retries every 30 seconds and when the matching game session starts. Check the connection and token; queued awards expire after 30 days. |
| Cheats, save-state loading, rewind, or frame advance stop working | Hardcore mode is active. Switch to casual to use them. Fast-forward and saving states remain available. |
| `Warning: Unknown Emulator` appears | Expected until RetroAchievements approves the `5DO` client for hardcore credit. Casual unlocks still work. |
| Hardcore leaderboard has no score | Hardcore and softcore are separate server scores; switch modes and play again. Hardcore also requires RA client approval. |

---

## 7. Attribution and licensing

The evaluation engine is a C# port of [rcheevos](https://github.com/RetroAchievements/rcheevos)
(MIT). The port keeps the upstream control flow and constants and is covered by the
project's normal notices; the original MIT notice is recorded in
[`THIRD-PARTY-NOTICES.md`](https://github.com/purelogiccode/5DO/blob/master/THIRD-PARTY-NOTICES.md). The 3DO hash implementation is a
port of `rc_hash_3do` from the same MIT source.

RetroAchievements is a separate service with its own terms. 5DO is not affiliated with
or endorsed by RetroAchievements.org. Account registration and API use are subject to
the service's rules.
