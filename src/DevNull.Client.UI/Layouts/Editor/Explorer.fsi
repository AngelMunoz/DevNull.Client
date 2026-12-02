module DevNull.Client.Editor.Explorer

open Avalonia.Controls
open DevNull.Client.Core.ApiTypes

/// What the explorer renders: the selected ref, the counts, the
/// joined guilds with muted handles, the viewer's handle, and the
/// host's answers.
type Props = {
  Selected: LogKind
  Saved: int
  Queue: int
  /// An optional line under the queue branch.
  QueueHint: string option
  /// How many guilds the directory holds, once a read reports it.
  GuildCount: int
  /// The signed-in viewer's joined guilds, listed under Guilds.index.
  JoinedGuilds: JoinedGuild list
  /// Lowercase guild handles currently muted by the viewer.
  MutedGuilds: Set<string>
  Viewer: string
  OnSelectRef: LogKind -> unit
  OnOpenSaved: unit -> unit
  OnOpenQueue: unit -> unit
  OnOpenGuilds: unit -> unit
  OnOpenGuild: string -> unit
  OnCreateGuild: unit -> unit
  OnOpenViewer: unit -> unit
}

/// The side bar as a file tree: the history refs indented under their
/// group header, the saved, queue, and guilds branches with virtualized
/// joined guild entries, and the signed-in user's repository row.
val view: props: Props -> Control
