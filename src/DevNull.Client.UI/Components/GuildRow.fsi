module DevNull.Client.Components.GuildRow

open System
open Avalonia.Controls
open DevNull.Client.Core.ApiTypes
open DevNull.Client.ImageCache

/// Optional membership and mute actions offered on a guild directory card.
[<Struct>]
type ActionHooks = {
  OnJoinToggle: Guild -> unit
  OnMuteToggle: Guild -> unit
  Busy: IObservable<bool>
}

/// One directory card, the site's own: the icon or its emoji as the
/// round avatar, the name, the `#handle` on the mono line, the
/// description clipped to two lines, the member count, the state chips,
/// and optional Join/Leave and Mute/Unmute actions.
[<Struct>]
type Props = {
  Guild: Guild
  Cache: ImageCacheService
  OnOpen: Guild -> unit
  Actions: ActionHooks voption
}

/// The state chips a card wears: `Joined` filled, `Muted` and `Paused`
/// muted.
val stateChips: guild: Guild -> Control array

/// One directory card.
val view: props: Props -> Control
