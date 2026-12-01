# Roadmap

This file is the index: the working rules, the gates, the current state, and
the phases. Every other deliverable lives in a GitHub issue, in the order of
the issue index below. Each phase and each issue is one deliverable: Core,
UI, tests, and changelog, shippable alone and in order.

The server contract is read from the server repository that sits beside this
client in the workspace. Its license is MIT (declared in its `composer.json`),
so its limits, wording, and flows may be mirrored. The client's code stays its
own.

## Principles

1. **The server contract is the design source.** Every phase is written against
   the named server files and the named web pages first — same wording, same
   limits, same interaction flow — and never approximated from memory. Where
   a server constant exists (a window length, a queue cap, a character bound,
   a throttle), the client carries the same rule as a parse leaf, so the user
   hears it before the server does.
2. **Current code does not constrain the new design.** The Windows head was not
   forced through the Linux head's streaming design; its native media stack
   shaped its own path. The same holds for every phase here: design against
   the server contract and the right user flow first, then let the existing modules
   and contracts bend to fit — reshape a `Natives` interface, move a module,
   change a decoder's shape — rather than squeezing the new design into the
   current hole. What stays fixed is the wire contract and the user-facing
   behavior, not our internal seams.
3. **The server is never named by domain or brand in plans or code.** Documents
   and code say "the server" or "the site". Only the user's configured base
   address and true wire constants (an HTTP path, a signature namespace) carry
   real names.
4. **Client-repo rules win inside the client.** The imperatives in `AGENTS.md`
   apply to every phase and every issue; the skill gate below is part of every
   deliverable's definition of done.

## State as of 2026-12-01

- **Last synced server commit:** `production` `baa02bbf990bbfc108072db9459e32718f151fb5`
  (`baa02bbf`, 2026-11-25; audited from `00c4fed`).
- Packaging ships on Windows (`win-x64`, Scoop straight from the release URL)
  and Linux (`linux-x64`, Flatpak from the GitHub Pages channel). Adding
  native `win-arm64` releases and Scoop ARM64 support is the top priority item
  ([#80](https://github.com/AngelMunoz/DevNull.Client/issues/80)).
- Phase 1 is done: the MVUish skills sit in `.agents/skills`, the refreshed
  audit's refactors landed (P1–P29), and commit-card secondary actions live in
  the More actions menu ([#1](https://github.com/AngelMunoz/DevNull.Client/issues/1), PR #33).
- Through `0.18.1`, the client ships three layouts (Website, Workbench, and
  Editor), bounded cursor-paged feeds, native emoji rendering, post-as-organization
  with member commit ownership, bio mention links, and initial Guilds support
  (directory, boards, board posting, and `#handle` completion).
- Findings from the `00c4fed..baa02bbf` server audit:
  - No decoder break on existing routes.
  - The CLI API (`POST /api/cli/commits`, `POST /api/cli/key-lookups`) has not
    moved.
  - Guild icons now arrive as day-stable signed URLs alongside remote images
    and voice notes, so image loaders consume them directly without Core
    calling the icon route.
  - New JSON API coverage for guilds (joined list, read state, Following
    attribution, membership, mute, report, members, moderator pins, inline
    `guild_mentions`, board replies, create/edit) and mention-by-UUID lookups
    are tracked in
    [#81](https://github.com/AngelMunoz/DevNull.Client/issues/81)–[#85](https://github.com/AngelMunoz/DevNull.Client/issues/85),
    and color swatch / hashtag disambiguation in
    [#86](https://github.com/AngelMunoz/DevNull.Client/issues/86).
- Still web-only with no JSON API surface: the profile README, public
  `/link/{url}` pages, another user's joined guilds on their profile, and the
  half-year (`half`) activity scale (which the server currently withholds from
  `GET /api/v1/users/{handle}` for API clients).

## Standing rules for every phase and issue

**Repo rules** (from `AGENTS.md`): `dotnet fantomas .` before staging; every new
F# file pairs with its `.fsi`; no `private` under a signature; at most three
tupled parameters with contextual request records beyond; `Option` combinators
over match ladders; JDeck for JSON; `asyncEx` lifetimes; changelog entry under
`Unreleased` → `Added` with a bold area prefix, one bullet per user-facing
concern; no push without permission granted for that set of work.

**Skill gate** — the code of every phase and issue is checked against all of
these before it is done:

| Skill | What it gates |
|---|---|
| `parse-dont-validate` | every new wire input gets a parse leaf and a domain type with a private constructor; no raw strings downstream |
| `fsharp-iwsam-errors` | new failure leaves composed into the app's edge type; no ad-hoc error shapes |
| `fsharp-signature-files` | `.fsi` exports only what callers use; helpers stay out |
| `fsharp-module-shape` | new Api modules follow the request-record and signed-call pattern of the existing ones |
| `fsharp-function-parameters` | ≤3 parameters, tupled form, `inline` one-liners |
| `fsharp-async-composition` | correct builders and lifetimes; cancellation through the existing transport |
| `fsharp-failure-paths` | decode, transport, and rejection failures are values; conflict and retry answers surface as state, not crashes |
| `fsharp-env-capabilities` | capability interfaces in Core signatures; never the concrete env |
| `fsharp-idiom-review` | no C# shapes: no `if/elif` ladders on discrete values, no `let mutable`, no out parameters |
| `fsharp-nullness-interop`, `fsharp-verify-api` | decoder boundaries verified against the real APIs in use |
| `fsharp-native-aot` | no `%A` or union `ToString` in new code; AOT publish proof where the phase says so |
| `devnull-mvuish-audit` | every View and Component change |

**Testing**: Core tests parse raw JSON fixtures into domain values and drive
composites with the fakes — never network, disk, or processes. Regression tests
prove both directions. UI tests run headless through the real shell, touching
controls only on the session thread, never dispatching inside a dispatch.

---

## Phase 1 — the MVUish skills, the audit, and the efficient refactors

**Landed:** the skills fold (PR #18), the audit's refactors (P1–P29), and
the card-actions consolidation through the More actions menu (#1, PR #33).

**Goal:** the local MVUish skill set matches the MVUish repository that sits
beside this client, the codebase passes the refreshed audit, and the efficient
refactors land — the codebase in better shape before the feature issues
follow.

**Approach:** the MVUish repository (`../MVUish.Avalonia`) carries four skills
this client's `.agents/skills` does not: `mvuish-controls`,
`mvuish-element-shapes`, `mvuish-performance`, and `mvuish-testing`. Fold them
into the `devnull-mvuish-audit` skill — or set them beside it — and let the gate table
above grow to say so. Then re-audit every View and Component against the
refreshed gate: the observable-binding leaks and rebuilding controls the audit
was written for, plus what the new skills add. The refactors the audit calls
for land here, while the codebase is small enough to move; the first is
[#1](https://github.com/AngelMunoz/DevNull.Client/issues/1), the commit-card
actions consolidated beside `CommitActions.toggleStar`. What the audit finds that
is a gap or a bug becomes an issue, not phase work: this roadmap grows no
issues of its own.

**Verify:** the refreshed skill gates every View and Component change; the
audit's refactors land with both suites green; a feed page renders through
the consolidated card actions.

## Issue index — next 10 work items

Ordered by priority and dependency. Each issue keeps its own contract,
verification steps, and file targets in the tracker.

1. [#80 — Windows ARM64 (`win-arm64`) releases](https://github.com/AngelMunoz/DevNull.Client/issues/80).
   Top priority: add native `windows-11-arm` Native AOT publish to the release
   workflow, fix the Windows RID project guard, emit dual `.sha256` sidecars,
   and add `"arm64"` to the Scoop manifest.
2. [#81 — Joined guilds navigation, missed commits, and read tracking](https://github.com/AngelMunoz/DevNull.Client/issues/81).
   `GET /api/v1/me/guilds`, `PUT /api/v1/guilds/{handle}/read`, missed-commit
   badges (`99+`), `read_from` unseen divider on boards, and `joined_guild`
   (`"because you joined"`) attribution in Following.
3. [#82 — Guild membership, mute, report, members list, and moderator board pins](https://github.com/AngelMunoz/DevNull.Client/issues/82).
   Join/leave, mute/unmute, private guild reports, paginated members list with
   `(moderator)` badge, and moderator pin/unpin on top-level board commits.
4. [#83 — Guild inline mentions (`guild_mentions`) and board replies](https://github.com/AngelMunoz/DevNull.Client/issues/83).
   Decode `guild_mentions` into clickable inline guild badges across feeds,
   polls, previews, translations, and Remotes; display matching replies
   directly on guild boards with parent context and `"View full thread"`.
5. [#84 — Guild creation and editing](https://github.com/AngelMunoz/DevNull.Client/issues/84).
   `POST /api/v1/guilds` (create or claim paused) and
   `PUT /api/v1/guilds/{handle}` (moderator edit), multipart icon upload,
   hashtag derivation parse leaf, and `202` pending-review handling.
6. [#85 — Stable profile mentions by captured UUID after renames](https://github.com/AngelMunoz/DevNull.Client/issues/85).
   Decode `Mention.Id` and open clicked mentions through
   `GET /api/v1/mentions/{user}` and
   `GET /api/v1/mentions/organizations/{organization}`.
7. [#69 — Your own moderation history](https://github.com/AngelMunoz/DevNull.Client/issues/69).
   `GET /api/v1/me/moderation-history` and an own-profile timeouts and bans
   section.
8. [#70 — Headlines: hot topics and their recaps](https://github.com/AngelMunoz/DevNull.Client/issues/70).
   `GET /api/v1/headlines` and `GET /api/v1/headlines/{headline}` beside the
   log, with each headline's recap commit page.
9. [#86 — Color swatches and guild hashtag disambiguation](https://github.com/AngelMunoz/DevNull.Client/issues/86).
   Exclude `color(#...)` from hashtag matching, render inline color swatches
   for explicit and digit-led hex colors, and show the composer
   `"Use as color"` hint for ambiguous letter-led hex hashtags.
10. [#6 — Calls in remotes: one-to-one and organization rooms](https://github.com/AngelMunoz/DevNull.Client/issues/6).
    The largest item: WebRTC audio surface, call state polling, ringing bar
    and call console, platform call sounds, and call history events across
    direct and organization remotes.

[#29](https://github.com/AngelMunoz/DevNull.Client/issues/29) remains deferred
until a native live transport is justified over polling.

## Not in scope

- **Core site issue commands (`POST /api/v1/issues`, `/feature`, `/bug`)** —
  those commands file issues against the site's own repository; this project
  is an independent third-party client.
- **Mobile push and web-session routes** — `PUT`/`DELETE /api/v1/me/push-token`,
  `PUT /api/v1/me/push-preferences`, and `POST /api/v1/me/web-session` serve
  the mobile app's push delivery and webview cookies only.
- **winget** — every release wants a pull request to the community manifest
  repository. Scoop installs and upgrades straight from our own release URL,
  so Windows package management rides scoop alone.
- **The signed media and icon routes** — remote images, voice notes, and guild
  icons arrive as day-stable signed URLs; the players and image loaders fetch
  them directly and Core never calls those routes.
- **The CLI API** — verified in sync through `baa02bbf`; the server's contract
  has not moved.
- **Encoding on Linux** — recording stays WAV, which the site accepts; playback
  rides the desktop's media framework, and encoding is a possible follow-up
  through the same framework if upload size ever matters.
- **Web-only surfaces without JSON API fields** — the profile README, public
  `/link/{url}` pages, another user's joined guilds on their profile, and the
  half-year (`half`) activity scale (which the server keeps off the API for
  now); they land if and when the server exposes API fields for them.
- **The guest join link and the developer count** — web session flows and
  guest page props with no API surface.
- **The web's mutuals page** — no JSON API; the follower and following lists
  in #4 are the API-backed part.
