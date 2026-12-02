module DevNull.Client.Workbench.WorkbenchHost

open System
open Avalonia.Controls
open Avalonia.Threading
open MVUish.Avalonia
open DevNull.Client.AttachmentSources
open DevNull.Client.Components
open DevNull.Client.Core.ApiTypes
open DevNull.Client.Core.Capabilities
open DevNull.Client.Core.Http
open DevNull.Client.Env
open DevNull.Client.Errors
open DevNull.Client.Formatting
open DevNull.Client.ImageCache
open DevNull.Client.LastVisitStore
open DevNull.Client.Natives
open DevNull.Client.Profiles
open DevNull.Client.RecentSearchStore
open DevNull.Client.Remotes
open DevNull.Client.SettingsStore
open DevNull.Client.Stores
open DevNull.Client.UiClock
open DevNull.Client.TranslationCache
open DevNull.Client.UserSettingsStore
open DevNull.Client.Views
open DevNull.Client.RemotesState

/// One live history program: the ref it shows, the place it restored,
/// its root view, the handle that ends it, and the named refresh inlet
/// a post uses.
type HistoryChild = {
  Ref: Ref
  Restore: HistoryColumn.Place option
  View: Control
  Handle: IDisposable
  Refresh: unit -> unit
}

/// One live inspector program: the checkout id it serves, its root
/// view, and the handle that ends it.
type InspectorChild = {
  CommitId: string
  View: Control
  Handle: IDisposable
}

/// One live thread program: the commit it shows, its center and
/// parents views, and the handle that ends it.
type ThreadChild = {
  CommitId: string
  View: ThreadMode.View
  Handle: IDisposable
}

/// One live repository home: the kind and handle it shows, its center
/// and people-list views, and the handle that ends it.
type RepositoryChild = {
  Kind: RepositoryHome.RepoKind
  RepositoryHandle: string
  View: RepositoryHome.View
  Handle: IDisposable
}

/// One live notifications center: its root view and the handle that
/// ends it.
type NotificationsChild = { View: Control; Handle: IDisposable }

/// One live guild registry: its root view and the handle that ends
/// it.
type GuildRegistryChild = { View: Control; Handle: IDisposable }

/// One live guild board home: the handle it shows, its center and
/// members-drawer views, the handle that ends it, the named refresh
/// inlet a post uses, and the hook that pushes fresh joined-guild
/// watermarks into the running child.
type GuildChild = {
  GuildHandle: string
  View: GuildHome.View
  Handle: IDisposable
  Refresh: unit -> unit
  SetJoined: JoinedGuild list -> unit
}

/// One live remotes mount: the shared inbox and thread controls, and
/// the tracked handle that ends them.
type RemotesChild = {
  Mount: RemotesMount.Mount
  Handle: IDisposable
}

/// The remotes child's start: the signed-in session the mount reads.
[<Struct>]
type RemotesStart = { Session: SignedInSession }

/// One live search palette: its root view and the handle that ends it.
type SearchPaletteChild = { View: Control; Handle: IDisposable }

/// One live search center: its normalized term, its root view, and the
/// handle that ends it.
type SearchChild = {
  Term: string
  View: Control
  Handle: IDisposable
}

/// The host's state: the selected ref and checkout, the per-ref
/// places, the staging flag and state, the open thread, the open
/// repository home and its people list, the notifications center, the
/// guild registry, the open guild board with its members drawer,
/// reported row, joined guilds, and modals, the search surfaces, the
/// status bar's handle and fetch time, the counts, the fold, the
/// clock, and the live child programs.
type Model = {
  Selected: Ref
  CheckoutId: string option
  Places: Map<Ref, HistoryColumn.Place>
  StagingOpen: bool
  Staging: Staging.Model
  ThreadId: string option
  Thread: ThreadChild option
  Repository: RepositoryChild option
  RepositoryListOpen: bool
  Notifications: NotificationsChild option
  GuildRegistry: GuildRegistryChild option
  Guild: GuildChild option
  GuildMembersOpen: bool
  /// The guild row the open board child reported: the staging
  /// composer's picker rows and the paused fact the aim reads.
  GuildRow: Guild option
  JoinedGuilds: JoinedGuild list
  GuildFormOpen: GuildFormDialog.FormMode option
  GuildReportOpen: string option
  SearchPalette: SearchPaletteChild option
  Search: SearchChild option
  SearchTerm: string option
  Remotes: RemotesChild option
  /// The open chat, or none. Never set while a checkout stands.
  ChatTarget: ChatTarget option
  RemoteCount: int
  /// The share slice's first emission is the standing target, never a
  /// share: the flag tells it apart.
  RemoteSharedSeen: bool
  /// Whether the signed-in account has remotes on.
  RemotesOn: bool
  PrefsFrom: RemotesFrom option
  PrefsPull: bool
  Notice: string option
  ShareOpen: Commit option
  ReportOpen: Commit option
  Handle: string
  FetchedAt: DateTimeOffset option
  SavedCount: int
  UnreadCount: int
  Folded: bool
  Now: DateTimeOffset
  Pasteis: bool
  History: HistoryChild option
  Inspector: InspectorChild option
  LiveHistory: int
  LiveInspector: int
  LiveThread: int
  LiveRepository: int
  LiveNotifications: int
  LiveGuildRegistry: int
  LiveGuild: int
  LiveSearchPalette: int
  LiveSearch: int
  LiveRemotes: int
}

/// The host's messages: ref and checkout selections, the reply
/// request that checks out with the composer focused, the quote
/// target the staging strip clears, the staging flag and its draft,
/// post, schedule, and queue messages, the open thread and its back
/// request, the repository home and its people-list report, the
/// notifications, guild, and search surfaces, the guild board's
/// report, members drawer, joined-guild tracking, form/report modals,
/// and stage request, the fold, the clock and session, the history
/// place report, and the host's open, external, and quote requests.
[<NoComparison>]
type Msg =
  | RefSelected of ref: Ref
  | CheckoutSet of commitId: string option
  | ReplyRequested of commitId: string
  | QuoteCleared
  | OpenThread of commitId: string
  | ThreadClosed
  | StagingToggled
  | ComposeRequested
  | DraftChanged of text: string
  | StagingPosted of commit: Commit
  | StagingScheduled of entry: ScheduledCommit
  | QueueRequested
  | QueueFetched of Result<ScheduledPage, AppError>
  | WidthChanged of width: float
  | ClockTicked of moment: DateTimeOffset
  | SessionChanged of state: SessionState
  | HistoryReported of ref: Ref * report: HistoryColumn.Report
  | OpenAuthor of handle: string
  | OpenExternal of url: string
  | Quote of Commit
  | HistoryStopped
  | InspectorStopped
  | ThreadStopped
  | RepositoryStopped
  | RepositoryListChanged of open': bool
  | NotificationsReady of view: Control * handle: IDisposable
  | NotificationsStopped
  | GuildRegistryReady of view: Control * handle: IDisposable
  | GuildRegistryStopped
  | GuildReady of
    handle: string *
    view: GuildHome.View *
    refresh: (unit -> unit) *
    setJoined: (JoinedGuild list -> unit) *
    lifetime: IDisposable
  | GuildStopped
  | GuildReported of report: GuildHome.Report
  | GuildMembersChanged of open': bool
  | JoinedGuildsRequested
  | JoinedGuildsFetched of Result<JoinedGuild list, AppError>
  | GuildMissedCleared of handle: string
  | GuildFormOpened of mode: GuildFormDialog.FormMode
  | GuildFormClosed
  | GuildFormSaved of guild: Guild
  | GuildFormPending of message: string
  | GuildReportOpened of handle: string
  | GuildReportClosed
  | StageToGuild of handle: string
  | RemotesReady of mount: RemotesMount.Mount * handle: IDisposable
  | RemotesStopped
  | ChatSelected of target: ChatTarget option
  | RemoteCountChanged of count: int
  | RemoteShared of target: ChatTarget option
  | EnableRequested
  | EnableSettled of result: Result<unit, AppError>
  | PrefsFromWanted of from: RemotesFrom
  | PrefsPullWanted
  | PrefsSettled of result: Result<unit, AppError>
  | SearchPaletteToggled
  | EscapeRequested
  | SearchPaletteClosed
  | SearchPaletteReady of view: Control * handle: IDisposable
  | SearchPaletteStopped
  | SearchCommitted of term: string
  | SearchClosed
  | SearchReady of term: string * view: Control * handle: IDisposable
  | SearchStopped
  | DialogRequested of RowActions.Dialog
  | ShareClosed
  | ReportClosed
  | HistoryReady of
    ref: Ref *
    restore: HistoryColumn.Place option *
    view: Control *
    handle: IDisposable *
    refresh: (unit -> unit)
  | InspectorReady of commitId: string * view: Control * handle: IDisposable
  | ThreadReady of
    commitId: string *
    view: ThreadMode.View *
    handle: IDisposable
  | RepositoryReady of
    kind: RepositoryHome.RepoKind *
    handle: string *
    view: RepositoryHome.View *
    lifetime: IDisposable

/// What the host needs from its integrator: the protocol workers, the
/// dispatcher that starts child programs, the session store, the image
/// cache, the attachment sources the composer stages into, the chat
/// drafts, the voice audio, the browser, the clock and zone, the
/// last-visit store, the outbound sinks, the layout switch, and the
/// stored state the host starts from.
type Props<'env
  when 'env :> IProvideClock
  and 'env :> IProvideNonceSource
  and 'env :> IProvideSigner
  and 'env :> IProvideHttp
  and 'env :> IProvideDispatcher
  and 'env :> IProvideSession
  and 'env :> IProvideImageCache
  and 'env :> IProvideAttachmentSources
  and 'env :> IProvideLastVisit
  and 'env :> IProvideProfiles
  and 'env :> IProvideRecentSearches
  and 'env :> IProvideRemotes
  and 'env :> IProvideNatives
  and 'env :> IProvideSettings
  and 'env :> IProvideBrowser
  and 'env :> IProvideTranslations
  and 'env :> IProvideUiClock
  and 'env :> IProvideUserSettings
  and 'env :> IProvideLogging> = {
  Env: 'env
  Initial: WorkbenchState
  Images: ImageCacheService
  Now: IObservable<DateTimeOffset>
  Zone: Zone
  OnOpenAuthor: string -> unit
  OnOpenExternal: string -> unit
  OnStateChanged: WorkbenchState -> unit
  OnUseDefaultLayout: unit -> unit
}

/// One child program handle the mount wrapper tracks. The wrapper
/// marks it when it ends, so a test can prove every seen handle is
/// disposed. Raw holds the wrapped handle until the first dispose
/// releases it, so a disposed handle keeps no program alive.
[<Sealed>]
type internal TrackedHandle =
  member Raw: IDisposable with get, set
  member Disposed: bool
  interface IDisposable

/// One mounted host: the child handles it has seen, the live counts,
/// and the send path the tests use to drive the host.
[<Sealed>]
type internal MountedHost =
  member Send: msg: Msg -> unit
  member Created: TrackedHandle list
  member LiveHistory: int
  member LiveInspector: int
  member LiveThread: int
  member LiveRepository: int
  member LiveNotifications: int
  member LiveGuildRegistry: int
  member LiveGuild: int
  member LiveSearchPalette: int
  member LiveSearch: int
  member LiveRemotes: int
  member HostDisposed: bool
  interface IDisposable

/// The host's first state, its first history program, its first
/// inspector program when the stored checkout holds an id, and its
/// first scheduled queue read.
val init: props: Props<'env> -> Model * Cmd<Msg>

/// The host's one update function.
val update: props: Props<'env> * msg: Msg * model: Model -> Model * Cmd<Msg>

/// The host's inlets: the clock and the session store.
val subscribe: props: Props<'env> -> model: Model -> Sub<Msg>

/// The three-region layout, the staging strip and its open area, and
/// the status bar. The inspector is a 380 px right region while the
/// host is wide, and a sheet over the history when `Folded` holds.
/// An open thread replaces the history center and adds its PARENTS
/// chain above the inspector checkout. A selected repository ref
/// replaces the history center with its home; an open people list
/// takes the inspector's place. The notifications ref fills the
/// center with its rows; the guilds ref fills it with the registry,
/// and a guild ref with the board's log. The search palette and
/// center are workbench overlays over the selected ref.
val view:
  props: Props<'env> ->
  model: IObservable<Model> ->
  dispatch: Dispatch<Msg> ->
    Control

/// The host program. The integrator starts it with `Programs.runPage`
/// and keeps the returned handle.
val program: props: Props<'env> -> Program<unit, Model, Msg, Control>

/// Starts the host and returns the one handle the integrator disposes.
/// Disposing it ends the host program and every live child program it
/// recorded, exactly once.
val mount: dispatcher: IDispatcher * props: Props<'env> -> Control * IDisposable
