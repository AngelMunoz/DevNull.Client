module DevNull.Client.Workbench.WorkbenchChrome

open System
open Avalonia.Controls
open DevNull.Client.Core.ApiTypes

/// One refs tree row: the ref and the count it shows, when it has one.
[<Struct>]
type RefRow = { Ref: Ref; Count: int option }

/// The counts the refs tree carries beside its rows.
[<Struct>]
type RefCounts = {
  Saved: int
  Scheduled: int
  Unread: int
  Remotes: int option
  GuildMissed: int
}

/// The refs tree's model: the rows it lists, the one that holds HEAD,
/// and the joined guilds tracked below the main refs.
[<Struct>]
type RefsModel = {
  Rows: RefRow list
  Selected: Ref
  JoinedGuilds: JoinedGuild list
}

/// The status bar's model: the checked-out ref, the signed-in handle,
/// the last fetch, and the clock the fetch line reads against.
[<Struct>]
type StatusModel = {
  Ref: Ref
  Handle: string
  FetchedAt: DateTimeOffset option
  Now: DateTimeOffset
}

/// Renders the refs tree from its model stream. A selected row carries
/// the HEAD marker, mono, and the active nav wash. Joined guilds render
/// in a virtualized TRACKED GUILDS section below the main refs; the
/// last row asks for the default layout.
val refs:
  model: IObservable<RefsModel> *
  onSelect: (Ref -> unit) *
  onUseDefaultLayout: (unit -> unit) ->
    Control

/// The refs tree rows in display order: Latest, Following, Trending,
/// then Saved, Scheduled, Notifications, and Remotes with their counts,
/// then the Guilds row carrying total missed commits when positive.
/// The Remotes row always stands; its count is none while the account
/// has remotes off.
val rows: counts: RefCounts -> RefRow list

/// The status bar's one line: the ref, the handle, and the fetch time.
val statusText: model: StatusModel -> string
