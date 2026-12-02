module DevNull.Client.Editor.Explorer

open Avalonia
open Avalonia.Controls
open Avalonia.Layout
open Avalonia.Media
open FSharp.Control.Reactive
open NXUI.Extensions
open DevNull.Client
open DevNull.Client.Components
open DevNull.Client.Core.ApiTypes

type Props = {
  Selected: LogKind
  Saved: int
  Queue: int
  QueueHint: string option
  GuildCount: int
  JoinedGuilds: JoinedGuild list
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

let section(title: string) : Control =
  TextBlock()
    .Text(title)
    .Classes(Theme.name Theme.Mono, Theme.name Theme.FgMuted)
    .Margin(0.0, 8.0, 0.0, 2.0)

let guildsSectionHeader(onCreate: unit -> unit) : Control =
  let label =
    TextBlock()
      .Text("GUILDS")
      .Classes(Theme.name Theme.Mono, Theme.name Theme.FgMuted)
      .VerticalAlignment(VerticalAlignment.Center)
      .Column(0)

  let createButton =
    Button()
      .Name("ExplorerNewGuild")
      .Classes(Theme.name Theme.GhostButton)
      .Padding(Thickness(6.0, 1.0))
      .VerticalAlignment(VerticalAlignment.Center)
      .Content(
        TextBlock()
          .Text("+ new")
          .Classes(Theme.name Theme.Mono, Theme.name Theme.FgMuted)
          .FontSize(11.0)
      )
      .OnClickHandler(fun _ _ -> onCreate())
      .Column(1)

  Grid(ColumnDefinitions = ColumnDefinitions("*,Auto"))
    .Margin(0.0, 8.0, 0.0, 2.0)
    .Children(label, createButton)

let refRow(props: Props, log: LogKind) : Control =
  let selected = log = props.Selected

  let marker =
    TextBlock()
      .Text(if selected then "●" else "○")
      .Classes(
        Theme.name Theme.Mono,
        if selected then
          Theme.name Theme.FgAccent
        else
          Theme.name Theme.FgMuted
      )
      .HorizontalAlignment(HorizontalAlignment.Center)
      .VerticalAlignment(VerticalAlignment.Center)
      .Column(0)

  let label =
    TextBlock()
      .Text(LogLabel.ofKind log)
      .VerticalAlignment(VerticalAlignment.Center)
      .Column(1)

  let head: Control =
    if selected then
      TextBlock()
        .Text("HEAD")
        .Classes(Theme.name Theme.Mono, Theme.name Theme.FgMuted)
        .VerticalAlignment(VerticalAlignment.Center)
        .Padding(4, 0)
        .Column(2)
    else
      Panel().Column(2)

  let content =
    Grid(ColumnDefinitions = ColumnDefinitions("14,*,Auto"))
      .Children(marker, label, head)

  let button =
    if selected then
      Button().Classes(Theme.name Theme.NavItem, Theme.name Theme.NavItemActive)
    else
      Button().Classes(Theme.name Theme.NavItem)

  button
    .Name($"EditorExplorerRef-{LogLabel.ofKind log}")
    .HorizontalAlignment(HorizontalAlignment.Stretch)
    .MinHeight(28.0)
    .Margin(Thickness(10.0, 0.0, 0.0, 0.0))
    .Padding(Thickness(8.0, 4.0))
    .Content(content)
    .OnClickHandler(fun _ _ -> props.OnSelectRef log)

[<Struct>]
type CountRow = {
  Title: string
  Name: string
  Count: int
  OnOpen: unit -> unit
}

let countRow(row: CountRow) =
  let label =
    TextBlock()
      .Text(row.Title)
      .VerticalAlignment(VerticalAlignment.Center)
      .Column(0)

  let count =
    TextBlock()
      .Name($"ExplorerCount-{row.Name}")
      .Text(string row.Count)
      .Classes(Theme.name Theme.Mono, Theme.name Theme.FgMuted)
      .VerticalAlignment(VerticalAlignment.Center)
      .Column(1)

  let content = Grid().Children(label, count)

  content.ColumnDefinitions <- ColumnDefinitions("*,Auto")

  Button()
    .Name($"ExplorerOpen-{row.Name}")
    .Classes(Theme.name Theme.NavItem)
    .HorizontalAlignment(HorizontalAlignment.Stretch)
    .MinHeight(28.0)
    .Margin(Thickness(10.0, 0.0, 0.0, 0.0))
    .Padding(Thickness(8.0, 4.0))
    .Content(content)
    .OnClickHandler(fun _ _ -> row.OnOpen())

let joinedGuildRow(props: Props, guild: JoinedGuild) : Control =
  let isMuted = props.MutedGuilds.Contains(guild.Handle.ToLowerInvariant())

  let label =
    let block =
      TextBlock()
        .Text($"#{guild.Handle}.guild")
        .VerticalAlignment(VerticalAlignment.Center)
        .TextTrimming(TextTrimming.CharacterEllipsis)
        .Column(0)

    if isMuted then
      block.Classes(Theme.name Theme.Mono, Theme.name Theme.FgMuted)
    else
      block.Classes(Theme.name Theme.Mono)

  let missed =
    let hasMissed = guild.MissedCommits > 0

    TextBlock()
      .Name($"ExplorerGuildMissed-{guild.Handle}")
      .Text(if hasMissed then string guild.MissedCommits else "")
      .Classes(
        Theme.name Theme.Mono,
        if isMuted then
          Theme.name Theme.FgMuted
        else
          Theme.name Theme.FgAccent
      )
      .VerticalAlignment(VerticalAlignment.Center)
      .Margin(Thickness(6.0, 0.0, 0.0, 0.0))
      .IsVisible(hasMissed)
      .Column(1)

  let content =
    Grid(ColumnDefinitions = ColumnDefinitions("*,Auto"))
      .Children(label, missed)

  Button()
    .Name($"ExplorerGuild-{guild.Handle}")
    .Classes(Theme.name Theme.NavItem)
    .HorizontalAlignment(HorizontalAlignment.Stretch)
    .MinHeight(26.0)
    .Margin(Thickness(20.0, 0.0, 0.0, 0.0))
    .Padding(Thickness(8.0, 3.0))
    .Content(content)
    .OnClickHandler(fun _ _ -> props.OnOpenGuild guild.Handle)

let queueHint(hint: string) : Control =
  Border()
    .Margin(Thickness(20.0, 0.0, 8.0, 2.0))
    .Child(
      TextBlock()
        .Name("ExplorerQueueNotice")
        .Text(hint)
        .Classes(Theme.name Theme.Muted)
        .TextWrapping(TextWrapping.Wrap)
    )

let view(props: Props) : Control =
  let header =
    TextBlock()
      .Text("EXPLORER")
      .Classes(Theme.name Theme.Mono, Theme.name Theme.FgMuted)
      .Margin(0.0, 0.0, 0.0, 8.0)

  let topChildren: Control array = [|
    header
    section "HISTORY"

    yield!
      [ Following; Latest; Trending ] |> List.map(fun log -> refRow(props, log))

    section "SAVED"

    countRow {
      Title = "Stars.index"
      Name = "SAVED"
      Count = props.Saved
      OnOpen = props.OnOpenSaved
    }

    section "QUEUE"

    countRow {
      Title = "Scheduled"
      Name = "QUEUE"
      Count = props.Queue
      OnOpen = props.OnOpenQueue
    }

    match props.QueueHint with
    | Some hint -> queueHint hint
    | None -> ()

    guildsSectionHeader props.OnCreateGuild

    countRow {
      Title = "Guilds.index"
      Name = "GUILDS"
      Count = props.GuildCount
      OnOpen = props.OnOpenGuilds
    }
  |]

  let accountFooter =
    StackPanel()
      .Orientation(Orientation.Vertical)
      .Spacing(2.0)
      .Children(
        section "ACCOUNT",
        Button()
          .Name("EditorExplorerViewer")
          .Classes(Theme.name Theme.NavItem)
          .HorizontalAlignment(HorizontalAlignment.Stretch)
          .MinHeight(28.0)
          .Margin(Thickness(10.0, 0.0, 0.0, 0.0))
          .Padding(Thickness(8.0, 4.0))
          .Content(
            TextBlock().Text($"@{props.Viewer}").Classes(Theme.name Theme.Mono)
          )
          .OnClickHandler(fun _ _ -> props.OnOpenViewer())
      )

  let list =
    Feed.view {
      Header =
        ValueSome(
          StackPanel()
            .Orientation(Orientation.Vertical)
            .Spacing(2.0)
            .Children(topChildren)
        )
      Items = Observable.single props.JoinedGuilds
      KeyOf = fun guild -> guild.Handle
      Row = fun guild -> joinedGuildRow(props, guild)
      Footer = ValueSome accountFooter
      HasMore = Observable.single false
      ScrollTo = ValueNone
      Ride = false
      Restore = ValueNone
      OnScroll = ValueNone
      OnRide = ValueNone
      OnNeedMore = ValueNone
    }

  Border()
    .Name("EditorExplorer")
    .Classes(Theme.name Theme.SurfaceBack, Theme.name Theme.Hairline)
    .BorderThickness(Thickness(0.0, 0.0, 1.0, 0.0))
    .Width(240.0)
    .Padding(Thickness(12.0, Theme.bandHeight + 10.0, 12.0, 10.0))
    .Child(list)
