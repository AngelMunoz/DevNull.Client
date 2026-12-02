module DevNull.Client.Editor.HistoryTab

open System
open DevNull.Client
open DevNull.Client.Editor
open Avalonia.Controls
open Avalonia.Threading
open DevNull.Client.AttachmentSources
open DevNull.Client.Core.Api
open DevNull.Client.Env
open DevNull.Client.Core.ApiTypes
open DevNull.Client.Core.Capabilities
open DevNull.Client.Core.Http
open DevNull.Client.Errors
open DevNull.Client.Formatting
open DevNull.Client.ImageCache
open DevNull.Client.Profiles
open DevNull.Client.Remotes
open DevNull.Client.Stores
open DevNull.Client.TranslationCache
open DevNull.Client.UiClock
open DevNull.Client.UserSettingsStore
open MVUish.Avalonia

/// What the frame reads from the pinned history tab: the number the
/// dirty dot shows, when the last page landed, and whether a page is
/// on its way. The number is the page's own `NewCommitsCount`.
[<Struct>]
type Snapshot = {
  NewCount: int
  FetchedAt: DateTimeOffset option
  Head: string option
  Loading: bool
}

/// What one history tab needs from its host: the signed workers, the
/// signed-in session, the selected ref, the zone the times show in,
/// the host's active stream, and the frame's snapshot sink.
type Props<'env
  when 'env :> IProvideClock
  and 'env :> IProvideNonceSource
  and 'env :> IProvideSigner
  and 'env :> IProvideHttp
  and 'env :> IProvideUiClock
  and 'env :> IProvideImageCache
  and 'env :> IProvideDispatcher
  and 'env :> IProvideRemotes
  and 'env :> IProvideProfiles
  and 'env :> IProvideTranslations
  and 'env :> IProvideUserSettings
  and 'env :> IProvideAttachmentSources
  and 'env :> IProvideBrowser> = {
  Env: 'env
  Session: SignedInSession
  Log: LogKind
  Zone: Zone
  Active: IObservable<bool>
  Now: unit -> DateTimeOffset
  /// The reading place this ref returns to, or empty for a fresh read.
  Restore: EditorPlace voption
  /// A named nudge from the host: read the first page once more.
  Refresh: IObservable<unit>
  OnSnapshot: Snapshot -> unit
  /// The feed's reading anchor, so the host can park the place.
  OnAnchor: FeedWindow.Anchor -> unit
  /// A card click: the host opens the commit's thread tab.
  OnOpen: Commit -> unit
  /// The inline reply action opens the terminal on this commit.
  OnReplyRequested: Commit -> unit
  /// The quote action opens the terminal over this commit.
  OnQuoteRequested: Commit -> unit
  /// The author flyout opens this account's repository tab.
  OnOpenRepo: string -> unit
  /// Opens an organization's tab from a card or mention.
  OnOpenOrg: string -> unit
  OnOpenGuild: string -> unit
  /// A share sends its recipient here: the frame opens the chat as a
  /// remote tab. Runs on the UI thread.
  OnShared: User -> unit
  /// One read's result, for the frame's output log.
  OnFetch: Result<unit, string> -> unit
}

/// The tab's state logic, exported so the update stays testable
/// without a running page.
module State =

  /// One ref's commits, the pager cursor, the head the poll checks
  /// against, and the page's own new count.
  type Model = {
    Loading: bool
    Error: AppError option
    Feed: FeedWindow.Window<CommitNode>
    Anchor: FeedWindow.Anchor voption
    Head: string option
    NewCount: int option
    /// The newer commits a poll heard but did not add; the next
    /// poll reports them as arrived.
    Ranked: bool
    /// Whether the one-minute poll runs.
    Polling: bool
    FetchedAt: DateTimeOffset option
    /// The card actions and their dialogs.
    Cards: EditorCards.State
    /// The shared clock's last tick, for the relative times.
    Now: DateTimeOffset
  }

  /// The messages of one history tab.
  type Msg =
    | Fetched of Result<LogPage, AppError>
    | MoreRequested
    | Appended of cursor: string option * Result<LogPage, AppError>
    | NewerRequested
    | Prepended of cursor: string option * Result<LogPage, AppError>
    | AnchorMoved of FeedWindow.Anchor
    | ActiveChanged of active: bool
    | ClockTicked of moment: DateTimeOffset
    | CheckNew
    | NewChecked of Result<LogPage, AppError>
    | Opened of Commit
    | CardMsg of EditorCards.Msg
    | RefreshRequested

  /// The fresh state: the first page is on its way.
  val initial: Model

  /// The rows the window holds, in display order.
  val internal itemsOf: model: Model -> CommitNode list

  /// The older cursor of the window.
  val internal olderOf: model: Model -> string voption

  /// The newer cursor of the window.
  val internal newerOf: model: Model -> string voption

  /// A model with one loaded page, for tests and fixtures.
  val internal withPage:
    items: CommitNode list * nextCursor: string option * model: Model -> Model

  /// Whether this model's subscription set carries the one-minute
  /// poll.
  val polling: model: Model -> bool

  /// What the frame reads from this model.
  val snapshot: model: Model -> Snapshot

  /// The request one poll sends: the since head, the heard ids as
  /// arrived, the live ids as pending, and the last 20 live ids
  /// reversed as the loaded range.
  val pollRequest:
    props: Props<'env> * model: Model * head: string -> Logs.Request

  /// Applies one message.
  val update: props: Props<'env> * msg: Msg * model: Model -> Model * Cmd<Msg>

  /// The tab's inlets from outside: the host's active stream, the
  /// refresh nudge, and the shared clock, plus the poll while the
  /// host's active stream holds true.
  val subscribe: props: Props<'env> * model: Model -> Sub<Msg>

/// The tab's view: one virtualized feed over the loaded commits, with
/// edge paging and the error card over it.
val view:
  props: Props<'env> *
  model: IObservable<State.Model> *
  dispatch: Dispatch<State.Msg> ->
    Control

/// The tab's program, with its update loop bound to the caller's
/// dispatcher.
val program:
  props: Props<'env> -> Program<unit, State.Model, State.Msg, Control>

/// Starts the tab's program. The caller owns the returned handle and
/// disposes it when the tab truly closes.
val mount: dispatcher: IDispatcher * props: Props<'env> -> Control * IDisposable
