namespace DevNull.Client.Workbench

open DevNull.Client.Core.ApiTypes

/// One workbench ref: one of the three histories, the saved and
/// scheduled lists, the notifications list, the guild directory, a
/// user's repository, an organization's profile, or a guild's board.
type Ref =
  private
  | HistoryRef of LogKind
  | SavedRef
  | ScheduledRef
  | NotificationsRef
  | RemotesRef
  | GuildsRef
  | GuildRef of handle: string
  | RepositoryRef of handle: string
  | OrganizationRef of handle: string

/// The list a history program reads: one log, or the signed user's
/// starred commits, which are the app's saved list.
type HistorySource =
  | LogSource of LogKind
  | SavedSource

/// One checked-out commit: its id always, the page once the inspector
/// has read it.
type Checkout = private {
  CommitId: string
  Page: CommitPage option
}

/// The part of the workbench that outlives a restart: the selected
/// ref and the checked-out commit id, when one is held.
[<Struct>]
type WorkbenchState = private {
  Ref: Ref
  CheckoutId: string option
}

module Ref =

  /// The name a reader sees: a log's title, a list's title, or the
  /// repository or organization handle with its `@`.
  val label: ref: Ref -> string

  /// The stored token of one ref, the one `WorkbenchSettings.store`
  /// writes.
  val stored: ref: Ref -> string

  /// The log behind a history ref, when the ref is one.
  val log: ref: Ref -> LogKind option

  /// The center list behind a ref, when the ref has one.
  val source: ref: Ref -> HistorySource option

  /// The handle behind a repository ref, when the ref is one.
  val repository: ref: Ref -> string option

  /// The handle behind an organization ref, when the ref is one.
  val organization: ref: Ref -> string option

  /// True for the notifications ref.
  val notifications: ref: Ref -> bool

  /// True for the remotes ref.
  val remotes: ref: Ref -> bool

  /// True for the guild directory ref.
  val guilds: ref: Ref -> bool

  /// The handle behind a guild ref, when the ref is one.
  val guild: ref: Ref -> string option

module Checkout =

  /// The checked-out commit's id.
  val commitId: checkout: Checkout -> string

  /// The commit page once the inspector has read it, or none.
  val page: checkout: Checkout -> CommitPage option

module WorkbenchState =

  /// The selected ref.
  val refOf: state: WorkbenchState -> Ref

  /// The checked-out commit id, or none.
  val checkoutId: state: WorkbenchState -> string option

module internal Build =

  val history: log: LogKind -> Ref

  val saved: Ref

  val scheduled: Ref

  val notifications: Ref

  val remotes: Ref

  val guilds: Ref

  val guild: handle: string -> Ref

  val repository: handle: string -> Ref

  val organization: handle: string -> Ref

  val state: ref: Ref * checkoutId: string option -> WorkbenchState

  val checkout: commitId: string * page: CommitPage option -> Checkout
