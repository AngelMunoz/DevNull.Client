module DevNull.Client.Workbench.GuildRegistry

open System
open Avalonia
open Avalonia.Controls
open Avalonia.Input
open Avalonia.Layout
open Avalonia.Media
open NXUI.Extensions
open FSharp.Control.Reactive
open IcedTasks
open MVUish.Avalonia
open DevNull.Client
open DevNull.Client.Components
open DevNull.Client.Components.AsyncImage
open DevNull.Client.Core.Api
open DevNull.Client.Core.ApiTypes
open DevNull.Client.Core.Capabilities
open DevNull.Client.Core.Http
open DevNull.Client.Env
open DevNull.Client.Errors
open DevNull.Client.Formatting
open DevNull.Client.GuildBoard
open DevNull.Client.Icons
open DevNull.Client.ImageCache
open DevNull.Client.Stores
open DevNull.Client.Theme

type Props<'env
  when 'env :> IProvideClock
  and 'env :> IProvideNonceSource
  and 'env :> IProvideSigner
  and 'env :> IProvideHttp
  and 'env :> IProvideDispatcher> = {
  Env: 'env
  Session: SignedInSession option
  Images: ImageCacheService
  OnOpen: string -> unit
  OnCreate: unit -> unit
  OnChanged: unit -> unit
}

// The directory's state logic, the same parking rules the site's own
// directory page rides: one read out at a time, the newest wanted ask
// parked behind it, and only the answer the surface waits for applied.
module State =

  [<Struct>]
  type Ask = { Query: string option; Page: int }

  type Model = {
    Term: string
    Rows: Guild list
    Settled: Ask voption
    Out: Ask voption
    Wanted: Ask voption
    Total: int
    LastPage: int
    Refused: bool
    Busy: Set<string>
  }

  type Msg =
    | TermTyped of term: string
    | SearchAsked
    | PrevPage
    | NextPage
    | Arrived of ask: Ask * Result<GuildsPage, AppError>
    | JoinToggled of Guild
    | JoinDone of handle: string * previous: Guild * Result<unit, AppError>
    | MuteToggled of Guild
    | MuteDone of handle: string * previous: Guild * Result<unit, AppError>
    | CreateRequested
    | Opened of handle: string

  let read
    (env: 'env, session: SignedInSession, ask: Ask)
    : Async<Ask * Result<GuildsPage, AppError>> = asyncEx {
    let! outcome =
      Guilds.list(
        env,
        {
          KeyFile = session.KeyFile
          Query = ask.Query
          Page = ask.Page
        }
      )

    return ask, outcome
  }

  let toggleJoin
    (env: 'env, session: SignedInSession, guild: Guild)
    : Async<string * Guild * Result<unit, AppError>> = asyncEx {
    let joining = not guild.IsJoined

    let request: Guilds.HandleRequest = {
      KeyFile = session.KeyFile
      Handle = guild.Handle
    }

    let! outcome =
      if joining then
        Guilds.join(env, request)
      else
        Guilds.leave(env, request)

    return guild.Handle, guild, outcome
  }

  let toggleMute
    (env: 'env, session: SignedInSession, guild: Guild)
    : Async<string * Guild * Result<unit, AppError>> = asyncEx {
    let muting = not guild.IsMuted

    let request: Guilds.HandleRequest = {
      KeyFile = session.KeyFile
      Handle = guild.Handle
    }

    let! outcome =
      if muting then
        Guilds.mute(env, request)
      else
        Guilds.unmute(env, request)

    return guild.Handle, guild, outcome
  }

  let updateRow
    (rows: Guild list, handle: string, transform: Guild -> Guild)
    : Guild list =
    rows
    |> List.map(fun guild ->
      if guild.Handle = handle then transform guild else guild)

  let fire(props: Props<'env>, model: Model, ask: Ask) : Model * Cmd<Msg> =
    match model.Out, props.Session with
    | ValueSome _, _ -> { model with Wanted = ValueSome ask }, Cmd.none
    | ValueNone, Some session ->
      {
        model with
            Out = ValueSome ask
            Wanted = ValueNone
      },
      Cmd.OfAsync.perform read (props.Env, session, ask) Arrived
    | ValueNone, None -> model, Cmd.none

  let emptyModel: Model = {
    Term = ""
    Rows = []
    Settled = ValueNone
    Out = ValueNone
    Wanted = ValueNone
    Total = 0
    LastPage = 1
    Refused = false
    Busy = Set.empty
  }

  let init(props: Props<'env>) : Model * Cmd<Msg> =
    match props.Session with
    | Some _ -> fire(props, emptyModel, { Query = None; Page = 1 })
    | None -> emptyModel, Cmd.none

  let update(props: Props<'env>, msg: Msg, model: Model) : Model * Cmd<Msg> =
    match msg with
    | TermTyped term -> { model with Term = term }, Cmd.none
    | SearchAsked ->
      let ask = {
        Query = SearchTerms.guildTerm model.Term |> ValueOption.toOption
        Page = 1
      }

      if model.Settled = ValueSome ask then
        model, Cmd.none
      else
        fire(props, model, ask)
    | PrevPage ->
      match model.Settled with
      | ValueSome settled when settled.Page > 1 ->
        fire(props, model, { settled with Page = settled.Page - 1 })
      | _ -> model, Cmd.none
    | NextPage ->
      match model.Settled with
      | ValueSome settled when settled.Page < model.LastPage ->
        fire(props, model, { settled with Page = settled.Page + 1 })
      | _ -> model, Cmd.none
    | Arrived(ask, outcome) ->
      if model.Out = ValueSome ask then
        let landed =
          match outcome with
          | Ok answered -> {
              model with
                  Rows = answered.Items
                  Settled = ValueSome ask
                  Total = answered.Total
                  LastPage = answered.LastPage
                  Refused = false
            }
          | Error(Refused(status, _, _)) when status = 404 -> {
              model with
                  Refused = true
            }
          | Error _ -> model

        let resting = { landed with Out = ValueNone }

        match resting.Wanted with
        | ValueSome wanted -> fire(props, resting, wanted)
        | ValueNone -> resting, Cmd.none
      else
        model, Cmd.none
    | JoinToggled guild ->
      match props.Session with
      | Some session when not(model.Busy.Contains guild.Handle) ->
        let joining = not guild.IsJoined

        let rows =
          updateRow(
            model.Rows,
            guild.Handle,
            fun current -> GuildBoard.applyJoined(current, joining)
          )

        {
          model with
              Rows = rows
              Busy = model.Busy.Add guild.Handle
        },
        Cmd.OfAsync.perform toggleJoin (props.Env, session, guild) JoinDone
      | _ -> model, Cmd.none
    | JoinDone(handle, previous, outcome) ->
      let nextBusy = model.Busy.Remove handle

      match outcome with
      | Ok() -> { model with Busy = nextBusy }, Cmd.ofAction props.OnChanged
      | Error _ ->
        {
          model with
              Rows = updateRow(model.Rows, handle, fun _ -> previous)
              Busy = nextBusy
        },
        Cmd.none
    | MuteToggled guild ->
      match props.Session with
      | Some session when not(model.Busy.Contains guild.Handle) ->
        let muting = not guild.IsMuted

        let rows =
          updateRow(
            model.Rows,
            guild.Handle,
            fun current -> { current with IsMuted = muting }
          )

        {
          model with
              Rows = rows
              Busy = model.Busy.Add guild.Handle
        },
        Cmd.OfAsync.perform toggleMute (props.Env, session, guild) MuteDone
      | _ -> model, Cmd.none
    | MuteDone(handle, previous, outcome) ->
      let nextBusy = model.Busy.Remove handle

      match outcome with
      | Ok() -> { model with Busy = nextBusy }, Cmd.ofAction props.OnChanged
      | Error _ ->
        {
          model with
              Rows = updateRow(model.Rows, handle, fun _ -> previous)
              Busy = nextBusy
        },
        Cmd.none
    | CreateRequested -> model, Cmd.ofAction props.OnCreate
    | Opened handle -> model, Cmd.ofAction(fun () -> props.OnOpen handle)

[<Struct>]
type RegistryRowItem = { Guild: Guild; Busy: bool }

let inline factsOf(guild: Guild) : string =
  [
    if guild.IsJoined then
      "joined"
    if guild.IsMuted then
      "muted"
    if guild.IsPaused then
      "paused"
    $"{shortCount guild.MemberCount} members"
  ]
  |> String.concat " · "

let markOf(props: Props<'env>, guild: Guild) : Control =
  match guild.IconUrl with
  | Some url ->
    Border()
      .Width(24.0)
      .Height(24.0)
      .CornerRadius(CornerRadius 6.0)
      .ClipToBounds(true)
      .Child(
        AsyncImage.view {
          Cache = props.Images
          Url = url
          DecodeWidth = 48
          DecodeHeight = ValueNone
          Stretch = Stretch.UniformToFill
          ToolTip = ValueSome guild.Name
        }
      )
  | None ->
    Border()
      .Classes(Theme.name Theme.SurfaceBack)
      .Width(24.0)
      .Height(24.0)
      .CornerRadius(CornerRadius 6.0)
      .Child(
        TextBlock()
          .FontSize(16.0)
          .VerticalAlignment(VerticalAlignment.Center)
          .HorizontalAlignment(HorizontalAlignment.Center)
          .Text(guild.Emoji)
      )

let inline monoButtonLabel(text: string) : Control =
  TextBlock().Classes(Theme.name Theme.Mono).FontSize(11.0).Text(text)

let row
  (props: Props<'env>, dispatch: Dispatch<State.Msg>, item: RegistryRowItem)
  : Control =
  if isNull(box item.Guild) then
    Panel()
  else
    let guild = item.Guild

    let infoGrid =
      Grid(ColumnDefinitions = ColumnDefinitions "28,120,*,150")
        .Children(
          markOf(props, guild).Column(0),
          TextBlock()
            .Classes(Theme.name Theme.Mono, Theme.name Theme.FgMuted)
            .FontSize(12.0)
            .Margin(Thickness(8.0, 0.0, 0.0, 0.0))
            .VerticalAlignment(VerticalAlignment.Center)
            .TextTrimming(TextTrimming.CharacterEllipsis)
            .Text("#" + guild.Handle)
            .Column(1),
          TextBlock()
            .Classes(Theme.name Theme.Subtitle)
            .FontSize(13.0)
            .Margin(Thickness(0.0, 0.0, 12.0, 0.0))
            .TextTrimming(TextTrimming.CharacterEllipsis)
            .VerticalAlignment(VerticalAlignment.Center)
            .Text(guild.Name)
            .Column(2),
          TextBlock()
            .Classes(Theme.name Theme.Mono, Theme.name Theme.FgMuted)
            .FontSize(12.0)
            .TextTrimming(TextTrimming.CharacterEllipsis)
            .VerticalAlignment(VerticalAlignment.Center)
            .Text(factsOf guild)
            .Column(3)
        )

    let openButton =
      Button()
        .Name("RegistryRow")
        .Classes(Theme.name Theme.GhostButton)
        .HorizontalAlignment(HorizontalAlignment.Stretch)
        .HorizontalContentAlignment(HorizontalAlignment.Stretch)
        .MinHeight(48.0)
        .Padding(Thickness(16.0, 12.0, 8.0, 12.0))
        .Content(infoGrid)
        .OnClickHandler(fun _ _ -> dispatch(State.Opened guild.Handle))

    let joinStyle =
      if guild.IsJoined then
        Theme.GhostButton
      else
        Theme.AccentButton

    let showMute = not guild.IsJoined || guild.IsMuted

    let actionButtons: Control array = [|
      Button()
        .Name($"RegistryJoin_{guild.Handle}")
        .Classes(Theme.name joinStyle)
        .Padding(8.0, 4.0)
        .IsEnabled(not item.Busy)
        .Content(monoButtonLabel(if guild.IsJoined then "LEAVE" else "JOIN"))
        .OnClickHandler(fun _ args ->
          args.Handled <- true
          dispatch(State.JoinToggled guild))
      if showMute then
        Button()
          .Name($"RegistryMute_{guild.Handle}")
          .Classes(Theme.name Theme.GhostButton)
          .Padding(8.0, 4.0)
          .IsEnabled(not item.Busy)
          .Content(monoButtonLabel(if guild.IsMuted then "UNMUTE" else "MUTE"))
          .OnClickHandler(fun _ args ->
            args.Handled <- true
            dispatch(State.MuteToggled guild))
    |]

    let actions =
      StackPanel()
        .Orientation(Orientation.Horizontal)
        .Spacing(6.0)
        .VerticalAlignment(VerticalAlignment.Center)
        .Margin(Thickness(8.0, 0.0, 16.0, 0.0))
        .Children(actionButtons)

    let outer =
      Grid(ColumnDefinitions = ColumnDefinitions "*,Auto")
        .Children(openButton.Column(0), actions.Column(1))

    Border()
      .Classes(Theme.name Theme.Hairline)
      .BorderThickness(Thickness(0.0, 0.0, 0.0, 1.0))
      .Child(outer)

let headText(current: State.Model) : string =
  let page =
    current.Settled |> ValueOption.map _.Page |> ValueOption.defaultValue 1

  let total =
    if current.Total = 1 then
      "1 guild"
    else
      $"{current.Total} guilds"

  let reading = if current.Out.IsSome then " · reading…" else ""

  $"GUILD REGISTRY · {total} · page {page}/{current.LastPage}{reading}"

let head(model: IObservable<State.Model>) : Control =
  TextBlock()
    .Name("RegistryHead")
    .Classes(Theme.name Theme.Mono)
    .VerticalAlignment(VerticalAlignment.Center)
    .Text(model |> Observable.map headText |> Observable.distinctUntilChanged)

let pager
  (model: IObservable<State.Model>, dispatch: Dispatch<State.Msg>)
  : Control =
  let settled = model |> Observable.map _.Settled |> Slices.share

  let hasPrev =
    settled
    |> Observable.map(fun current ->
      current
      |> ValueOption.map _.Page
      |> ValueOption.exists(fun page -> page > 1))
    |> Observable.distinctUntilChanged

  let hasNext =
    model
    |> Observable.map(fun current ->
      current.Settled
      |> ValueOption.map _.Page
      |> ValueOption.exists(fun page -> page < current.LastPage))
    |> Observable.distinctUntilChanged

  StackPanel()
    .Orientation(Orientation.Horizontal)
    .Spacing(8.0)
    .VerticalAlignment(VerticalAlignment.Center)
    .Children(
      Button()
        .Name("RegistryPrevPage")
        .Classes(Theme.name Theme.GhostButton)
        .Padding(8.0)
        .Content(Icons.iconAt(Glyph.ChevronLeft, 14.0))
        .IsEnabled(hasPrev)
        .OnClickHandler(fun _ _ -> dispatch State.PrevPage),
      TextBlock()
        .Classes(Theme.name Theme.Mono, Theme.name Theme.FgMuted)
        .FontSize(12.0)
        .VerticalAlignment(VerticalAlignment.Center)
        .Text(
          model
          |> Observable.map(fun current ->
            let page =
              current.Settled
              |> ValueOption.map _.Page
              |> ValueOption.defaultValue 1

            $"{page}/{current.LastPage}")
          |> Observable.distinctUntilChanged
        ),
      Button()
        .Name("RegistryNextPage")
        .Classes(Theme.name Theme.GhostButton)
        .Padding(8.0)
        .Content(Icons.iconAt(Glyph.ChevronRight, 14.0))
        .IsEnabled(hasNext)
        .OnClickHandler(fun _ _ -> dispatch State.NextPage)
    )

let search
  (model: IObservable<State.Model>, dispatch: Dispatch<State.Msg>)
  : Control =
  let box =
    TextBox()
      .Name("RegistrySearch")
      .Classes(Theme.name Theme.Mono)
      .MaxLength(100)
      .PlaceholderText("Search guilds")
      .AcceptsReturn(false)
      .Text(model |> Observable.map _.Term)
      .OnTextChangedHandler(fun current _ ->
        current.Text
        |> Option.ofObj
        |> Option.iter(State.TermTyped >> dispatch))
      .OnKeyDownHandler(fun _ args ->
        if args.Key = Key.Enter then
          dispatch State.SearchAsked)

  let go =
    Button()
      .Name("RegistrySearchGo")
      .Classes(Theme.name Theme.GhostButton)
      .Margin(Thickness(8.0, 0.0, 0.0, 0.0))
      .Content(TextBlock().Classes(Theme.name Theme.Mono).Text("SEARCH"))
      .OnClickHandler(fun _ _ -> dispatch State.SearchAsked)

  let create =
    Button()
      .Name("RegistryNewGuild")
      .Classes(Theme.name Theme.AccentButton)
      .Margin(Thickness(8.0, 0.0, 0.0, 0.0))
      .Content(TextBlock().Classes(Theme.name Theme.Mono).Text("+ NEW GUILD"))
      .OnClickHandler(fun _ _ -> dispatch State.CreateRequested)

  DockPanel()
    .LastChildFill(true)
    .Children(create.DockRight(), go.DockRight(), box)

let view
  (props: Props<'env>)
  (model: IObservable<State.Model>)
  (dispatch: Dispatch<State.Msg>)
  : Control =

  let offered =
    model
    |> Observable.map(fun current ->
      props.Session.IsSome && not current.Refused)
    |> Observable.distinctUntilChanged

  let headBar =
    Border()
      .Classes(Theme.name Theme.Hairline)
      .BorderThickness(Thickness(0.0, 0.0, 0.0, 1.0))
      .Padding(Thickness(16.0, 10.0, 16.0, 8.0))
      .Child(
        DockPanel()
          .LastChildFill(true)
          .Children(pager(model, dispatch).DockRight(), head model)
      )

  let searchBar =
    Border()
      .Name("RegistrySearchBar")
      .Padding(Thickness(16.0, 8.0, 16.0, 8.0))
      .Child(search(model, dispatch))
      .IsVisible(offered)

  let signedOut =
    TextBlock()
      .Name("RegistrySignedOut")
      .Classes(Theme.name Theme.Muted)
      .Margin(16.0)
      .Text("Sign in to browse the guilds.")
      .IsVisible(Observable.single(props.Session.IsNone))

  let refused =
    TextBlock()
      .Name("RegistryRefused")
      .Classes(Theme.name Theme.Muted)
      .Margin(16.0)
      .Text("Guilds are not available on this server.")
      .IsVisible(model |> Observable.map _.Refused)

  let empty =
    TextBlock()
      .Name("RegistryEmpty")
      .Classes(Theme.name Theme.Muted)
      .Margin(16.0)
      .Text(
        model
        |> Observable.map(fun current ->
          if String.IsNullOrWhiteSpace current.Term then
            "No guilds found."
          else
            $"No guild matches \"{current.Term}\".")
        |> Observable.distinctUntilChanged
      )
      .IsVisible(
        model
        |> Observable.map(fun current ->
          current.Settled.IsSome && not current.Refused && current.Rows.IsEmpty)
        |> Observable.distinctUntilChanged
      )

  let rowItems =
    model
    |> Observable.distinctUntilChangedKey(fun current ->
      current.Rows, current.Busy)
    |> Observable.map(fun current ->
      current.Rows
      |> List.map(fun guild -> {
        Guild = guild
        Busy = current.Busy.Contains guild.Handle
      }))
    |> Observable.distinctUntilChanged

  let rows =
    Feed.view {
      Header = ValueNone
      Items = rowItems
      KeyOf = fun item -> item.Guild.Handle
      Row = fun item -> row(props, dispatch, item)
      Footer = ValueNone
      HasMore = Observable.single false
      ScrollTo = ValueNone
      Ride = false
      Restore = ValueNone
      OnScroll = ValueNone
      OnRide = ValueNone
      OnNeedMore = ValueNone
    }

  DockPanel()
    .LastChildFill(true)
    .Children(
      StackPanel()
        .Children(headBar, searchBar, signedOut, refused, empty)
        .DockTop(),
      rows.IsVisible(offered)
    )

let program(props: Props<'env>) =
  Program.mkProgram
    (fun () -> State.init props)
    (fun msg model -> State.update(props, msg, model))
    (view props)
