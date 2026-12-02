namespace DevNull.Client.Editor

open DevNull.Client
open DevNull.Client.Core.ApiTypes
open DevNull.Client.RemotesState

/// The identity of one editor tab: the pinned history tab, or one
/// ordinary tab. The representation stays hidden; the factories are
/// the only way to build one.
type TabId

module TabId =

  /// The pinned history tab's identity.
  val history: TabId

  /// The saved list tab's identity.
  val saved: TabId

  /// The scheduled queue list tab's identity.
  val queue: TabId

  /// The guild directory tab's identity.
  val guilds: TabId

  /// The identity of one guild board tab: its handle.
  val guild: handle: string -> TabId

  /// The identity of one ordinary tab, from its stable key.
  val ordinary: key: string -> TabId

  /// The identity of one thread tab: the checked-out commit's id.
  val thread: commitId: string -> TabId

  /// The identity of one repository tab: its handle.
  val repo: handle: string -> TabId

  /// The identity of one organization tab: its handle.
  val org: handle: string -> TabId

  /// The identity of one term's search results tab.
  val search: term: string -> TabId

  /// The identity of one remote chat tab, from its store key under
  /// the remote prefix.
  val remote: target: ChatTarget -> TabId

  /// The key this identity carries.
  val key: id: TabId -> string

  /// Whether this is the pinned history tab's identity.
  val isHistory: id: TabId -> bool

  /// Whether this is the saved list tab's identity.
  val isSaved: id: TabId -> bool

  /// Whether this is the scheduled queue list tab's identity.
  val isQueue: id: TabId -> bool

  /// Whether this is one of the two list tabs.
  val isList: id: TabId -> bool

  /// Whether this is the guild directory tab's identity.
  val isGuilds: id: TabId -> bool

  /// Whether this is a guild board tab's identity.
  val isGuild: id: TabId -> bool

  /// The handle of a guild board tab, when it is one.
  val guildHandle: id: TabId -> string option

  /// Whether this is a repository tab's identity.
  val isRepo: id: TabId -> bool

  /// Whether this is an organization tab's identity.
  val isOrg: id: TabId -> bool

  /// The handle of an organization tab, when it is one.
  val orgHandle: id: TabId -> string option

  /// Whether this is a search results tab's identity.
  val isSearch: id: TabId -> bool

  /// Whether this is a remote chat tab's identity.
  val isRemote: id: TabId -> bool

/// The title one ref carries in the strip and the explorer.
module LogLabel =

  /// The readable name of one ref.
  val ofKind: log: LogKind -> string

/// One tab in the strip: its identity, title, pin state, and dirty
/// count. The representation stays hidden; the factories are the only
/// way to build one.
type EditorTab

module EditorTab =

  /// The one pinned tab: the selected ref's history. Cannot close.
  val pinned: log: LogKind -> EditorTab

  /// One ordinary tab over its identity and title.
  val ordinary: id: TabId * title: string -> EditorTab

  /// One thread tab at its first read: the replies count is the one
  /// the card showed, and the tab starts seen.
  val thread: id: TabId * title: string * repliesCount: int -> EditorTab

  /// One repository tab: ordinary and titled from its handle.
  val repo: id: TabId * handle: string -> EditorTab

  /// One organization tab: ordinary and titled from its handle.
  val org: id: TabId * handle: string -> EditorTab

  /// The guild directory tab: ordinary and titled GUILDS.
  val guilds: EditorTab

  /// One guild board tab: ordinary and titled from its handle.
  val guild: id: TabId * handle: string -> EditorTab

  /// One search results tab: ordinary and titled from its term.
  val search: id: TabId * term: string -> EditorTab

  /// One remote chat tab: ordinary, with the unread count as its
  /// dirty dot.
  val remote: id: TabId * title: string -> EditorTab

  /// The tab's identity.
  val id: tab: EditorTab -> TabId

  /// The tab's title.
  val title: tab: EditorTab -> string

  /// The same tab under another title.
  val withTitle: title: string * tab: EditorTab -> EditorTab

  /// Whether the tab stays open through its close control.
  val isPinned: tab: EditorTab -> bool

  /// The replies count the thread's last read reported.
  val repliesCount: tab: EditorTab -> int

  /// The replies count the reader last saw.
  val seenReplies: tab: EditorTab -> int

  /// The same tab under another replies count; its dirty count is the
  /// unseen delta.
  val withReplies: count: int * tab: EditorTab -> EditorTab

  /// The same tab with every reply seen and no dot.
  val markSeen: tab: EditorTab -> EditorTab

  /// The dirty count the dot shows; zero draws no dot.
  val dirty: tab: EditorTab -> int

  /// The same tab under another dirty count; a negative count reads
  /// as zero.
  val withDirty: count: int * tab: EditorTab -> EditorTab

/// One ref's reading place: the feed's reading anchor and the newest
/// commit the last first page carried. The root holds one per ref.
[<Struct>]
type EditorPlace = {
  Anchor: FeedWindow.Anchor voption
  Head: string option
}

module EditorPlace =

  /// No place read yet.
  val empty: EditorPlace

  /// The same place at another reading anchor.
  val withAnchor:
    anchor: FeedWindow.Anchor voption * place: EditorPlace -> EditorPlace

  /// The same place over another head.
  val withHead: head: string option * place: EditorPlace -> EditorPlace

/// The width band the frame renders in.
type WidthBand =
  | Full
  | Folded
  | Trimmed

module WidthBand =

  /// The band at the given width: full at 1000 and up, folded from
  /// 700 to 1000, trimmed below 700.
  val ofWidth: width: float -> WidthBand

/// The editor host's state: the selected ref, the tabs in order, and
/// the active tab. The pinned history tab always stays in the list.
type EditorState

module EditorState =

  /// The state of one ref with only its pinned history tab.
  val initial: log: LogKind -> EditorState

  /// The ref whose history the pinned tab shows.
  val selectedRef: state: EditorState -> LogKind

  /// The same state on another ref; the pinned tab's title follows.
  val selectRef: log: LogKind * state: EditorState -> EditorState

  /// Every tab, pinned first.
  val tabs: state: EditorState -> EditorTab list

  /// The active tab's identity.
  val activeTab: state: EditorState -> TabId

  /// The same state on another tab, when that tab exists. A thread
  /// tab's unseen replies clear as it takes the focus, and so does a
  /// remote tab's unread; the history tab keeps its own new-commit
  /// count.
  val selectTab: id: TabId * state: EditorState -> EditorState

  /// The same state with one tab opened, or with its tab selected
  /// when it already exists.
  val openTab: tab: EditorTab * state: EditorState -> EditorState

  /// The same state under another tab list. A list without the pinned
  /// history tab gains it back at the head.
  val withTabs: tabs: EditorTab list * state: EditorState -> EditorState

  /// The same state without one ordinary tab. A pinned tab never
  /// closes; closing the active ordinary tab selects the history tab.
  val closeTab: id: TabId * state: EditorState -> EditorState

  /// The same state with one tab's dirty count set.
  val setDirty: id: TabId * count: int * state: EditorState -> EditorState

  /// The same state with one thread tab's replies count set; its dirty
  /// count follows the unseen delta.
  val setReplies: id: TabId * count: int * state: EditorState -> EditorState

  /// The same state with every reply of one thread tab seen.
  val markSeen: id: TabId * state: EditorState -> EditorState

  /// Synchronizes open background guild tabs' dirty counts from the
  /// joined guilds list; the active guild tab keeps a zero count.
  val syncGuildDirty:
    joined: JoinedGuild list * state: EditorState -> EditorState

  /// Clears the dirty count of an open guild tab matched
  /// case-insensitively by handle.
  val clearGuildDirty: handle: string * state: EditorState -> EditorState
