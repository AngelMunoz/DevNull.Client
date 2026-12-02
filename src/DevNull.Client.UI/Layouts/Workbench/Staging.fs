module DevNull.Client.Workbench.Staging

open System
open Avalonia
open Avalonia.Controls
open Avalonia.Controls.Primitives
open Avalonia.Layout
open Avalonia.Media
open NXUI.Extensions
open FSharp.Control.Reactive
open DevNull.Client
open DevNull.Client.AttachmentSources
open DevNull.Client.Components
open DevNull.Client.Core.ApiTypes
open DevNull.Client.Core.Capabilities
open DevNull.Client.Core.Http
open DevNull.Client.Env
open DevNull.Client.Errors
open DevNull.Client.ImageCache
open DevNull.Client.Stores
open DevNull.Client.Theme

[<Struct>]
type Queue = {
  Items: ScheduledCommit list
  Total: int
  Loading: bool
  Error: AppError option
}

[<Struct>]
type Model = {
  Aim: string option
  Draft: string
  Quote: Commit option
  Queue: Queue
}

[<Struct>]
type View = {
  Open: bool
  Aim: string option
  Rows: Guild list
  Draft: string
  Quote: Commit option
  Queue: Queue
}

type Props<'env
  when 'env :> IProvideClock
  and 'env :> IProvideNonceSource
  and 'env :> IProvideSigner
  and 'env :> IProvideHttp
  and 'env :> IProvideDispatcher
  and 'env :> IProvideSession
  and 'env :> IProvideImageCache
  and 'env :> IProvideAttachmentSources
  and 'env :> IProvideLogging> = {
  Env: 'env
  Session: SignedInSession option
  Flyout: DevNull.Client.Components.UserFlyout.Source voption
  OnOpenExternal: (string -> unit) voption
  OnToggle: unit -> unit
  OnDraftChanged: string -> unit
  OnPosted: Commit -> unit
  OnScheduled: ScheduledCommit -> unit
  OnClearQuote: unit -> unit
}

let initial: Model = {
  Aim = None
  Draft = ""
  Quote = None
  Queue = {
    Items = []
    Total = 0
    Loading = false
    Error = None
  }
}

let inline draftLabel(draft: string) =
  if String.IsNullOrWhiteSpace draft then
    "no draft"
  else
    "1 draft"

let inline scheduledLabel(total: int) =
  if total = 1 then "1 scheduled" else $"{total} scheduled"

let stripText(current: View) =
  let queue =
    match current.Queue.Error with
    | Some _ -> "queue unavailable"
    | None -> scheduledLabel current.Queue.Total

  let aim =
    current.Aim
    |> Option.map(fun handle -> " → #" + handle)
    |> Option.defaultValue ""

  $"STAGING{aim}: {draftLabel current.Draft} · {queue}"

let queueMoment(entry: ScheduledCommit) =
  let at = entry.SubmittedAt |> Option.defaultValue entry.ScheduledAt
  at.ToLocalTime().ToString("MMM d, h:mm tt")

let queueStatus(entry: ScheduledCommit) =
  match entry.Status with
  | StillScheduled -> "Scheduled"
  | SubmittedAs _ -> "Submitted"
  | CommitDeleted -> "Deleted"

let queueNote(current: View) =
  match current.Queue.Error with
  | Some error -> "The queue could not be read: " + describe error
  | None when current.Queue.Loading && current.Queue.Items.IsEmpty ->
    "Reading the queue…"
  | None when current.Queue.Items.IsEmpty -> "The queue is empty."
  | None when List.length current.Queue.Items < current.Queue.Total ->
    $"Showing {List.length current.Queue.Items} of {current.Queue.Total} queued commits."
  | None -> ""

let queueBody(props: Props<'env>, entry: ScheduledCommit) : Control =
  match entry.Body with
  | Some text ->
    let segments =
      if entry.BodySegments.IsEmpty then
        [ TextSegment text ]
      else
        entry.BodySegments

    CommitCard.body(
      {
        Flyout = props.Flyout
        Tone = CommitCard.Accent
        Mentions = []
        OnOpenExternal = props.OnOpenExternal
        Guilds = entry.GuildMentions
      },
      text,
      segments
    )
  | None ->
    TextBlock()
      .Classes(Theme.name Theme.Muted)
      .TextWrapping(TextWrapping.Wrap)
      .Text("(the body is hidden after submission)")

let queueRow(props: Props<'env>, entry: ScheduledCommit) : Control =
  if isNull(box entry) then
    Panel()
  else
    Border()
      .Classes(Theme.name Theme.Hairline)
      .BorderThickness(Thickness(0.0, 0.0, 0.0, 1.0))
      .Padding(Thickness(0.0, 6.0, 0.0, 6.0))
      .Child(
        StackPanel()
          .Spacing(2.0)
          .Children(
            TextBlock()
              .Classes(Theme.name Theme.Mono, Theme.name Theme.Muted)
              .Text($"{queueStatus entry} · {queueMoment entry}"),
            queueBody(props, entry)
          )
      )

let queue(props: Props<'env>, model: IObservable<View>) : Control =
  let header =
    StackPanel()
      .Spacing(2.0)
      .Children(
        TextBlock().Classes(Theme.name Theme.Mono).Text("QUEUE"),
        TextBlock()
          .Name("StagingQueueNote")
          .Classes(Theme.name Theme.Muted)
          .TextWrapping(TextWrapping.Wrap)
          .Text(
            model |> Observable.map queueNote |> Observable.distinctUntilChanged
          )
      )

  (Feed.view {
    Header = ValueSome header
    Items = model |> Observable.map _.Queue.Items |> Slices.gateByRef
    KeyOf = fun entry -> entry.Id
    Row = fun entry -> queueRow(props, entry)
    Footer = ValueNone
    HasMore = Observable.single false
    ScrollTo = ValueNone
    Ride = false
    Restore = ValueNone
    OnScroll = ValueNone
    OnRide = ValueNone
    OnNeedMore = ValueNone
  })
    .MaxHeight(240.0)

let strip(props: Props<'env>, model: IObservable<View>) : Control =
  let counts =
    TextBlock()
      .Name("StagingCounts")
      .Classes(Theme.name Theme.Mono)
      .VerticalAlignment(VerticalAlignment.Center)
      .Text(
        model |> Observable.map stripText |> Observable.distinctUntilChanged
      )

  let toggle =
    Button()
      .Name("StagingToggle")
      .Classes(Theme.name Theme.GhostButton)
      .Content(
        TextBlock()
          .Text(
            model
            |> Observable.map(fun current ->
              if current.Open then "close" else "open staging ▸")
            |> Observable.distinctUntilChanged
          )
      )
      .OnClickHandler(fun _ _ -> props.OnToggle())

  let head = Grid()
  head.ColumnDefinitions <- ColumnDefinitions("*,Auto")
  head.Children(counts.Column(0), toggle.Column(1)) |> ignore

  Border().Padding(Thickness(16.0, 6.0, 16.0, 6.0)).Child(head)

let composerFor
  (props: Props<'env>, current: View, openQueue: unit -> unit)
  : Control =
  let editor: Control =
    match props.Session with
    | None ->
      TextBlock()
        .Classes(Theme.name Theme.Muted)
        .Text("Sign in to stage a commit.")
    | Some session ->
      let target =
        current.Quote
        |> Option.map(fun commit -> Composer.Quoting commit.Id)
        |> Option.defaultValue Composer.Fresh

      Composer.Page {
        Env = props.Env
        Session = session
        Target = target
        Participants = ValueNone
        Guilds =
          (match current.Aim with
           | Some _ -> ValueSome(fun () -> current.Rows)
           | None -> ValueNone)
        Guild = current.Aim |> ValueOption.ofOption
        OnCommitted = props.OnPosted
        OnScheduled = ValueSome props.OnScheduled
        OnOpenQueue = ValueSome openQueue
        Draft =
          ValueSome {
            Seed = current.Draft
            Changed = props.OnDraftChanged
          }
        OnBodyReady = ValueNone
        AvatarHost = ValueNone
      }
      :> Control

  match current.Quote with
  | Some quoted ->
    StackPanel()
      .Spacing(6.0)
      .Children(
        Composer.targetStrip(
          Composer.targetLabel("Quoting", quoted),
          ValueSome props.OnClearQuote
        ),
        editor
      )
    :> Control
  | None -> editor

let openArea(props: Props<'env>, model: IObservable<View>) : Control =
  let queueView = queue(props, model)

  let composer =
    ContentControl()
      .Name("StagingComposer")
      .HorizontalContentAlignment(HorizontalAlignment.Stretch)
      .Content(
        model
        |> Observable.distinctUntilChangedKey(fun current ->
          current.Open,
          current.Quote |> Option.map _.Id,
          current.Aim,
          current.Rows |> List.map _.Handle)
        |> Observable.map(fun current ->
          if current.Open then
            composerFor(props, current, fun () -> queueView.BringIntoView())
          else
            Panel() :> Control)
        |> _.ToBinding()
      )

  Border()
    .Name("StagingArea")
    .Classes(Theme.name Theme.Hairline)
    .BorderThickness(Thickness(0.0, 1.0, 0.0, 0.0))
    .Padding(Thickness(16.0, 10.0, 16.0, 12.0))
    .IsVisible(
      model |> Observable.map _.Open |> Observable.distinctUntilChanged
    )
    .Child(
      let parts: Control array = [| composer; queueView |]

      ScrollViewer()
        .Name("StagingAreaScroll")
        .MaxHeight(320.0)
        .HorizontalScrollBarVisibility(ScrollBarVisibility.Disabled)
        .VerticalScrollBarVisibility(ScrollBarVisibility.Auto)
        .Content(StackPanel().Spacing(10.0).Children(parts))
    )

let view (props: Props<'env>) (model: IObservable<View>) : Control =
  Border()
    .Name("StagingRegion")
    .Classes(Theme.name Theme.Hairline)
    .BorderThickness(Thickness(0.0, 1.0, 0.0, 0.0))
    .MaxHeight(360.0)
    .Child(
      let parts: Control array = [|
        strip(props, model)
        openArea(props, model)
      |]

      StackPanel().Children(parts)
    )
