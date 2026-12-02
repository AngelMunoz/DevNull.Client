module DevNull.Client.Components.GuildReportDialog

open Avalonia.Controls
open DevNull.Client.Core.Capabilities
open DevNull.Client.Core.Http
open DevNull.Client.Env
open DevNull.Client.Stores

/// Everything the guild report dialog reads: the env that signs and
/// sends, the signed account it sends as, the handle of the guild
/// being reported, and its own close edge.
type Props<'env
  when 'env :> IProvideClock
  and 'env :> IProvideNonceSource
  and 'env :> IProvideSigner
  and 'env :> IProvideHttp
  and 'env :> IProvideDispatcher> = {
  Env: 'env
  Session: SignedInSession
  Handle: string
  Close: unit -> unit
}

/// One guild report dialog: details input with a live character
/// counter, inline validation and server errors, signed submission,
/// and a confirmation state with a close action. Built on open, torn
/// down on detach.
type Page<'env
  when 'env :> IProvideClock
  and 'env :> IProvideNonceSource
  and 'env :> IProvideSigner
  and 'env :> IProvideHttp
  and 'env :> IProvideDispatcher> =
  new: props: Props<'env> -> Page<'env>
  inherit UserControl
