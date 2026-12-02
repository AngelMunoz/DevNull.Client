# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [0.19.1] - 2026-12-02

### Added

- **Linux:** Native ARM64 builds now ship alongside x64 releases, and both the Flatpak channel and direct-install `.flatpak` bundles support `x86_64` and `aarch64` automatically.

### Fixed

- **Website:** Sidebar navigation buttons, the Commit button, and joined guild rows now keep consistent horizontal padding in both expanded and collapsed modes, collapsed joined-guild icons center cleanly with an unread dot indicator instead of aligning flush-left, and the right-aside profile stats wrap cleanly instead of clipping follower counts.
- **Editor:** Repository profile headers now display a compact, spaced summary of level, XP, unlocked badge count, and streak instead of an unspaced wall of individual badge cards with raw icon names.

## [0.19.0] - 2026-12-02

### Added

- **Website:** Guilds can be created and edited in the app. The directory's Create a guild button and a paused board's Claim guild action open a form with a live hashtag preview, a description, and an emoji or icon; a guild's moderator gets an Edit guild action with icon removal. Refusals show inline in the app's own words or the server's, and a submission that waits for review says so.
- **Website:** Hashtags that name an existing guild now render as a guild chip that opens that guild's board — in commit bodies, translations, poll options, scheduled commits, and Remotes messages. Guild boards also show the replies that match the topic beside root commits, each with its reply context and a `View full thread` action that opens the thread it answers.
- **Website:** Guild boards now offer Join/Leave, Mute/Unmute (revealed while not joined or muted), a Report guild action with a 500-character bounded dialog and confirmation, a clickable member count opening a virtualized members dialog that lists the moderator first with follow/follow-back buttons and Load more paging, and moderator Pin/Unpin board actions on top-level commits that update the pinned slot at once.
- **Website:** Joined guilds now appear under Your guilds in the sidebar with missed-commit badges (capped at `99+`), opening a joined guild board marks it read and places an unseen divider above the first commit from your previous visit, and commits surfaced from a joined guild on Following display a "because you joined" attribution beside the guild badge.
- **Workbench:** Joined guilds appear under Tracked guilds with missed-commit badges (capped at `99+`), opening a joined board marks it read and inserts a new-commits divider, Following commits surfaced from a joined guild show a "because you joined" label, scheduled commits render clickable guild chips, and board feeds include matching replies with an Open thread action.
- **Workbench:** Guilds can now be created, claimed, edited, joined/left, muted/unmuted, and reported (with a 500-character bounded dialog) from the directory and board headers; moderators can Pin/Unpin root commits on their board, and clicking the board's member count opens a virtualized Members drawer in the right-hand inspector listing the moderator first with follow controls and Load more paging.
- **Editor:** The Explorer shows joined guilds under `GUILDS` as `#<handle>.guild` with missed-commit badges and a `+ new` action, background guild tabs show unread dots, the status bar indicates the active guild board, the Command Palette adds guild actions, opening a joined board marks it read with an unseen divider, the scheduled queue renders clickable guild chips, and board tabs include matching replies with an Open thread action.
- **Editor:** Guild directory and board tabs support Create, Claim, Edit, Join/Leave, Mute/Unmute, Report, and moderator Pin/Unpin actions (logged to the Output panel), and an inline collapsible Members panel inside each guild tab lists the moderator first with follow controls and Load more paging.
- **Workbench & Editor:** Opening an organization from commit cards, author headers, search results, hover cards, mentions, or member lists now opens its organization page (square avatar, follower count and follow toggle, admins list, and Commits/Mentions feeds) instead of attempting to load a user profile.
- **Windows:** Native ARM64 builds now ship alongside x64 releases, and Scoop installs the matching native build automatically on ARM64 devices.

## [0.18.1] - 2026-11-22

### Added

- **Editor:** Bottom panel notification tabs show an accent dot whenever that category has unread notifications, and the dot clears once the notifications refresh as read; plain tabs (Activity, Remotes, Terminal) never show a dot.

### Changed

- **Editor:** Bottom panel tabs now appear in the order Activity, Levels, Follows, Replies, Mentions, Stars, remaining notification kinds, Remotes, and Terminal.

### Fixed

- **Editor:** Clicking a commit hash in a thread tab's breadcrumb chain now opens that ancestor's thread tab. Deleted ancestors stay visible in the chain as non-clickable `deleted` labels, and the chain aligns hashes and arrows vertically with breathing room under the tab strip.

## [0.18.0] - 2026-11-22

### Added

- **Guilds:** A commit posted to a guild names it under the body in every feed. The composer can target a guild board with `#handle` completion, and guilds ride the search dialog.
- **Website:** The sidebar gains a Guilds entry that opens the guild directory, searched and paged like the site. A guild opens its board in the app: identity header, a composer aimed at the board, and the pinned commit first.
- **Workbench:** The refs rail gains a Guilds row that opens the directory as a dense registry. A guild opens as `#handle` with its board as the center log, and the staging composer opens aimed at the selected board. A paused board is never aimed.
- **Editor:** The explorer gains a GUILDS branch that opens the directory as a tab. A guild opens as a `#handle` board tab, and the terminal opens aimed at the active board. A post refreshes the board.

### Fixed

- **Editor:** The reserved strip at the top of the window now takes the chrome color instead of the white window background, and the search icon no longer stands on a white block.
- **Editor:** A reply in a thread opens in its own tab when clicked, and its reply button opens the terminal on that commit.
- **Editor:** Memory stays bounded during long sessions: closing tabs or panels and reloading the pinned history tab release replaced views, hidden Terminal and Remotes panels mount only while open, and notification and follower lists virtualize.

## [0.17.1] - 2026-11-16

### Fixed

- **Feeds:** scrolling a cursor feed to the end now loads the next page on each arrival at the edge, so the log, profile, saved, history, and remotes thread feeds no longer stop after the first loaded page.

## [0.17.0] - 2026-11-16

### Added

- **Feeds:** cursor-paged feeds keep the post under the reader when new rows arrive, page older and newer content at the scroll edges, restore the same post after navigation, and keep a bounded 300-row window. The log, profile, Workbench history, Editor history, and remotes thread feeds use it, and their Load more buttons are gone.

### Fixed

- **Emoji:** Unicode emoji render with the native platform font on Windows and Linux; the Flatpak bundle includes Noto Color Emoji. Emoji-heavy bodies count against the server's limit in Unicode code points, not UTF-16 units.

## [0.16.0] - 2026-11-14

### Added

- **Workbench:** a second layout for wide screens — the feed as a source-control workbench with a refs tree, one history in the center, the checked-out commit in an inspector pane, a staging area for writing, and a status bar naming the ref, the lane, and the signing key. Pick it in Settings under Appearance; the change applies at once, and the default layout is one click back. Remotes, the More menu, and translations stay in the default layout.
- **Editor:** a third layout for wide screens — the feed as an editor: a pinned history tab, one tab per open thread with dirty dots, a notifications/activity/terminal panel, a command palette, and profiles as repository tabs with shields and contribution graphs. Pick it in Settings; the window's keyboard shortcuts and tray verbs reach it fully with its next integration.
- **Layouts:** the help key opens a keyboard cheatsheet in every layout, listing the keys the mounted layout answers; Escape closes it first.
- **Settings:** an Appearance row names the layout the window shows; a pick changes it at once, with no restart. The site's own layout is the default.
- **Remotes:** the inbox and the open thread share one router-free mount, so future layouts can host them side by side; the Website page looks and acts as before.
- **Workbench:** the refs rail gains a Remotes row with the unread count; selecting it shows the conversation list in the center and opens each chat in the right pane, one chat at a time, with the checkout closing as the chat opens and back.
- **Editor:** the Remotes activity opens the bottom pane on a REMOTES inbox tab beside Activity and Terminal, and each chat opens as its own tab with its own draft, poll, and unread dot; sharing a commit opens its chat tab.
- **Workbench:** replacing a page releases the previous page's program and model.
- **Layouts:** a retired layout releases the programs of the components it hosted.
- **Editor:** long threads virtualize their replies and keep only the rows near the viewport.
- **Lists:** long search, history, notification, scheduled, and workbench lists virtualize their rows.
- **Settings:** the time-zone list loads when the picker is used.
- **Translations:** translations are read from the file tier on demand; the process keeps no process-wide translation dictionary.
- **Composer:** post as one of your organizations: the composer leads with the identity avatar, and a chevron menu over it switches between you and your orgs. The pick rides every post — fresh, reply, quote, and scheduled — and a lost membership falls back to posting as you.
- **Commits:** members can delete and pin their organizations' commits, matching the server's ownership rule.

### Changed

- **Internals:** the app's window (its band, tray, gates, and loops) and the arrangement it shows (the site's sidebar, feed column, and routes) are separate modules now, so future layouts can mount inside the same window without a restart. Nothing you can see or click changed.
- **Packaging:** the Windows build upgrades System.Reactive to 7.0.0, so the .NET 11 Native AOT bundle builds without the WPF runtime pack.

## [0.15.0] - 2026-11-11

### Added

- **Commits:** a web address in commit text is a link now — it opens in your browser, in commit cards and in chat, and a chat link preview card opens its address too.

### Fixed

- **Commits:** mentions and hashtags in commit text now sit on the text line at text size, instead of standing taller than the words around them.
- **Commits:** an author's name, handle, and avatar open their profile — a person's profile or an organization's page — in commit cards, replies, notifications, and search, instead of opening the commit behind them.

## [0.14.0] - 2026-11-10

### Added

- **Notifications:** a notification about your organization's commit now says so — "replied to @acme's commit", "mentioned @acme" — and an organization that acts shows with its square avatar.
- **Profile:** mentions in a bio are links now — a name with a page here opens that profile, and a name without one opens its GitHub page.
- **Profile:** you can go live from your own profile — share a YouTube or Twitch link for up to twelve hours, and your name carries a Live marker that opens the stream. People you follow who are live stand in a Live now list in the sidebar, and a person's first commit now says so in your notifications.
- **Commits:** your own commit's star count opens the list of who starred it, newest first, with more on demand. Another user's commit keeps its count read-only.
- **Profile:** a profile picture opens in the image viewer at full size — from the profile header, the profile card, and the hover card.
- **Search:** the results gain a Latest tab beside Most relevant — matches from the past seven days, newest first — read from the same results, so switching costs no new search.

## [0.13.0] - 2026-11-10

### Added

- **Commits:** a code block now shows a title over the code — the file name the author gave the block, or its language when there is no file name.
- **Log:** the feed catches up on its own — a commit approved late lands in its place on the next check without a reload, a burst of late commits lands as one batch, and selecting Log again scrolls to the top.
- **Commits:** a hashtag in commit text is a link now — it opens the search for that tag. A hashtag inside code stays plain text.
- **Organizations:** a commit by an organization now shows the organization as its author, with a square avatar that opens the organization's page. The commit carries no star, report, poll or pastéis control, and a member of the organization can delete it.
- **Organizations:** an organization's page gains a Commits tab beside Mentions, with the organization's own commits in cursor pages. Signed members also see the organization's pending commits there.
- **Remotes:** an organization thread now shows a mentions bell with the count of mentions that wait for you. A click jumps to the newest mention. The bell stays read-only until the site offers a signed mark-read call.

## [0.12.0] - 2026-11-10

### Added

- **Search:** organizations join the results — the search palette and the search page show matching organizations under their own heading below the people, the keyboard walks people and organizations as one list, and a result opens the organization's page; the client now reads the site's profile search and no longer calls the deprecated people endpoint, and in a short window the palette keeps its input and footer in place while its list scrolls inside the card.
- **Profile:** the follower and following counts open their lists — each row carries the follow control with "Follow back" for people who follow you, and the Following list gains an Organizations section above the people with its own show-more.
- **Organizations:** an organization's page now carries a follow button with its follower count, so you can follow or stop following it without leaving the app; an organization nobody has claimed yet shows a claim action, and a claim the site refuses answers in the site's own words on the page; the organization's lane color now draws on its avatar and handle.

### Fixed

- **Profile:** the profile header now folds to a compact row — avatar, name, handle, and counts — when the window is short or the reader scrolls into the feed, so the feed keeps most of the window; a chevron beside the header pins it open or folded.
- **Remotes:** the ring that marks a message you jumped to now starts its beat when the row appears, so on a slow machine it no longer fades before the row is shown.

## [0.11.0] - 2026-11-07

### Added

- **Replies:** a reply chooses who it goes to. Everyone the parent addressed is in by default, the picker above the body box excludes people, the commit author always stays, and a reply carries at most 100 participants across its picks and its mentions.
- **UI:** the commit card's secondary actions gather into one More menu — copy link, send in Remotes, follow, mute, block, report, and delete for your own commits — with the site's confirm asks for block and delete and the undo toast after a delete.
- **Reports:** a commit you do not own can be reported with screenshots — pick up to three images, describe each one for people who cannot see them, choose a reason, add optional details, and send; the report and its attachments stay private to you and the moderators.

### Fixed

- **Log:** "Back to the log" on a thread now returns to the log tab the reader left, at the parked place, instead of always Latest; a thread opened with no log behind it still lands on Latest.

## [0.10.0] - 2026-11-06

### Added

- **Remotes:** an approved commit can be shared into a direct remote from its card — pick a developer by name or handle (anyone out of reach says why and stays unpickable), see the commit you are sending, and Send posts the commit's link as the message and opens the conversation.
- **Devices:** the approval page now names the app it approves — "DevNull Client on _device_" instead of a bare device name — and Settings → Devices shows each device's app name the same way, so two apps on one computer read apart.
- **Installer (Windows):** the terminal command `devnull` starts the app from any shell; the full `DevNull.Client.exe` shim stays beside it.
- **Threads:** returning to a thread you left restores your reading position in what you had loaded.
- **Composers:** an emoji picker beside the commit body — search or browse the catalog, and the emoji you pick lands at the caret without moving it; both the commit and the reply composer have it. The catalog rides the feed's virtualized panel, so browsing and searching build only the rows near the viewport instead of the whole catalog, keeping the picker's memory at the size of the grid on screen.

### Changed

- **Devices:** an install now introduces itself with the machine's own name on the site's devices page — the way the site's official apps do — instead of "devnull on Windows", and it sends a stable app id of the form `windows:me.tunaxor.devnull.client`; approvals made before this change keep the names they were given.
- **UI:** every page and component binds the dispatcher the app captured at startup (MVUish.Avalonia 3.0.0), and the stores, images, dialogs, and shell post through that same instance; a replaced process-global dispatcher can no longer strand or hijack a running page.
- **Tests:** the UI suite runs in the parallel pool again, capped at four workers because every UI test shares the one headless session; the memory-budget and keyboard checks, and the two tests that need global focus or a transient animation, mark themselves sequenced so Expecto runs them alone.
- **UI:** commit-card stars, pastels, and poll votes run through one shared action flow on every feed and thread page, and each result settles into the page that owns the card; a star on a search result now shows at once instead of waiting for the next search.
- **UI:** every page's pinned title, error card, and busy or empty line now render through one shared header, and the log, notifications, saved, scheduled, search, profile, organization, settings, about, and sign-in pages all project through it.
- **Sign-in:** the terms gate now says plainly what this is: an unofficial, third-party app that talks to /dev/null's public API, which may change and break the app without notice. The terms and the privacy policy remain /dev/null's own.

### Fixed

- **UI:** danger buttons read clearly in the dark theme: their labels sit in the theme's on-danger color instead of red on red.
- **Threads:** a click on "Back to the log" works again on Windows — the window's drag strip no longer covers it, and the search box's top edge clears the same strip.
- **UI:** a commit thread's card no longer rebuilds on every clock tick; the per-tick copies stayed bound until the thread closed, so long sessions no longer grow with the clock.
- **UI:** the timeline's scroll-to-top works after the log is stashed and brought back: the feed follows the page's own return-to-top signal, so every request reaches the open log instead of stopping after the first leave.
- **Composer:** staged image previews decode to the size they show and free their memory when the strip rebuilds or an image is removed — long writing sessions with several photos no longer hold the pixels of pictures already removed.
- **Toasts:** the delete-undo toast follows the live state instead of freezing at the moment it appeared.

## [0.9.0] - 2026-10-31

### Added

- **Threads:** an org's pinned messages ride with its thread. A row over the reading names the count and the latest pin, and opens the list of them; a maintainer pins or unpins any message beside it — the first pin asks, with a choice never to ask again — and the site's own words answer a refusal or a full pin list. A member sees the pin mark without the control.
- **Organizations:** an organization has a page of its own. An @mention that names one opens it: its avatar, name, and bio, the location, website, and GitHub lines it carries, and every commit that mentions it, newest first, with the site's address beside them.
- **Installer (Windows):** the app installs with Scoop straight from the release — `scoop install https://github.com/AngelMunoz/DevNull.Client/releases/latest/download/devnull-client.json` — and `scoop update` picks up each new release from the same URL. The release's SHA-256 pins what gets installed, and pre-release builds stay off the channel.
- **Installer (Linux):** the app installs as a flatpak from the project's own channel — `flatpak install --user --from https://angelmunoz.github.io/DevNull.Client/me.tunaxor.devnull.unoffclient.flatpakref` — and `flatpak update --user` picks up each new release from the same address. Each release also carries a `.flatpak` bundle for direct installs (`flatpak install --user <bundle>`). The browser sign-in callback, the tray, voice-note recording and playback, and the ssh-key source all work inside the sandbox; the system notification sound stays silent there — the sandbox cannot reach the desktop's own sound theme.

## [0.8.0] - 2026-10-31

### Added

- **Composer:** the composer suggests who and what to mention. Typing `@` opens the site's own completions — the people you follow first on a bare `@`, the thread's people first in a reply, the quoted author first in a quote, organizations once the query has letters — with the site's pauses while you type and its quiet states: `Searching…`, the fatal line when nobody matches, and the slow-down sentence when the server asks for a rest. The arrow keys walk the rows, Enter or Tab completes the handle with its spacing, and Escape closes; a reply's composer asks fresh every time, while every other one remembers its answers. Typing `#number` opens the issue or pull-request card the site shows — never for a color like `#000`, never inside a code fence — and completing it replaces the number with the issue's address.
- **Who to follow:** the wide window's right column now suggests three people beside a profile or a commit thread — the people you follow know first, with their bio and a reason line. Refresh moves to the next round, a spare takes the place of anyone marked not interested, and a failed dismissal leaves the row in place.
- **Settings:** the account's translation language, automatic translation, timezone, and local-time choice are saved from the app. The languages are the site's own list, a search box finds any of them, a chosen zone can show the local time on the profile, and the device's own zone and language are one click away.
- **Commit cards:** a commit in another language can be read in yours. Translate asks the site for the translation and swaps the body, names the source language, and Show original brings the commit back; a refused translation shows the site's own words with the button ready to try again. A translation you fetched stays when you come back, even after a restart, and with automatic translation on the feed reads every card in your language as soon as the setting is known. A card's time tooltip gives the exact moment in your zone.

## [0.7.0] - 2026-10-30

### Added

- **Commit actions:** one of your own commits can be pinned to the top of your profile. The pin sits with the star, pastel, and quote actions on your top-level commits — on your profile's feed and on its thread — and flips between Pin and Unpin as the pin moves; the profile shows the pinned commit under a Pinned mark above everything else, where it stays until you unpin it.
- **Threads:** each thread lists the related commits under it — the commits closest to it in meaning, as full cards you can open, star, and answer from. A thread with nothing close shows nothing.
- **Search:** Ctrl K opens the site's search palette anywhere — even mid-sentence — and the sidebar carries a Search row for it. The palette finds people by name or handle and commits by what they are about, with the site's own pauses while you type, the slow-down line when the server asks for a rest, and the fatal line when nothing matches. Enter opens a person's profile or a commit's thread; "Write a commit" is a few keystrokes away. Each search you settle on becomes one of your three recents for the next open. "See all matching commits" opens the results page: the term in its box, the match count, the same cards as the feed, and the quiet suggestions while the box is empty.

### Fixed

- **Threads:** the thread page hands its cards the reading column's full width, the same width the feed hands its own — a page-wide inset had narrowed every card on it, and the widest lines slid past the column's edge.
- **Commit cards:** a link card no longer widens with its address: it follows the site's own — the site's name (or its host) on the mono line, the title at two lines, and a link whose page never gave a title stays absent.

## [0.6.0] - 2026-10-29

### Added

- **Composer:** a commit can be scheduled. The clock toggle beside the poll button opens a picker bounded the way the site's is — a day within thirty, an hour, a five-minute step — and the commit button becomes Schedule commit; images, descriptions, and a poll ride along. The queue is private: a Scheduled commits page lists what waits with its moment and status, offers Commit now (the row settles in place, its body kept, and goes through the usual review) and Cancel, moves between its pages, and answers a conflict with the server's own words.

### Fixed

- **Desktop:** the name this install carries on the site's devices page follows its own platform — a Linux machine no longer introduces itself as a Windows one.
- **Remotes:** a chat draft typed just before leaving the page survives the leave. The words now park as they are typed and the on-disk copy settles once the typing rests, so a quick switch away and back — or a busy moment in the interface — no longer drops them.
- **Threads:** a reply posted from a commit's thread shows on the thread at once. The page re-reads the replies when the reply lands, instead of waiting for the next visit.

## [0.5.0] - 2026-10-29

### Added

- **Desktop:** the app asks for the terms. When the account's own answer from the server says the terms in force were not accepted, one dialog stands over the app that cannot be clicked away: the terms and the privacy policy open in the browser from it, a ticked box arms Accept, and Accept records the version the app showed. Accepting once satisfies every app on every device. A session saved before this change does not open the ask on its own; the first account refresh decides.
- **Remotes (Linux):** voice notes recorded on the web now play. A note in the web's Opus format rides the desktop's own media player, with the same speed cycle, live volume, position, and seek as a WAV note, and the note's bytes never touch the disk. A desktop without the media framework keeps WAV playback and says so in the log when a web note cannot play.
- **Settings:** the keys approved to sign as the account are listed and can be revoked. Each row shows the key's name, fingerprint, and when it was approved and last used; this app's own row is named and its revoke is worded as the sign-out it is — revoking it signs the app out at once, revoking any other key removes it from the list.
- **Commit actions:** deleting a commit can be undone. A delete leaves one quiet toast for the site's 30-second undo window: Undo restores the commit and the log reloads with it back, the window's end dismisses the toast on its own, and a restore the server refuses answers with the site's own words.
- **Composer:** staged images can be described. Each staged photo carries an optional description for screen readers with a live count against the site's 1000-character bound — an over-long description is refused before anything is sent, and posts that describe nothing are sent exactly as before.

## [0.4.0] - 2026-10-28

### Added

- **Client:** the app now keeps a log that follows its flows. Every use case — sign-in, session restore, the feeds and threads, posting, the chat's polls and pushes, the image cache, the local files, and the platform heads' own workers (the scheme registrars, the audio capture and playback, the system sounds) — records what it starts, what finishes, and what fails, so a misbehaving session can be read instead of guessed at. The log lands in the console and in one file per day under the app's data folder. Secrets and user content stay out: no tokens, no key material, no message bodies, and server answers are trimmed to the error reason. A `DEVNULL_LOG_LEVEL` value (`TRACE`, `DEBUG`, `INFO`, `WARN`, `ERROR`) overrides the build's default level, so a release install can be traced without a rebuild.
- **Core:** the site's direct messages ("Remotes") are now available end to end: the inbox with its tabs, search, and pins; one-to-one and org threads with typing, read receipts, and live reaction changes; messages pushed with images or a voice note; stashing, muting, pinning, and emoji reactions; merging or dropping an incoming request; and finding people to write to, then starting, renaming, and staffing orgs. The Remotes settings on the signed account (who can push, whether pulls are shared) come with it and can be changed.
- **Core:** a voice note is checked before it is sent: Opus WebM or WAV, within the server's upload cap, carrying the 48 loudness bars the player draws.
- **Core:** a draft can be previewed as the commit it would become — the body it is kept as, the segments it renders from, its excerpt, and its mentions — without the draft being kept.
- **Remotes:** messages wear their reactions. A bubble carries a chip per emoji with its count; the chip's tip names who left it, a long-press-free picker offers the three quick picks and the thread's most-used emojis, and a tap reacts (or takes your reaction back) with the chip updating at once before the server settles it. Double-clicking a bubble toggles the heart.
- **Remotes:** every conversation action is at hand. The thread header's menu pins/unpins, stashes/pops, and mutes for an hour, until tomorrow, for a week, forever, or off; direct threads add view-profile and block, org threads add leave — and the destructive picks ask first, with the site's own words on what they do. Org headers show the member stack, and maintainers get the org menu: rename, add members with the share-history choice, promote or demote each member, and remove any one of them. The inbox's "new org" picker starts an org from the people the search found, with an optional name, and opens its thread when the server answers. When the server refuses any of these, the pane says so with the server's own message.
- **Remotes:** conversations are now two-way. Push stages the message at once and swaps in the stored one; a refused push offers a retry that reuses the same message id, so the server stores it once at most. The composer carries a 2,000-character counter (quiet until 80%, warning color from 95%, danger at the limit, thousands grouped the way the site shows them); Enter pushes and Shift+Enter makes the newline, while Esc cancels the reply or discards a live recording. The input fills the whole space between its tool buttons and Push on any window size, a pasted image (Ctrl/Cmd+V) stages the same way a picked one does, and typing `@` offers the thread's handles — the partner's, or the org's members — with a pick completing the handle at the caret. Staged images wear the commit composer's own chip — a thumbnail, the name, and remove — and a voice note rides alone the way the site keeps it: while one is staged, the box closes to typing and images can no longer be added. The link-card picker chooses which link gets the card, and an unsent draft parks itself per conversation and comes back on return, silently the way the site's chat does. When the thread does not take pushes, the composer is replaced by the word on why — merge/drop for a fetched request, or the waiting/restricted/closed line.
- **Remotes:** a conversation now reads like the site's: the checked-out thread shows day breaks, author runs as bubbles (yours on the accent fill, theirs on the quiet surface), quiet org event lines, org author labels, a typing line whose three dots chase while the partner types, and `pushed`/`pulled`/`pulled by N` receipts under the newest message. Every run ends in its clock time — yours right-aligned, theirs left — except the one run whose line is the receipt. Reply ghosts peek above their answers and clicking one walks the thread back to the original and rings it — or says the site's own word when the original is beyond reach. Scrolling up loads older pages, the `HEAD · N new` divider marks the messages that arrived unseen, `back to present` (or the unread count) returns to the bottom, images open from their bubbles, and a pending link card settles once the server has read it. Leaving the page and coming back reopens the same conversation at the same reading place.
- **Remotes:** the direct-message inbox now has a page of its own (`/remotes`): the Open, Fetched, and Stashed tabs (Fetched only while the account takes requests, and carrying the waiting count), a search that lists both matching conversations and people to start a new remote with, rows with unread pills, pins, mute marks, and org previews, and merge/drop actions on fetched requests. The sidebar carries a Remotes entry with the live unread badge, hidden while the account has the feature off. Wide windows show the site's two columns — the inbox takes a fixed share of the strip, floored so its rows stay readable — and below the breakpoint the page shows one pane: the inbox until a conversation opens, then the thread full-width with a back row above it. Scroll to the end of a tab and the next page loads by itself. The chat's polls follow the window's own visibility, the way a visible tab polls on the web: they run while the window stands on screen — focused or not — pause only once it hides (minimized or in the tray), and wake at once when it returns.
- **Remotes:** voice notes record and play. The composer's mic opens a recording lane with a live meter and clock (a half second minimum, a minute ceiling, the warning color through the last ten seconds); a stop stages the note as a chip that pushes alone or with a draft, and a cancel keeps nothing. A stop pressed while the microphone is still opening cancels the take the moment the open lands — one click stops, the lane never resurrects — and an open that beats the lane's first layout still records instead of vanishing. A received note draws its 48-bar waveform: play/pause with the clock, a speed cycle (1x/1.5x/2x) that retimes the note from where it stands rather than restarting it, a volume control whose moves land on the sounding note and are saved for the next one, and the bars filling as it sounds — one note at a time, the way the site plays them. Leaving a conversation stops the sounding note, and a recording opened there releases the microphone. The microphone opens only when the mic is clicked, never when a conversation opens. On Windows the OS's own media player decodes each note's format, so the web's Opus notes sound too, and a take records the room's real sound; on Linux this build plays WAV notes. On a platform that hands the app no audio engine, the mic stays hidden.
- **Remotes:** pings run both ways. The composer carries a ping button — a quiet nudge for the partner or the whole org — and a ping that lands on an open conversation logs the site's own event word (`you got a ping`) and plays the system's notification note: your own ping sounds even while muted, a partner's stays silent through a mute, and pings that were already there when the conversation opened stay still.
- **Audio (Windows):** the microphone and speaker run through Windows' own audio stack (WinRT AudioGraph): capture at the voice-note format with a live level meter, playback with speed and volume, permission refusals named in plain words. The system notification sound plays through the OS media player.
- **Audio (Linux, Windows):** Added the native infra in order to handle sound play.

### Changed

- **Packaging:** the app is now built from a shared client plus one executable per platform (Windows and Linux) instead of a single cross-platform build. Nothing changes for existing installs: the shipped executable keeps its name and the `devnull://` handler keeps working. This is groundwork for platform-native features (audio, notifications) implemented per platform behind shared contracts.

### Fixed

- **Core:** the site renamed the user field `username` to `handle` across its whole API, which broke the client's timelines, notifications, and mentions. Every decoder reads the new field, the client's own vocabulary follows the site's, and a chat message's reply id now reads as absent where the server hides it. Saved sign-in sessions keep working.

## [0.3.1] - 2026-10-24

### Changed

- **Composer:** attaching a photo sends the file as-is, and the server re-encodes the post. **Breaking (behavioral):** a photo over the 10 MB staging cap is now refused instead of being downscaled on the desktop first.

### Fixed

- **Composer:** removing an image, opening a poll, posting, or leaving the page returns the staged photos' memory to the OS, so an attach-and-remove session no longer stays above the app's resting footprint. Pasting a photo costs its file size in memory, not a full-resolution copy.

## [0.3.0] - 2026-10-24

### Added

- **Sidebar:** the desktop navigation collapses to the site's 80 px icon rail and expands again from a Collapse/Expand row under Commit. The rail centers its icons, unread badge, and avatar; the choice persists between runs, the labels become tooltips, and the reading column grows into the freed width.

### Changed

- **Log:** polls follow the site's design. An open poll shows one choice plus a Vote button, and the results show a fill bar per option, the viewer's check, the share, and the time left or `Final results` under the options. Counts stay hidden until the server publishes them, a poll before approval waits for the commit, and a poll past its close stops taking votes.
- **Composer:** the poll editor is a bordered fieldset with a 50-character option cap, X remove buttons, a `Poll length` select, and an icon-only Add poll button that disables while images are staged.

### Fixed

- **Memory:** attaching large photos costs their posting size, not their camera size. Pasted and picked images re-encode to the service's posting bound before staging, so staging and uploads shrink about eightfold; previews decode at thumbnail size, feed images decode to their displayed height, and the viewer decodes to the window. An attach-and-view session that ratcheted the working set by over a hundred megabytes now stays nearly flat.
- **Memory:** the image memory cache carries a 5 MB budget sized from what the service actually serves (PNG payloads averaging ~60 KB), with the on-disk cache serving every eviction — image browsing no longer parks tens of megabytes of payloads in memory.
- **Composer:** the staged-image strip no longer rebuilds on every keystroke of the reply box; it rebuilds only when the staged list itself changes.
- **Shell:** the window paints the themed background to its edges. The desktop no longer shows through beside the sidebar, and the account avatar is no longer clipped in the rail.
- **Log:** a fenced code block now shows the characters the server escaped in its highlighted HTML. Quotes, angle brackets, and ampersands no longer appear as `&quot;`, `&lt;`, `&gt;`, and `&amp;`.

## [0.2.0] - 2026-10-23

### Added

- **Shortcuts:** the site's keyboard shortcuts work across the window: `j`/`k` walk the commits (paging the feed past what is on screen), `Enter` opens the focused commit, `y`/`r`/`q` copy its link, reply, and quote, `c` composes, `g` then `l`/`e`/`p`/`s` jumps to the log, trending, profile, and settings, and `?` shows the full list. They pause while you type and while a dialog is open. Ctrl/Cmd+Enter posts straight from the composer. The commit under keyboard focus paints the accent wash, so the walk is always visible.

### Fixed

- **Log:** clicking "N new commits" returns the reading place to the top of the fresh page again. The scroll-place memory added in 0.1.1 kept the old offset across the refresh, so the new commits loaded above an unmoved viewport.

## [0.1.1] - 2026-10-23

### Fixed

- **Memory:** scrolling and navigating no longer grows memory without bound. Themed colors now resolve through style classes instead of per-control observable bindings, so every control that leaves the screen is collected; a scrolling session that retained tens of megabytes now stays inside a fixed budget.
- **Memory:** the log page is no longer kept alive between visits. Returning to a log reloads fresh content and restores the reading place and open reply drafts through the timeline service, so leaving the page releases it completely instead of holding every row ever rendered.
- **Memory:** decoded images are released when they leave the screen (feed images, avatars, staged previews), cutting the native memory the garbage collector cannot see.
- **Shell:** the account sidebar and profile aside rebuild only when the signed-in user changes; unread updates no longer rebuild them.
- **Log:** the tab strip and shared composer follow the route through the state loop; a signed-in session refresh no longer touches the composer's draft.

## [0.1.0] - 2026-10-22

### Added

- The desktop client for dev-null.sh: sign-in through device authorization with an Ed25519 device key, and `devnull://` scheme registration per operating system.
- The log feed, threads, notifications, saved commits, profile, settings, and about pages, with session-guarded routes and deep links.
- Commit actions: post, reply, quote through the `/quote/:id` route, star, mute, block, and report; commits sign through the CLI protocol or the signed JSON API.
- Images end to end: attachment staging from files, the clipboard, and screenshots; multipart upload; cached loading; and the viewer.
- The tray icon with unread polling, the close-to-tray guard, light and dark themes that follow the system, and the narrow drawer layout.
- The single-instance guard; a second instance completes the sign-in callback headlessly.
