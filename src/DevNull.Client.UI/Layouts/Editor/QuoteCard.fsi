module DevNull.Client.Editor.QuoteCard

open System
open Avalonia.Controls
open Avalonia.Threading
open DevNull.Client.AttachmentSources
open DevNull.Client.Core.ApiTypes
open DevNull.Client.Core.Capabilities
open DevNull.Client.Core.Http
open DevNull.Client.Env
open DevNull.Client.Formatting
open DevNull.Client.ImageCache
open DevNull.Client.Profiles
open DevNull.Client.Remotes
open DevNull.Client.Stores
open DevNull.Client.TranslationCache
open DevNull.Client.UiClock
open DevNull.Client.UserSettingsStore

/// The quoted commit preview under the terminal's composer. It carries
/// the same card actions as the other editor surfaces and owns their
/// local state while the terminal stands.
type Props<'env
  when 'env :> IProvideClock
  and 'env :> IProvideNonceSource
  and 'env :> IProvideSigner
  and 'env :> IProvideHttp
  and 'env :> IProvideUiClock
  and 'env :> IProvideImageCache
  and 'env :> IProvideDispatcher
  and 'env :> IProvideRemotes
  and 'env :> IProvideProfiles
  and 'env :> IProvideTranslations
  and 'env :> IProvideUserSettings
  and 'env :> IProvideAttachmentSources
  and 'env :> IProvideBrowser> = {
  Env: 'env
  Session: SignedInSession
  Zone: Zone
  Commit: Commit
  Now: unit -> DateTimeOffset
  OnOpenThread: Commit -> unit
  OnReply: Commit -> unit
  OnQuote: Commit -> unit
  OnOpenRepo: string -> unit
  OnOpenOrg: string -> unit
  OnOpenGuild: string -> unit
  /// A share sends its recipient here: the frame opens the chat as a
  /// remote tab. Runs on the UI thread.
  OnShared: User -> unit
}

/// Starts the quote preview. The caller disposes the handle when the
/// terminal replaces it.
val mount: dispatcher: IDispatcher * props: Props<'env> -> Control * IDisposable
