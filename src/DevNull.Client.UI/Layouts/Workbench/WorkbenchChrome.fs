module DevNull.Client.Workbench.WorkbenchChrome

open System
open Avalonia
open Avalonia.Controls
open Avalonia.Layout
open Avalonia.Media
open FSharp.Control.Reactive
open NXUI.Extensions
open DevNull.Client
open DevNull.Client.Components
open DevNull.Client.Core.ApiTypes
open DevNull.Client.Formatting
open DevNull.Client.Theme

[<Struct>]
type RefRow = { Ref: Ref; Count: int option }

[<Struct>]
type RefCounts = {
  Saved: int
  Scheduled: int
  Unread: int
  Remotes: int option
  GuildMissed: int
}

[<Struct>]
type RefsModel = {
  Rows: RefRow list
  Selected: Ref
  JoinedGuilds: JoinedGuild list
}

[<Struct>]
type StatusModel = {
  Ref: Ref
  Handle: string
  FetchedAt: DateTimeOffset option
  Now: DateTimeOffset
}

[<Struct>]
type TrackedGuildRow = { Guild: JoinedGuild; Selected: bool }

let rowOf(token: string, count: int option) : RefRow = {
  Ref = token |> WorkbenchSettings.parse |> WorkbenchState.refOf
  Count = count
}

let rows(counts: RefCounts) = [
  rowOf("latest", None)
  rowOf("following", None)
  rowOf("trending", None)
  rowOf("saved", Some counts.Saved)
  rowOf("scheduled", Some counts.Scheduled)
  rowOf("notifications", Some counts.Unread)
  rowOf("remotes", counts.Remotes)
  rowOf(
    "guilds",
    if counts.GuildMissed > 0 then
      Some counts.GuildMissed
    else
      None
  )
]

let refButton(selected: Ref, row: RefRow, onSelect: Ref -> unit) : Control =
  let isSelected = row.Ref = selected

  let marker =
    TextBlock()
      .Classes(Theme.name Theme.Mono)
      .Text(if isSelected then "HEAD" else "")

  let label = TextBlock().Text(Ref.label row.Ref)

  if isSelected then
    marker.Classes(Theme.name Theme.FgAccent) |> ignore
    label.Classes(Theme.name Theme.Mono, Theme.name Theme.FgAccent) |> ignore

  let count =
    TextBlock()
      .Classes(Theme.name Theme.Mono)
      .HorizontalAlignment(HorizontalAlignment.Right)
      .TextAlignment(TextAlignment.Right)
      .MinWidth(28.0)
      .Margin(Thickness(12.0, 0.0, 0.0, 0.0))
      .Text(row.Count |> Option.map string |> Option.defaultValue "")

  if Ref.guilds row.Ref && row.Count.IsSome then
    count.Classes(Theme.name Theme.FgAccent) |> ignore

  let grid =
    Grid(ColumnDefinitions = ColumnDefinitions "42,*,Auto")
      .Children(
        marker.Column(0),
        label.Column(1),
        count.Column(2).VerticalAlignment(VerticalAlignment.Center)
      )

  let button =
    Button()
      .Classes(Theme.name Theme.NavItem)
      .HorizontalContentAlignment(HorizontalAlignment.Stretch)
      .Content(grid)
      .OnClickHandler(fun _ _ -> onSelect row.Ref)

  if isSelected then
    button.Classes(Theme.name Theme.NavItemActive) |> ignore

  button

let trackedGuildButton(onSelect: Ref -> unit, item: TrackedGuildRow) : Control =
  if isNull(box item.Guild) then
    Panel()
  else
    let guild = item.Guild
    let isSelected = item.Selected

    let marker =
      TextBlock()
        .Classes(Theme.name Theme.Mono)
        .Text(if isSelected then "HEAD" else "")

    let label =
      TextBlock()
        .Classes(Theme.name Theme.Mono)
        .TextTrimming(TextTrimming.CharacterEllipsis)
        .Text("#" + guild.Handle)

    if isSelected then
      marker.Classes(Theme.name Theme.FgAccent) |> ignore
      label.Classes(Theme.name Theme.FgAccent) |> ignore

    let missedText =
      if guild.MissedCommits > 0 then
        $"+{guild.MissedCommits}"
      else
        ""

    let count =
      TextBlock()
        .Name($"TrackedGuildMissed_{guild.Handle}")
        .Classes(Theme.name Theme.Mono, Theme.name Theme.FgAccent)
        .HorizontalAlignment(HorizontalAlignment.Right)
        .TextAlignment(TextAlignment.Right)
        .MinWidth(28.0)
        .Margin(Thickness(8.0, 0.0, 0.0, 0.0))
        .Text(missedText)

    let grid =
      Grid(ColumnDefinitions = ColumnDefinitions "42,*,Auto")
        .Children(
          marker.Column(0),
          label.Column(1),
          count.Column(2).VerticalAlignment(VerticalAlignment.Center)
        )

    let button =
      Button()
        .Name($"TrackedGuild_{guild.Handle}")
        .Classes(Theme.name Theme.NavItem)
        .HorizontalContentAlignment(HorizontalAlignment.Stretch)
        .Content(grid)
        .OnClickHandler(fun _ _ -> onSelect(Build.guild guild.Handle))

    if isSelected then
      button.Classes(Theme.name Theme.NavItemActive) |> ignore

    button

let defaultLayoutRow(onUseDefaultLayout: unit -> unit) : Control =
  Button()
    .Name("UseDefaultLayout")
    .Classes(Theme.name Theme.NavItem)
    .HorizontalContentAlignment(HorizontalAlignment.Stretch)
    .Margin(Thickness(0.0, 4.0, 0.0, 4.0))
    .Content(TextBlock().Text("Default layout"))
    .OnClickHandler(fun _ _ -> onUseDefaultLayout())

let mainHeader(current: RefsModel, onSelect: Ref -> unit) : Control =
  StackPanel().Spacing(2.0).Children [|
    for row in current.Rows do
      refButton(current.Selected, row, onSelect)
    if not current.JoinedGuilds.IsEmpty then
      Border()
        .Classes(Theme.name Theme.Hairline)
        .BorderThickness(Thickness(0.0, 1.0, 0.0, 0.0))
        .Margin(Thickness(12.0, 8.0, 12.0, 4.0))

      TextBlock()
        .Name("TrackedGuildsHeading")
        .Classes(Theme.name Theme.Mono, Theme.name Theme.FgMuted)
        .FontSize(11.0)
        .Margin(Thickness(12.0, 2.0, 12.0, 2.0))
        .Text("TRACKED GUILDS")
  |]

let inline sameHandle(left: string, right: string) : bool =
  String.Equals(left, right, StringComparison.OrdinalIgnoreCase)

let trackedRowsOf(current: RefsModel) : TrackedGuildRow list =
  let activeHandle = Ref.guild current.Selected

  current.JoinedGuilds
  |> List.map(fun guild -> {
    Guild = guild
    Selected =
      activeHandle
      |> Option.exists(fun active -> sameHandle(active, guild.Handle))
  })

let refs
  (
    model: IObservable<RefsModel>,
    onSelect: Ref -> unit,
    onUseDefaultLayout: unit -> unit
  ) : Control =
  let shared = model |> Slices.share

  let header =
    ContentControl()
      .HorizontalContentAlignment(HorizontalAlignment.Stretch)
      .Content(
        shared
        |> Observable.distinctUntilChangedKey(fun current ->
          current.Rows, current.Selected, current.JoinedGuilds.IsEmpty)
        |> Observable.map(fun current -> mainHeader(current, onSelect))
        |> _.ToBinding()
      )

  let trackedItems =
    shared
    |> Observable.distinctUntilChangedKey(fun current ->
      current.JoinedGuilds, Ref.guild current.Selected)
    |> Observable.map trackedRowsOf
    |> Observable.distinctUntilChanged

  Feed.view {
    Header = ValueSome header
    Items = trackedItems
    KeyOf = fun item -> item.Guild.Handle
    Row = fun item -> trackedGuildButton(onSelect, item)
    Footer = ValueSome(defaultLayoutRow onUseDefaultLayout)
    HasMore = Observable.single false
    ScrollTo = ValueNone
    Ride = false
    Restore = ValueNone
    OnScroll = ValueNone
    OnRide = ValueNone
    OnNeedMore = ValueNone
  }

let statusText(model: StatusModel) =
  let fetched =
    match model.FetchedAt with
    | Some at -> "fetched " + timeAgo(model.Now, at)
    | None -> "not fetched yet"

  $"HEAD -> {Ref.label model.Ref} · @{model.Handle} · {fetched}"
