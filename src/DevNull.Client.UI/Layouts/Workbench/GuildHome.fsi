module DevNull.Client.Workbench.GuildHome

open System
open Avalonia.Controls
open MVUish.Avalonia
open DevNull.Client.Core.ApiTypes
open DevNull.Client.Core.Capabilities
open DevNull.Client.Core.Http
open DevNull.Client.Env
open DevNull.Client.Errors
open DevNull.Client.GuildBoard
open DevNull.Client.ImageCache
open DevNull.Client.Profiles
open DevNull.Client.Stores
open DevNull.Client.TranslationCache
open DevNull.Client.UserSettingsStore

/// What the board reports to its host: the guild row the board read
/// answered, and the last fetch time.
[<Struct>]
type Report = {
  Guild: Guild option
  FetchedAt: DateTimeOffset option
}

/// The board home's two regions: the center board feed and the members
/// drawer the host mounts in the inspector region.
[<Struct>]
type View = { Center: Control; Members: Control }

/// The members drawer's state: visibility, loaded rows in display order,
/// moderator id, pagination metadata, load state, failure text, and
/// in-flight follow toggles by handle.
type MembersState = {
  Open: bool
  Items: User list
  ModeratorId: string option
  CurrentPage: int
  LastPage: int
  Total: int
  Loading: bool
  Error: string option
  FollowBusy: Set<string>
}

/// The board home's state: the shared board window, the clock, the
/// last fetch, read watermark tracking, membership/mute/pin write
/// flags, the members drawer, and the card action state.
type Model = {
  Board: BoardState
  Now: DateTimeOffset
  FetchedAt: DateTimeOffset option
  ReadFrom: DateTimeOffset option
  MarkedRead: bool
  MembershipBusy: bool
  MuteBusy: bool
  PinBusy: string option
  ActionError: string option
  Members: MembersState
  Busy: string option
  Error: AppError option
  PollChoices: Map<string, string>
  Pasteis: bool
}

/// The board home's messages: board pages, read tracking, membership
/// and mute toggles, moderator board pins, members drawer pagination
/// and follow toggles, modal/thread intents, clock ticks, refresh
/// requests, and card actions.
type Msg =
  | BoardLoad
  | BoardMore
  | BoardArrived of
    page: int *
    Result<DevNull.Client.Core.ApiTypes.GuildBoard, AppError>
  | MarkReadDone of Result<unit, AppError>
  | JoinToggled
  | JoinDone of joining: bool * Result<unit, AppError>
  | MuteToggled
  | MuteDone of muting: bool * Result<unit, AppError>
  | MembersOpened
  | MembersClosed
  | MembersMore
  | MembersArrived of page: int * Result<GuildMembersPage, AppError>
  | MemberFollowToggled of User
  | MemberFollowDone of
    handle: string *
    following: bool *
    Result<unit, AppError>
  | MemberRepositoryOpened of handle: string
  | BoardPinToggled of commit: Commit * pinning: bool
  | BoardPinDone of commit: Commit * pinning: bool * Result<unit, AppError>
  | EditRequested
  | ClaimRequested
  | ReportGuildRequested
  | ThreadOpened of Commit
  | ClockTicked of moment: DateTimeOffset
  | RefreshRequested
  | Opened of Commit
  | QuoteRequested of Commit
  | ReplyRequested of Commit
  | StarToggled of Commit
  | StarDone of Result<Commit, AppError>
  | PastelGiven of Commit
  | PastelDone of Result<PastelResult, AppError>
  | PollChoiceChanged of Commit * PollOption * chosen: bool
  | PollVoteRequested of Commit
  | PollVotedDone of Result<Commit, AppError>
  | CommitUpdated of Commit
  | CommitDeleted of string

/// What one board home needs from its host: the protocol workers, the
/// signed session, the guild's handle, the signed key file and viewer,
/// the pastéis flag, the image cache, the joined-guild hooks, the clock
/// ticks, the named refresh requests, the time zone, and the host's
/// open, thread, repository, members drawer, edit/claim/report modal,
/// reply, quote, stage, external, report, and dialog sinks.
type Props<'env
  when 'env :> IProvideClock
  and 'env :> IProvideNonceSource
  and 'env :> IProvideSigner
  and 'env :> IProvideHttp
  and 'env :> IProvideDispatcher
  and 'env :> IProvideProfiles
  and 'env :> IProvideTranslations
  and 'env :> IProvideUserSettings
  and 'env :> IProvideLogging> = {
  Env: 'env
  Session: SignedInSession option
  Handle: string
  KeyFile: string
  ViewerId: string
  Pasteis: bool
  Images: ImageCacheService
  Flyout: DevNull.Client.Components.UserFlyout.Source voption
  JoinedGuilds: JoinedGuildHooks
  Now: IObservable<DateTimeOffset>
  /// One request to read the first page again, such as after a post.
  Refresh: IObservable<unit>
  Zone: DevNull.Client.Formatting.Zone
  OnOpenExternal: string -> unit
  OnOpened: Commit -> unit
  OnOpenThread: Commit -> unit
  OnOpenRepository: string -> unit
  OnMembersChanged: bool -> unit
  OnEdit: Guild -> unit
  OnClaim: string -> unit
  OnReportGuild: string -> unit
  OnReply: Commit -> unit
  OnQuote: Commit -> unit
  /// The stage button's sink: open the staging composer aimed at this
  /// board.
  OnStage: string -> unit
  OnReport: Report -> unit
  OnDialog: RowActions.Dialog -> unit
}

/// The home's first state and its first board page.
val init: props: Props<'env> -> Model * Cmd<Msg>

/// The home's one update function.
val update: props: Props<'env> * msg: Msg * model: Model -> Model * Cmd<Msg>

/// The home's inlets: the host's clock ticks and its named refresh
/// requests.
val subscribe: props: Props<'env> -> model: Model -> Sub<Msg>

/// The home's center board and its right-hand members drawer.
val view:
  props: Props<'env> ->
  model: IObservable<Model> ->
  dispatch: Dispatch<Msg> ->
    View

/// The home's program. The host starts it with `Programs.runPage` and
/// keeps the returned handle.
val program: props: Props<'env> -> Program<unit, Model, Msg, View>
