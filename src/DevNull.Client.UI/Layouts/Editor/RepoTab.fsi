module DevNull.Client.Editor.RepoTab

open System
open DevNull.Client.Editor
open Avalonia.Controls
open Avalonia.Threading
open DevNull.Client.AttachmentSources
open DevNull.Client.Core.ApiTypes
open DevNull.Client.Env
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

/// Whether the tab shows a person's repository or an organization's profile.
type RepoKind =
  | UserRepo
  | OrgRepo

/// Which feed an organization tab shows below its header.
type OrgFeed =
  | Commits
  | Mentions

/// Which list a profile's count opens.
type FollowedList =
  | Followers
  | Following
  | Admins

/// One follower, following, or admin list inside the tab.
type ListState = {
  Kind: FollowedList option
  Items: User list
  Cursor: string option
  Loading: bool
  Error: AppError option
}

/// The repository tab's state: the profile or organization, its commits
/// and mentions, the open list, the follow call, and the clock.
type Model = {
  Loading: bool
  Error: AppError option
  Details: ProfileDetails option
  OrgDetails: OrganizationProfile option
  Commits: CommitNode list
  CommitsCursor: string option
  CommitsLoading: bool
  CommitsError: AppError option
  Mentions: CommitNode list
  MentionsCursor: string option
  MentionsLoading: bool
  MentionsError: AppError option
  MentionsLoaded: bool
  OrgFeed: OrgFeed
  List: ListState
  FollowBusy: bool
  Cards: EditorCards.State
  Now: DateTimeOffset
}

/// The messages of one repository tab.
type Msg =
  | ProfileFetched of Result<ProfileDetails, AppError>
  | OrgFetched of Result<OrganizationProfile, AppError>
  | CommitsFetched of Result<Page<CommitNode>, AppError>
  | CommitsAppended of Result<Page<CommitNode>, AppError>
  | MentionsFetched of Result<Page<CommitNode>, AppError>
  | MentionsAppended of Result<Page<CommitNode>, AppError>
  | OrgFeedSelected of OrgFeed
  | MoreCommits
  | FollowToggled
  | FollowDone of ProfileDetails * Result<unit, AppError>
  | OrgFollowDone of OrganizationProfile * Result<unit, AppError>
  | ListToggled of FollowedList
  | ListFetched of FollowedList * Result<Page<User>, AppError>
  | ListAppended of FollowedList * Result<Page<User>, AppError>
  | MoreListRequested
  | CardMsg of EditorCards.Msg
  | ClockTicked of moment: DateTimeOffset

/// What one repository tab needs from its host: the signed workers,
/// the signed-in session, the handle, whether it is a user or
/// organization, the zone, the shared clock, and the intents the tab
/// reports.
type Props<'env
  when 'env :> IProvideClock
  and 'env :> IProvideNonceSource
  and 'env :> IProvideSigner
  and 'env :> IProvideHttp
  and 'env :> IProvideUiClock
  and 'env :> IProvideImageCache
  and 'env :> IProvideProfiles
  and 'env :> IProvideDispatcher
  and 'env :> IProvideRemotes
  and 'env :> IProvideTranslations
  and 'env :> IProvideUserSettings
  and 'env :> IProvideAttachmentSources
  and 'env :> IProvideBrowser> = {
  Env: 'env
  Session: SignedInSession
  Handle: string
  Kind: RepoKind
  Zone: Zone
  Now: unit -> DateTimeOffset
  OnOpenCommit: Commit -> unit
  OnReply: Commit -> unit
  OnQuote: Commit -> unit
  OnOpenRepo: string -> unit
  /// An organization handle on a card opens that organization's tab.
  OnOpenOrg: string -> unit
  OnOpenGuild: string -> unit
  /// A share sends its recipient here: the frame opens the chat as a
  /// remote tab. The profile surface never shares, so the frame passes
  /// a sink it never calls. Runs on the UI thread.
  OnShared: User -> unit
}

/// The fresh state: the profile and the first commit page are on
/// their way.
val initial: Model

/// Starts the profile and first commit page reads.
val init: props: Props<'env> -> Model * Cmd<Msg>

/// Applies one message.
val update: props: Props<'env> * msg: Msg * model: Model -> Model * Cmd<Msg>

/// The tab's inlets from outside: the shared clock.
val subscribe: props: Props<'env> * model: Model -> Sub<Msg>

/// The tab's view: the identity header, the shields or organization
/// controls, the lists, the pinned README, the contributions, and the
/// history rows.
val view:
  props: Props<'env> * model: IObservable<Model> * dispatch: Dispatch<Msg> ->
    Control

/// The tab's program, with its update loop bound to the caller's
/// dispatcher.
val program: props: Props<'env> -> Program<unit, Model, Msg, Control>

/// One repository tab program, with its own lifecycle counter.
module Live =

  /// The programs mounted now, across the process.
  val current: unit -> int

  /// The process-wide stream of that count.
  val observe: IObservable<int>

/// Mounts one repository tab. The returned handle disposes the
/// program once; the layout calls it when the tab's host unmounts.
val mount: dispatcher: IDispatcher * props: Props<'env> -> Control * IDisposable
