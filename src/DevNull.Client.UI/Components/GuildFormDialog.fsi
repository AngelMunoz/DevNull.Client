module DevNull.Client.Components.GuildFormDialog

open Avalonia.Controls
open DevNull.Client.AttachmentSources
open DevNull.Client.Core.ApiTypes
open DevNull.Client.Core.Capabilities
open DevNull.Client.Core.Http
open DevNull.Client.Env
open DevNull.Client.ImageCache
open DevNull.Client.Stores

/// Which form the dialog stands for: a fresh guild, a paused guild
/// reclaimed by its handle, or one guild edited by its moderator.
type FormMode =
  | Create
  | Claim of handle: string
  | Edit of Guild

/// Everything the guild form reads: the env that picks and sends, the
/// signed account it sends as, the mode it opens in, and its own
/// close, saved, and pending edges.
type Props<'env
  when 'env :> IProvideClock
  and 'env :> IProvideNonceSource
  and 'env :> IProvideSigner
  and 'env :> IProvideHttp
  and 'env :> IProvideDispatcher
  and 'env :> IProvideImageCache
  and 'env :> IProvideAttachmentSources> = {
  Env: 'env
  Session: SignedInSession
  Mode: FormMode
  OnSaved: Guild -> unit
  OnPending: string -> unit
  Close: unit -> unit
}

/// One guild form: the display name with its live hashtag preview, the
/// description, the emoji or icon choice with icon removal on edit,
/// the inline refusals, and the signed send. Built on open, torn down
/// on detach.
type Page<'env
  when 'env :> IProvideClock
  and 'env :> IProvideNonceSource
  and 'env :> IProvideSigner
  and 'env :> IProvideHttp
  and 'env :> IProvideDispatcher
  and 'env :> IProvideImageCache
  and 'env :> IProvideAttachmentSources> =
  new: props: Props<'env> -> Page<'env>
  inherit UserControl
