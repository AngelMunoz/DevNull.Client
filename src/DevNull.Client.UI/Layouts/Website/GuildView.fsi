module DevNull.Client.Layout.Website.GuildView

open System
open Avalonia.Controls
open Navs
open DevNull.Client.AttachmentSources
open DevNull.Client.Core.Capabilities
open DevNull.Client.Core.Http
open DevNull.Client.Env
open DevNull.Client.ImageCache
open DevNull.Client.Profiles
open DevNull.Client.Stores
open DevNull.Client.UiClock
open DevNull.Client.UserSettingsStore

/// How a guild board reads the sidebar's read watermark on entry,
/// clears the guild's missed-commits count locally once marked read,
/// and refreshes the sidebar's joined-guilds list after join, leave,
/// mute, or unmute.
[<Struct>]
type JoinedGuildHooks = {
  ReadFrom: string -> DateTimeOffset option
  ClearMissed: string -> unit
  Refresh: unit -> unit
}

/// One guild's board, the site's own guild page: the identity header
/// (icon, name, Join/Leave, Mute/Unmute, Report guild when the viewer
/// does not moderate, `Claim guild` while the guild is paused, `Edit
/// guild` when `CanModerate` is true, clickable member count opening
/// the virtualized Members dialog, description, posting hint), the
/// composer aimed at the guild while it is not paused, and the
/// bulletin board beneath — the pinned commit leading with its marker,
/// moderator Pin/Unpin actions on top-level commits when `CanModerate`
/// is true, matching replies beside root commits, a reply carrying its
/// reply context and a `View full thread` action that opens the thread
/// it answers, the rows newest first in a virtualized feed, and the
/// load-more footer while the board holds another numbered page. The
/// claim and edit forms stand over the board as their own dialog; a
/// saved form reloads the board, a waiting-for-review answer stands as
/// a notice line in the header. The 404 of a flag-off server or an
/// unknown handle stands as one line; any other failure offers its
/// retry. The cards' guild chips open boards in the app.
type Props<'env
  when 'env :> IProvideClock
  and 'env :> IProvideNonceSource
  and 'env :> IProvideSigner
  and 'env :> IProvideHttp
  and 'env :> IProvideDispatcher
  and 'env :> IProvideSession
  and 'env :> IProvideUiClock
  and 'env :> IProvideImageCache
  and 'env :> IProvideAttachmentSources
  and 'env :> IProvideProfiles
  and 'env :> IProvideUserSettings
  and 'env :> IProvideBrowser
  and 'env :> IProvideLogging> = {
  Env: 'env
  Session: SignedInSession
  Handle: string
  Nav: INavigable
  JoinedGuilds: JoinedGuildHooks
}

/// The guild board page. Replace-only: a host builds one and never
/// re-shows it, and the first detach ends the program.
type Page<'env
  when 'env :> IProvideClock
  and 'env :> IProvideNonceSource
  and 'env :> IProvideSigner
  and 'env :> IProvideHttp
  and 'env :> IProvideDispatcher
  and 'env :> IProvideSession
  and 'env :> IProvideUiClock
  and 'env :> IProvideImageCache
  and 'env :> IProvideAttachmentSources
  and 'env :> IProvideProfiles
  and 'env :> IProvideUserSettings
  and 'env :> IProvideBrowser
  and 'env :> IProvideLogging> =
  new: props: Props<'env> -> Page<'env>
  inherit UserControl
