module DevNull.Client.Editor.StatusBar

open System
open Avalonia
open Avalonia.Controls
open NXUI.Extensions
open DevNull.Client
open DevNull.Client.Core.ApiTypes
open DevNull.Client.Formatting

[<Struct>]
type ActiveGuild = {
  Handle: string
  IsPaused: bool
  IsMuted: bool
  CanModerate: bool
}

type Props = {
  Ref: LogKind
  ActiveGuild: ActiveGuild option
  Lane: Lane option
  Key: string
  FetchedAt: DateTimeOffset option
  Now: DateTimeOffset
  NewCount: int
  Band: WidthBand
}

let laneText(lane: Lane option) =
  lane
  |> Option.map(function
    | LaneIndex index -> $"lane {index}"
    | LaneColor color -> $"lane {color}")
  |> Option.defaultValue "lane —"

let shortKey(key: string) =
  if String.IsNullOrEmpty key then
    "—"
  elif key.Length <= 8 then
    key
  else
    key.Substring(0, 4) + "…" + key.Substring(key.Length - 2)

let fetchedText(now: DateTimeOffset, at: DateTimeOffset option) =
  match at with
  | None -> "fetched —"
  | Some moment ->
    let ago = timeAgo(now, moment)

    if ago = "now" then "fetched now" else $"fetched {ago}"

let inline newText(count: int) = if count > 0 then $"●{count}" else ""

let guildSegments(guild: ActiveGuild) = [
  $"#{guild.Handle}"
  if guild.IsPaused then
    "paused"
  if guild.IsMuted then
    "muted"
  if guild.CanModerate then
    "mod"
]

let fullText(props: Props) =
  let parts = [
    $"⎇ {LogLabel.ofKind props.Ref}"
    match props.ActiveGuild with
    | Some guild -> yield! guildSegments guild
    | None -> ()
    laneText props.Lane
    $"key {shortKey props.Key}"
    fetchedText(props.Now, props.FetchedAt)
    if props.NewCount > 0 then
      newText props.NewCount
  ]

  String.concat " · " parts

let trimmedText(props: Props) =
  let parts = [
    $"⎇ {LogLabel.ofKind props.Ref}"
    match props.ActiveGuild with
    | Some guild -> yield! guildSegments guild
    | None -> ()
    if props.NewCount > 0 then
      newText props.NewCount
  ]

  String.concat " · " parts

let view(props: Props) : Control =
  let text =
    match props.Band with
    | Full
    | Folded -> fullText props
    | Trimmed -> trimmedText props

  Border()
    .Name("EditorStatusBar")
    .Classes(Theme.name Theme.SurfaceBack, Theme.name Theme.Hairline)
    .BorderThickness(Thickness(0.0, 1.0, 0.0, 0.0))
    .Padding(Thickness(12.0, 4.0))
    .Child(
      TextBlock()
        .Text(text)
        .Classes(Theme.name Theme.Mono, Theme.name Theme.FgMuted)
    )
