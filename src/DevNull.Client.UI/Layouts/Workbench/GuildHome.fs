module DevNull.Client.Workbench.GuildHome

open System
open Avalonia
open Avalonia.Controls
open Avalonia.Layout
open Avalonia.Media
open NXUI.Extensions
open FSharp.Control.Reactive
open IcedTasks
open Microsoft.Extensions.Logging
open MVUish.Avalonia
open DevNull.Client
open DevNull.Client.Components
open DevNull.Client.Components.AsyncImage
open DevNull.Client.Components.CommitCard
open DevNull.Client.Components.FeedParts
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
open DevNull.Client.Profiles
open DevNull.Client.Stores
open DevNull.Client.Theme
open DevNull.Client.TranslationCache
open DevNull.Client.UserSettingsStore

[<Struct>]
type Report = {
  Guild: Guild option
  FetchedAt: DateTimeOffset option
}

[<Struct>]
type View = { Center: Control; Members: Control }

type MembersState = {
  Open: bool
  Items: User list
  ModeratorId: string option
  CurrentPage: int
  LastPage: int
  Total: int
  Loading: bool
  Error: string option
  FollowBusy: Set<string>
}

type Model = {
  Board: BoardState
  Now: DateTimeOffset
  FetchedAt: DateTimeOffset option
  ReadFrom: DateTimeOffset option
  MarkedRead: bool
  MembershipBusy: bool
  MuteBusy: bool
  PinBusy: string option
  ActionError: string option
  Members: MembersState
  Busy: string option
  Error: AppError option
  PollChoices: Map<string, string>
  Pasteis: bool
}

type Msg =
  | BoardLoad
  | BoardMore
  | BoardArrived of
    page: int *
    Result<DevNull.Client.Core.ApiTypes.GuildBoard, AppError>
  | MarkReadDone of Result<unit, AppError>
  | JoinToggled
  | JoinDone of joining: bool * Result<unit, AppError>
  | MuteToggled
  | MuteDone of muting: bool * Result<unit, AppError>
  | MembersOpened
  | MembersClosed
  | MembersMore
  | MembersArrived of page: int * Result<GuildMembersPage, AppError>
  | MemberFollowToggled of User
  | MemberFollowDone of
    handle: string *
    following: bool *
    Result<unit, AppError>
  | MemberRepositoryOpened of handle: string
  | BoardPinToggled of commit: Commit * pinning: bool
  | BoardPinDone of commit: Commit * pinning: bool * Result<unit, AppError>
  | EditRequested
  | ClaimRequested
  | ReportGuildRequested
  | ThreadOpened of Commit
  | ClockTicked of moment: DateTimeOffset
  | RefreshRequested
  | Opened of Commit
  | QuoteRequested of Commit
  | ReplyRequested of Commit
  | StarToggled of Commit
  | StarDone of Result<Commit, AppError>
  | PastelGiven of Commit
  | PastelDone of Result<PastelResult, AppError>
  | PollChoiceChanged of Commit * PollOption * chosen: bool
  | PollVoteRequested of Commit
  | PollVotedDone of Result<Commit, AppError>
  | CommitUpdated of Commit
  | CommitDeleted of string

type Props<'env
  when 'env :> IProvideClock
  and 'env :> IProvideNonceSource
  and 'env :> IProvideSigner
  and 'env :> IProvideHttp
  and 'env :> IProvideDispatcher
  and 'env :> IProvideProfiles
  and 'env :> IProvideTranslations
  and 'env :> IProvideUserSettings
  and 'env :> IProvideLogging> = {
  Env: 'env
  Session: SignedInSession option
  Handle: string
  KeyFile: string
  ViewerId: string
  Pasteis: bool
  Images: ImageCacheService
  Flyout: DevNull.Client.Components.UserFlyout.Source voption
  JoinedGuilds: JoinedGuildHooks
  Now: IObservable<DateTimeOffset>
  Refresh: IObservable<unit>
  Zone: Zone
  OnOpenExternal: string -> unit
  OnOpened: Commit -> unit
  OnOpenThread: Commit -> unit
  OnOpenRepository: string -> unit
  OnMembersChanged: bool -> unit
  OnEdit: Guild -> unit
  OnClaim: string -> unit
  OnReportGuild: string -> unit
  OnReply: Commit -> unit
  OnQuote: Commit -> unit
  OnStage: string -> unit
  OnReport: Report -> unit
  OnDialog: RowActions.Dialog -> unit
}

let emptyMembers: MembersState = {
  Open = false
  Items = []
  ModeratorId = None
  CurrentPage = 0
  LastPage = 1
  Total = 0
  Loading = false
  Error = None
  FollowBusy = Set.empty
}

let orderMembers(users: User list, moderatorId: string option) : User list =
  let unique = users |> List.distinctBy _.Id

  match moderatorId with
  | Some modId ->
    let mods, others = unique |> List.partition(fun user -> user.Id = modId)
    mods @ others
  | None -> unique

let showPage(props: Props<'env>, page: int) =
  Guilds.show(
    props.Env,
    {
      KeyFile = props.KeyFile
      Handle = props.Handle
      Page = page
    }
  )

let markBoardRead(props: Props<'env>) =
  Guilds.markRead(
    props.Env,
    {
      KeyFile = props.KeyFile
      Handle = props.Handle
    }
  )

let toggleJoin(props: Props<'env>, joining: bool) = asyncEx {
  let request: Guilds.HandleRequest = {
    KeyFile = props.KeyFile
    Handle = props.Handle
  }

  let! outcome =
    if joining then
      Guilds.join(props.Env, request)
    else
      Guilds.leave(props.Env, request)

  return joining, outcome
}

let toggleMute(props: Props<'env>, muting: bool) = asyncEx {
  let request: Guilds.HandleRequest = {
    KeyFile = props.KeyFile
    Handle = props.Handle
  }

  let! outcome =
    if muting then
      Guilds.mute(props.Env, request)
    else
      Guilds.unmute(props.Env, request)

  return muting, outcome
}

let fetchMembers(props: Props<'env>, page: int) = asyncEx {
  let! outcome =
    Guilds.members(
      props.Env,
      {
        KeyFile = props.KeyFile
        Handle = props.Handle
        Page = page
      }
    )

  return page, outcome
}

let toggleMemberFollow(props: Props<'env>, user: User) = asyncEx {
  let following = user.IsFollowed <> Some true

  let request: Users.Request = {
    KeyFile = props.KeyFile
    Username = user.Handle
  }

  let! outcome =
    if following then
      Users.follow(props.Env, request)
    else
      Users.unfollow(props.Env, request)

  return user.Handle, following, outcome
}

let toggleBoardPin(props: Props<'env>, commit: Commit, pinning: bool) = asyncEx {
  let request: Guilds.PinCommitRequest = {
    KeyFile = props.KeyFile
    Handle = props.Handle
    CommitId = commit.Id
  }

  let! outcome =
    if pinning then
      Guilds.pinCommit(props.Env, request)
    else
      Guilds.unpinCommit(props.Env, request)

  return commit, pinning, outcome
}

let star(props: Props<'env>, commit: Commit) : Async<Result<Commit, AppError>> =
  let request: Stars.ActionRequest = {
    KeyFile = props.KeyFile
    CommitId = commit.Id
  }

  if commit.Starred = Some true then
    Stars.unstar(props.Env, request)
  else
    Stars.star(props.Env, request)

let givePastel
  (props: Props<'env>, commit: Commit)
  : Async<Result<PastelResult, AppError>> =
  Pasteis.give(
    props.Env,
    {
      KeyFile = props.KeyFile
      CommitId = commit.Id
    }
  )

let vote
  (props: Props<'env>, commit: Commit, option: PollOption)
  : Async<Result<Commit, AppError>> =
  Commits.vote(
    props.Env,
    {
      KeyFile = props.KeyFile
      CommitId = commit.Id
      OptionId = option.Id
    }
  )

let loggerOf(props: Props<'env>) =
  props.Env.LoggerFactory.CreateLogger "DevNull.Client.Workbench.GuildHome"

let replaceNode(updated: Commit, board: BoardState) : BoardState = {
  board with
      Commits =
        board.Commits
        |> List.map(fun node ->
          if nodeKey node = updated.Id then
            LiveCommit updated
          else
            node)
      Pinned =
        board.Pinned
        |> Option.map(fun node ->
          if nodeKey node = updated.Id then
            LiveCommit updated
          else
            node)
}

let deleteNode(commitId: string, model: Model) : Model =
  model.Board.Commits
  |> List.tryPick(function
    | LiveCommit commit when commit.Id = commitId -> Some commit
    | _ -> None)
  |> Option.map(fun commit ->
    let stone =
      Tombstone {
        Id = commit.Id
        ParentId = commit.ParentId
        DeletedAt = DateTimeOffset.UtcNow
        RepliesCount = commit.RepliesCount
      }

    let swap(node: CommitNode) =
      if nodeKey node = commitId then stone else node

    {
      model with
          Board = {
            model.Board with
                Commits = model.Board.Commits |> List.map swap
                Pinned = model.Board.Pinned |> Option.map swap
          }
    })
  |> Option.defaultValue model

let report(props: Props<'env>, model: Model) : Cmd<Msg> =
  Cmd.ofAction(fun () ->
    props.OnReport {
      Guild = model.Board.Guild
      FetchedAt = model.FetchedAt
    })

let init(props: Props<'env>) : Model * Cmd<Msg> =
  {
    Board = GuildBoard.load GuildBoard.empty
    Now = DateTimeOffset.UtcNow
    FetchedAt = None
    ReadFrom = props.JoinedGuilds.ReadFrom props.Handle
    MarkedRead = false
    MembershipBusy = false
    MuteBusy = false
    PinBusy = None
    ActionError = None
    Members = emptyMembers
    Busy = None
    Error = None
    PollChoices = Map.empty
    Pasteis = props.Pasteis
  },
  Cmd.OfAsync.perform showPage (props, 1) (fun outcome ->
    BoardArrived(1, outcome))

let update(props: Props<'env>, msg: Msg, model: Model) : Model * Cmd<Msg> =
  match msg with
  | BoardLoad ->
    {
      model with
          Board = GuildBoard.load model.Board
          ActionError = None
    },
    Cmd.OfAsync.perform showPage (props, 1) (fun outcome ->
      BoardArrived(1, outcome))
  | BoardMore ->
    let next = GuildBoard.more model.Board

    let cmd =
      match next.Wanted with
      | ValueSome page when next.Wanted <> model.Board.Wanted ->
        Cmd.OfAsync.perform showPage (props, page) (fun outcome ->
          BoardArrived(page, outcome))
      | _ -> Cmd.none

    { model with Board = next }, cmd
  | BoardArrived(page, outcome) ->
    let wasWanted = model.Board.Wanted = ValueSome page

    match outcome with
    | Ok _ -> ()
    | Error error ->
      let log = loggerOf props

      log.LogWarning(
        "The board page {Page} of {Handle} did not arrive: {Error}",
        page,
        props.Handle,
        bounded 300 (describe error)
      )

    let board = GuildBoard.arrived(model.Board, page, outcome)

    let shouldMark =
      wasWanted
      && page = 1
      && not model.MarkedRead
      && match outcome with
         | Ok arrived -> arrived.Guild.IsJoined
         | Error _ -> false

    let readFrom =
      if shouldMark then
        model.ReadFrom
        |> Option.orElseWith(fun () -> props.JoinedGuilds.ReadFrom props.Handle)
      else
        model.ReadFrom

    let landed =
      match outcome with
      | Ok _ -> {
          model with
              Board = board
              FetchedAt = Some model.Now
              ReadFrom = readFrom
              MarkedRead = model.MarkedRead || shouldMark
        }
      | Error _ -> { model with Board = board }

    let markCmd =
      if shouldMark then
        Cmd.batch [
          Cmd.ofAction(fun () -> props.JoinedGuilds.ClearMissed props.Handle)
          Cmd.OfAsync.perform markBoardRead props MarkReadDone
        ]
      else
        Cmd.none

    landed, Cmd.batch [ report(props, landed); markCmd ]
  | MarkReadDone(Ok()) -> model, Cmd.none
  | MarkReadDone(Error error) ->
    let log = loggerOf props

    log.LogWarning(
      "The guild {Handle} was not marked read: {Error}",
      props.Handle,
      bounded 300 (describe error)
    )

    model, Cmd.none
  | JoinToggled ->
    match model.Board.Guild with
    | Some guild when not model.MembershipBusy ->
      let joining = not guild.IsJoined

      {
        model with
            MembershipBusy = true
            ActionError = None
      },
      Cmd.OfAsync.perform toggleJoin (props, joining) JoinDone
    | _ -> model, Cmd.none
  | JoinDone(joining, Ok()) ->
    let next = {
      model with
          Board = GuildBoard.withJoined(model.Board, joining)
          MembershipBusy = false
          ActionError = None
    }

    next,
    Cmd.batch [ report(props, next); Cmd.ofAction props.JoinedGuilds.Refresh ]
  | JoinDone(_, Error error) ->
    let log = loggerOf props

    log.LogWarning(
      "Membership change on {Handle} failed: {Error}",
      props.Handle,
      bounded 300 (describe error)
    )

    {
      model with
          MembershipBusy = false
          ActionError = Some(describe error)
    },
    Cmd.none
  | MuteToggled ->
    match model.Board.Guild with
    | Some guild when not model.MuteBusy ->
      let muting = not guild.IsMuted

      {
        model with
            MuteBusy = true
            ActionError = None
      },
      Cmd.OfAsync.perform toggleMute (props, muting) MuteDone
    | _ -> model, Cmd.none
  | MuteDone(muting, Ok()) ->
    let next = {
      model with
          Board = GuildBoard.withMuted(model.Board, muting)
          MuteBusy = false
          ActionError = None
    }

    next,
    Cmd.batch [ report(props, next); Cmd.ofAction props.JoinedGuilds.Refresh ]
  | MuteDone(_, Error error) ->
    let log = loggerOf props

    log.LogWarning(
      "Mute change on {Handle} failed: {Error}",
      props.Handle,
      bounded 300 (describe error)
    )

    {
      model with
          MuteBusy = false
          ActionError = Some(describe error)
    },
    Cmd.none
  | MembersOpened ->
    let count =
      model.Board.Guild |> Option.map _.MemberCount |> Option.defaultValue 0

    {
      model with
          Members = {
            emptyMembers with
                Open = true
                Total = count
                Loading = true
          }
    },
    Cmd.batch [
      Cmd.ofAction(fun () -> props.OnMembersChanged true)
      Cmd.OfAsync.perform fetchMembers (props, 1) MembersArrived
    ]
  | MembersClosed ->
    if model.Members.Open then
      {
        model with
            Members = { model.Members with Open = false }
      },
      Cmd.ofAction(fun () -> props.OnMembersChanged false)
    else
      model, Cmd.none
  | MembersMore ->
    if
      not model.Members.Loading
      && model.Members.CurrentPage < model.Members.LastPage
    then
      let nextPage = model.Members.CurrentPage + 1

      {
        model with
            Members = {
              model.Members with
                  Loading = true
                  Error = None
            }
      },
      Cmd.OfAsync.perform fetchMembers (props, nextPage) MembersArrived
    else
      model, Cmd.none
  | MembersArrived(page, Ok arrived) ->
    let moderatorId =
      arrived.ModeratorId |> Option.orElse model.Members.ModeratorId

    let combined =
      if page <= 1 then
        arrived.Items
      else
        model.Members.Items @ arrived.Items

    {
      model with
          Members = {
            model.Members with
                Items = orderMembers(combined, moderatorId)
                ModeratorId = moderatorId
                CurrentPage = arrived.CurrentPage
                LastPage = arrived.LastPage
                Total = arrived.Total
                Loading = false
                Error = None
          }
    },
    Cmd.none
  | MembersArrived(_, Error error) ->
    let log = loggerOf props

    log.LogWarning(
      "Members page of {Handle} did not arrive: {Error}",
      props.Handle,
      bounded 300 (describe error)
    )

    {
      model with
          Members = {
            model.Members with
                Loading = false
                Error = Some(describe error)
          }
    },
    Cmd.none
  | MemberFollowToggled user ->
    if model.Members.FollowBusy.Contains user.Handle then
      model, Cmd.none
    else
      {
        model with
            Members = {
              model.Members with
                  FollowBusy = model.Members.FollowBusy.Add user.Handle
            }
      },
      Cmd.OfAsync.perform toggleMemberFollow (props, user) MemberFollowDone
  | MemberFollowDone(handle, following, outcome) ->
    let nextBusy = model.Members.FollowBusy.Remove handle

    match outcome with
    | Ok() ->
      let updated =
        model.Members.Items
        |> List.map(fun user ->
          if user.Handle = handle then
            {
              user with
                  IsFollowed = Some following
            }
          else
            user)

      {
        model with
            Members = {
              model.Members with
                  Items = updated
                  FollowBusy = nextBusy
            }
      },
      Cmd.none
    | Error error ->
      let log = loggerOf props

      log.LogWarning(
        "Follow toggle for @{Handle} failed: {Error}",
        handle,
        bounded 300 (describe error)
      )

      {
        model with
            Members = {
              model.Members with
                  FollowBusy = nextBusy
            }
      },
      Cmd.none
  | MemberRepositoryOpened handle ->
    model, Cmd.ofAction(fun () -> props.OnOpenRepository handle)
  | BoardPinToggled(commit, pinning) ->
    if
      not model.Board.CanModerate
      || Option.isSome commit.ParentId
      || model.PinBusy.IsSome
    then
      model, Cmd.none
    else
      {
        model with
            PinBusy = Some commit.Id
            ActionError = None
      },
      Cmd.OfAsync.perform toggleBoardPin (props, commit, pinning) BoardPinDone
  | BoardPinDone(commit, pinning, Ok()) ->
    let nextPinned = if pinning then Some(LiveCommit commit) else None

    {
      model with
          Board = GuildBoard.withPinned(model.Board, nextPinned)
          PinBusy = None
          ActionError = None
    },
    Cmd.none
  | BoardPinDone(_, _, Error error) ->
    let log = loggerOf props

    log.LogWarning(
      "Board pin change on {Handle} failed: {Error}",
      props.Handle,
      bounded 300 (describe error)
    )

    {
      model with
          PinBusy = None
          ActionError = Some(describe error)
    },
    Cmd.none
  | EditRequested ->
    match model.Board.Guild with
    | Some guild when model.Board.CanModerate ->
      model, Cmd.ofAction(fun () -> props.OnEdit guild)
    | _ -> model, Cmd.none
  | ClaimRequested ->
    match model.Board.Guild with
    | Some guild when guild.IsPaused && not model.Board.CanModerate ->
      model, Cmd.ofAction(fun () -> props.OnClaim guild.Handle)
    | _ -> model, Cmd.none
  | ReportGuildRequested ->
    if model.Board.CanModerate then
      model, Cmd.none
    else
      model, Cmd.ofAction(fun () -> props.OnReportGuild props.Handle)
  | ThreadOpened commit ->
    model, Cmd.ofAction(fun () -> props.OnOpenThread commit)
  | ClockTicked moment -> { model with Now = moment }, Cmd.none
  | RefreshRequested ->
    {
      model with
          Board = GuildBoard.load model.Board
          ActionError = None
    },
    Cmd.OfAsync.perform showPage (props, 1) (fun outcome ->
      BoardArrived(1, outcome))
  | Opened commit -> model, Cmd.ofAction(fun () -> props.OnOpened commit)
  | QuoteRequested commit -> model, Cmd.ofAction(fun () -> props.OnQuote commit)
  | ReplyRequested commit -> model, Cmd.ofAction(fun () -> props.OnReply commit)
  | StarToggled commit ->
    {
      model with
          Busy = Some commit.Id
          Error = None
    },
    Cmd.OfAsync.perform star (props, commit) StarDone
  | StarDone result ->
    match result with
    | Ok updated ->
      {
        model with
            Board = replaceNode(updated, model.Board)
            Busy = None
      },
      Cmd.none
    | Error error ->
      {
        model with
            Busy = None
            Error = Some error
      },
      Cmd.none
  | PastelGiven commit ->
    {
      model with
          Busy = Some commit.Id
          Error = None
    },
    Cmd.OfAsync.perform givePastel (props, commit) PastelDone
  | PastelDone result ->
    match result with
    | Ok pastel ->
      {
        model with
            Board = replaceNode(pastel.Commit, model.Board)
            Busy = None
      },
      Cmd.none
    | Error error ->
      {
        model with
            Busy = None
            Error = Some error
      },
      Cmd.none
  | PollChoiceChanged(commit, option, chosen) ->
    {
      model with
          PollChoices =
            CommitCard.choose {
              Choices = model.PollChoices
              CommitId = commit.Id
              OptionId = option.Id
              Chosen = chosen
            }
    },
    Cmd.none
  | PollVoteRequested commit ->
    match CommitCard.selectedOption(model.PollChoices, commit) with
    | Some option ->
      {
        model with
            Busy = Some commit.Id
            Error = None
      },
      Cmd.OfAsync.perform vote (props, commit, option) PollVotedDone
    | None -> model, Cmd.none
  | PollVotedDone result ->
    match result with
    | Ok updated ->
      {
        model with
            Board = replaceNode(updated, model.Board)
            Busy = None
            PollChoices = model.PollChoices |> Map.remove updated.Id
      },
      Cmd.none
    | Error error ->
      {
        model with
            Busy = None
            Error = Some error
      },
      Cmd.none
  | CommitUpdated updated ->
    let board =
      if
        model.Board.Commits
        |> List.exists(fun node -> nodeKey node = updated.Id)
      then
        replaceNode(updated, model.Board)
      else
        model.Board

    { model with Board = board }, Cmd.none
  | CommitDeleted commitId -> deleteNode(commitId, model), Cmd.none

let subscribe (props: Props<'env>) (_: Model) : Sub<Msg> =
  [
    Sub.fromObservable "clock" (props.Now |> Observable.map ClockTicked)

    Sub.fromObservable
      "refresh"
      (props.Refresh |> Observable.map(fun () -> RefreshRequested))
  ]
  |> Sub.batch

// One row of the board's log: the pinned commit leads with its marker
// above it, the order the shared `GuildBoard.ordered` states, and the
// unseen divider stands above the first read non-pinned commit.
type BoardRow =
  | PinnedRow of node: CommitNode * canModerate: bool * pinBusy: bool
  | PlainRow of node: CommitNode * canModerate: bool * pinBusy: bool
  | UnseenDivider

type MemberRowItem = {
  User: User
  IsModerator: bool
  FollowBusy: bool
}

[<Struct>]
type BoardPinSlot = {
  Commit: Commit
  Pinned: bool
  Busy: bool
}

let rowKey(item: BoardRow) : string =
  match item with
  | PinnedRow(node, _, _) -> "pinned:" + nodeKey node
  | PlainRow(node, _, _) -> nodeKey node
  | UnseenDivider -> "unseen-divider"

let inline followLabel(user: User) : string =
  if user.IsFollowed = Some true then
    "FOLLOWING"
  else
    "FOLLOW"

let parentExcerpt(parent: Commit) : string =
  let text =
    parent.Body
    |> plainText
    |> fun raw -> raw.Replace("\r", " ").Replace("\n", " ").Trim()

  bounded 80 text

let markOf(props: Props<'env>, guild: Guild) : Control =
  match guild.IconUrl with
  | Some url ->
    Border()
      .Width(40.0)
      .Height(40.0)
      .CornerRadius(CornerRadius 8.0)
      .ClipToBounds(true)
      .Child(
        AsyncImage.view {
          Cache = props.Images
          Url = url
          DecodeWidth = 80
          DecodeHeight = ValueNone
          Stretch = Stretch.UniformToFill
          ToolTip = ValueSome guild.Name
        }
      )
  | None ->
    Border()
      .Classes(Theme.name Theme.SurfaceBack)
      .Width(40.0)
      .Height(40.0)
      .CornerRadius(CornerRadius 8.0)
      .Child(
        TextBlock()
          .FontSize(22.0)
          .VerticalAlignment(VerticalAlignment.Center)
          .HorizontalAlignment(HorizontalAlignment.Center)
          .Text(guild.Emoji)
      )

let metaLine(guild: Guild) : string =
  let kind =
    if guild.IsPaused then
      "Public guild · Paused"
    else
      "Public guild"

  $"#{guild.Handle} · {kind} · {shortCount guild.MemberCount} members"

let commandButton(name: string, label: string, onClick: unit -> unit) : Button =
  Button()
    .Name(name)
    .Classes(Theme.name Theme.GhostButton)
    .Padding(8.0, 3.0)
    .Content(
      TextBlock().Classes(Theme.name Theme.Mono).FontSize(11.0).Text(label)
    )
    .OnClickHandler(fun _ _ -> onClick())

let headerBody
  (props: Props<'env>, current: Model, dispatch: Dispatch<Msg>)
  : Control =
  match current.Board.Guild with
  | None -> Panel()
  | Some guild ->
    let joinStyle =
      if guild.IsJoined then
        Theme.GhostButton
      else
        Theme.AccentButton

    let joinButton =
      Button()
        .Name("GuildBoardJoin")
        .Classes(Theme.name joinStyle)
        .Padding(8.0, 3.0)
        .IsEnabled(not current.MembershipBusy)
        .Content(
          TextBlock()
            .Classes(Theme.name Theme.Mono)
            .FontSize(11.0)
            .Text(if guild.IsJoined then "LEAVE" else "JOIN")
        )
        .OnClickHandler(fun _ _ -> dispatch JoinToggled)

    let showMute = not guild.IsJoined || guild.IsMuted

    let commands: Control array = [|
      if not guild.IsPaused then
        commandButton(
          "GuildBoardStage",
          $"STAGE → #{props.Handle}",
          fun () -> props.OnStage props.Handle
        )
      joinButton
      if showMute then
        commandButton(
          "GuildBoardMute",
          (if guild.IsMuted then "UNMUTE" else "MUTE"),
          fun () -> dispatch MuteToggled
        )
          .IsEnabled(not current.MuteBusy)
      commandButton(
        "GuildBoardMembers",
        $"MEMBERS ({shortCount guild.MemberCount})",
        fun () -> dispatch MembersOpened
      )
      if not current.Board.CanModerate then
        commandButton(
          "GuildBoardReport",
          "REPORT",
          fun () -> dispatch ReportGuildRequested
        )
      if current.Board.CanModerate then
        commandButton(
          "GuildBoardEdit",
          "EDIT",
          fun () -> dispatch EditRequested
        )
      if guild.IsPaused && not current.Board.CanModerate then
        commandButton(
          "GuildBoardClaim",
          "CLAIM",
          fun () -> dispatch ClaimRequested
        )
    |]

    let commandStrip = WrapPanel().Orientation(Orientation.Horizontal)
    commandStrip.ItemSpacing <- 6.0
    commandStrip.LineSpacing <- 4.0
    commandStrip.Children(commands) |> ignore

    let parts: Control array = [|
      StackPanel()
        .Orientation(Orientation.Horizontal)
        .Spacing(10.0)
        .Children(
          markOf(props, guild),
          TextBlock()
            .Classes(Theme.name Theme.Subtitle)
            .VerticalAlignment(VerticalAlignment.Center)
            .Text(guild.Name)
        )
      TextBlock()
        .Classes(Theme.name Theme.Mono, Theme.name Theme.FgMuted)
        .FontSize(12.0)
        .Text(metaLine guild)
      commandStrip
      match guild.Description with
      | Some text ->
        TextBlock()
          .Classes(Theme.name Theme.Muted)
          .FontSize(12.0)
          .TextWrapping(TextWrapping.Wrap)
          .Text(text)
      | None -> ()
      if guild.IsPaused then
        TextBlock()
          .Name("GuildBoardPaused")
          .Classes(Theme.name Theme.Muted)
          .FontSize(12.0)
          .TextWrapping(TextWrapping.Wrap)
          .Text(
            "This guild is paused until it has a moderator. Its board and members are preserved."
          )
      match current.ActionError with
      | Some message ->
        TextBlock()
          .Name("GuildBoardWriteError")
          .Classes(Theme.name Theme.FgDanger)
          .FontSize(12.0)
          .TextWrapping(TextWrapping.Wrap)
          .Text(message)
      | None -> ()
    |]

    StackPanel().Spacing(4.0).Children(parts)

let header
  (props: Props<'env>, model: IObservable<Model>, dispatch: Dispatch<Msg>)
  : Control =
  let fetched =
    model
    |> Observable.distinctUntilChangedKey(fun current ->
      current.FetchedAt, minuteBucket current.Now)
    |> Observable.map(fun current ->
      match current.FetchedAt with
      | Some at -> "fetched " + timeAgo(current.Now, at)
      | None -> "not fetched yet")

  let body =
    ContentControl()
      .HorizontalContentAlignment(HorizontalAlignment.Stretch)
      .Content(
        PageChrome.rebuildOn(
          model,
          (fun current ->
            current.Board.Guild,
            current.Board.CanModerate,
            current.MembershipBusy,
            current.MuteBusy,
            current.ActionError),
          fun current -> headerBody(props, current, dispatch)
        )
        |> _.ToBinding()
      )

  Border()
    .Name("GuildBoardHead")
    .Classes(Theme.name Theme.Hairline)
    .BorderThickness(Thickness(0.0, 0.0, 0.0, 1.0))
    .Padding(Thickness(16.0, 10.0, 16.0, 8.0))
    .Child(
      StackPanel()
        .Spacing(4.0)
        .Children(
          body,
          TextBlock()
            .Name("GuildBoardFetched")
            .Classes(Theme.name Theme.Mono, Theme.name Theme.FgMuted)
            .FontSize(11.0)
            .Text(fetched)
        )
    )

let boardPinButton(slot: BoardPinSlot, dispatch: Dispatch<Msg>) : Control =
  let label = if slot.Pinned then "UNPIN" else "PIN TO BOARD"

  Button()
    .Name($"GuildBoardPin_{slot.Commit.Id}")
    .Classes(Theme.name Theme.GhostButton)
    .Padding(8.0, 2.0)
    .IsEnabled(not slot.Busy)
    .Content(
      TextBlock().Classes(Theme.name Theme.Mono).FontSize(11.0).Text(label)
    )
    .OnClickHandler(fun _ args ->
      args.Handled <- true
      dispatch(BoardPinToggled(slot.Commit, not slot.Pinned)))

let replyParentBar(commit: Commit, dispatch: Dispatch<Msg>) : Control =
  let openThread =
    Button()
      .Name($"GuildOpenThread_{commit.Id}")
      .Classes(Theme.name Theme.GhostButton)
      .Padding(6.0, 2.0)
      .Content(
        TextBlock()
          .Classes(Theme.name Theme.Mono)
          .FontSize(11.0)
          .Text("OPEN THREAD")
      )
      .OnClickHandler(fun _ args ->
        args.Handled <- true
        dispatch(ThreadOpened commit))

  let reference: Control =
    match commit.Parent with
    | Some(LiveCommit parent) ->
      let handle = Author.handle parent.Author
      let excerpt = parentExcerpt parent

      let summary =
        if String.IsNullOrWhiteSpace excerpt then
          $"↳ parent @{handle}"
        else
          $"↳ parent @{handle}: {excerpt}"

      Button()
        .Name($"GuildReplyParent_{commit.Id}")
        .Classes(Theme.name Theme.GhostButton)
        .HorizontalContentAlignment(HorizontalAlignment.Left)
        .Padding(4.0, 2.0)
        .Content(
          TextBlock()
            .Classes(Theme.name Theme.Mono, Theme.name Theme.FgMuted)
            .FontSize(11.0)
            .TextTrimming(TextTrimming.CharacterEllipsis)
            .Text(summary)
        )
        .OnClickHandler(fun _ args ->
          args.Handled <- true
          dispatch(Opened parent))
    | Some(Tombstone _)
    | None ->
      TextBlock()
        .Name($"GuildReplyParentDeleted_{commit.Id}")
        .Classes(Theme.name Theme.Mono, Theme.name Theme.FgMuted)
        .FontSize(11.0)
        .VerticalAlignment(VerticalAlignment.Center)
        .Text("↳ parent commit deleted")

  DockPanel()
    .Margin(16.0, 8.0, 16.0, 0.0)
    .LastChildFill(true)
    .Children(openThread.DockRight(), reference)

let unseenDivider() : Control =
  let rule() =
    Border()
      .Height(1.0)
      .VerticalAlignment(VerticalAlignment.Center)
      .Classes(Theme.name Theme.AccentBack)
      .Opacity(0.35)

  let grid = Grid()
  grid.Name <- "GuildBoardUnseenDivider"
  grid.ColumnDefinitions <- ColumnDefinitions("*,Auto,*")
  grid.Margin <- Thickness(16.0, 10.0, 16.0, 10.0)

  let label =
    TextBlock()
      .Classes(Theme.name Theme.Mono, Theme.name Theme.FgAccent)
      .FontSize(11.0)
      .Margin(10.0, 0.0, 10.0, 0.0)
      .VerticalAlignment(VerticalAlignment.Center)
      .Text("──── NEW SINCE LAST FETCH ────")

  grid.Children(rule().Column(0), label.Column(1), rule().Column(2))

let memberRow
  (props: Props<'env>, dispatch: Dispatch<Msg>, item: MemberRowItem)
  : Control =
  if isNull(box item) then
    Panel()
  else
    let user = item.User

    let avatar =
      Avatar.view {
        Name = user.Name
        Url = user.AvatarUrl
        Lane = user.Lane
        Size = 32.0
        Cache = props.Images
        Square = false
        Viewable = false
      }

    let nameParts: Control array = [|
      TextBlock()
        .Classes(Theme.name Theme.Subtitle)
        .VerticalAlignment(VerticalAlignment.Center)
        .TextTrimming(TextTrimming.CharacterEllipsis)
        .Text(user.Name)
      if item.IsModerator then
        TextBlock()
          .Name($"GuildMemberMod_{user.Handle}")
          .Classes(Theme.name Theme.Mono, Theme.name Theme.FgAccent)
          .FontSize(11.0)
          .VerticalAlignment(VerticalAlignment.Center)
          .Text("MOD")
    |]

    let identity =
      Button()
        .Name($"GuildMember_{user.Handle}")
        .Classes(Theme.name Theme.CommitRow)
        .HorizontalAlignment(HorizontalAlignment.Stretch)
        .HorizontalContentAlignment(HorizontalAlignment.Left)
        .Padding(Thickness(8.0, 6.0))
        .Content(
          StackPanel()
            .Orientation(Orientation.Horizontal)
            .Spacing(10.0)
            .Children(
              avatar,
              StackPanel()
                .Spacing(2.0)
                .VerticalAlignment(VerticalAlignment.Center)
                .Children(
                  StackPanel()
                    .Orientation(Orientation.Horizontal)
                    .Spacing(6.0)
                    .Children(nameParts),
                  ProfileCard.laneHandle(user.Lane, user.Handle)
                )
            )
        )
        .OnClickHandler(fun _ _ -> dispatch(MemberRepositoryOpened user.Handle))

    let trailing: Control =
      if user.Id = props.ViewerId then
        Panel()
      else
        let style =
          if user.IsFollowed = Some true then
            Theme.GhostButton
          else
            Theme.AccentButton

        Button()
          .Name($"GuildMemberFollow_{user.Handle}")
          .Classes(Theme.name style)
          .Padding(8.0, 4.0)
          .Margin(Thickness(4.0, 0.0, 8.0, 0.0))
          .VerticalAlignment(VerticalAlignment.Center)
          .IsEnabled(not item.FollowBusy)
          .Content(
            TextBlock()
              .Classes(Theme.name Theme.Mono)
              .FontSize(11.0)
              .Text(followLabel user)
          )
          .OnClickHandler(fun _ args ->
            args.Handled <- true
            dispatch(MemberFollowToggled user))

    let grid = Grid()
    grid.ColumnDefinitions <- ColumnDefinitions("*,Auto")
    grid.Children(identity.Column(0), trailing.Column(1))

let membersDrawer
  (props: Props<'env>, model: IObservable<Model>, dispatch: Dispatch<Msg>)
  : Control =
  let membersStream =
    model
    |> Observable.map _.Members
    |> Observable.distinctUntilChanged
    |> Slices.share

  let isVisible =
    membersStream |> Observable.map _.Open |> Observable.distinctUntilChanged

  let hasMore =
    membersStream
    |> Observable.map(fun current -> current.CurrentPage < current.LastPage)
    |> Observable.distinctUntilChanged

  let rows =
    membersStream
    |> Observable.map(fun current ->
      current.Items
      |> List.map(fun user -> {
        User = user
        IsModerator = current.ModeratorId = Some user.Id
        FollowBusy = current.FollowBusy.Contains user.Handle
      }))
    |> Observable.distinctUntilChanged

  let title =
    StackPanel()
      .Spacing(2.0)
      .Children(
        TextBlock()
          .Name("GuildMembersHeading")
          .Classes(Theme.name Theme.Mono)
          .Text($"MEMBERS · #{props.Handle}"),
        TextBlock()
          .Name("GuildMembersCount")
          .Classes(Theme.name Theme.Mono, Theme.name Theme.FgMuted)
          .FontSize(11.0)
          .Text(
            membersStream
            |> Observable.map(fun current ->
              $"{shortCount current.Total} members")
            |> Observable.distinctUntilChanged
          )
      )

  let closeButton =
    Button()
      .Name("GuildMembersClose")
      .Classes(Theme.name Theme.GhostButton)
      .Padding(8.0, 2.0)
      .Content(TextBlock().Classes(Theme.name Theme.Mono).Text("×"))
      .OnClickHandler(fun _ _ -> dispatch MembersClosed)

  let head =
    DockPanel().LastChildFill(true).Children(closeButton.DockRight(), title)

  let loading =
    TextBlock()
      .Name("GuildMembersLoading")
      .Classes(Theme.name Theme.Muted)
      .FontSize(12.0)
      .Text("Reading members…")
      .IsVisible(
        membersStream
        |> Observable.map(fun current ->
          current.Loading && current.Items.IsEmpty)
        |> Observable.distinctUntilChanged
      )

  let empty =
    TextBlock()
      .Name("GuildMembersEmpty")
      .Classes(Theme.name Theme.Muted)
      .FontSize(12.0)
      .Text("No members yet.")
      .IsVisible(
        membersStream
        |> Observable.map(fun current ->
          not current.Loading && current.Error.IsNone && current.Items.IsEmpty)
        |> Observable.distinctUntilChanged
      )

  let errorLine =
    TextBlock()
      .Name("GuildMembersError")
      .Classes(Theme.name Theme.FgDanger)
      .FontSize(12.0)
      .TextWrapping(TextWrapping.Wrap)
      .Text(
        membersStream
        |> Observable.map(fun current ->
          current.Error |> Option.defaultValue "")
        |> Observable.distinctUntilChanged
      )
      .IsVisible(
        membersStream
        |> Observable.map _.Error.IsSome
        |> Observable.distinctUntilChanged
      )

  let loadMore =
    Button()
      .Name("GuildMembersLoadMore")
      .Classes(Theme.name Theme.GhostButton)
      .HorizontalAlignment(HorizontalAlignment.Center)
      .Margin(Thickness(0.0, 8.0, 0.0, 8.0))
      .Content(
        TextBlock()
          .Classes(Theme.name Theme.Mono)
          .FontSize(11.0)
          .Text("LOAD MORE")
      )
      .IsVisible(
        membersStream
        |> Observable.map(fun current ->
          current.CurrentPage < current.LastPage
          && not current.Loading
          && current.Error.IsNone)
        |> Observable.distinctUntilChanged
      )
      .OnClickHandler(fun _ _ -> dispatch MembersMore)

  let drawerHeader =
    StackPanel()
      .Spacing(8.0)
      .Margin(Thickness(12.0))
      .Children(head, loading, empty, errorLine)

  let feed =
    (Feed.view {
      Header = ValueSome drawerHeader
      Items = rows
      KeyOf = fun item -> item.User.Id
      Row = fun item -> memberRow(props, dispatch, item)
      Footer = ValueSome loadMore
      HasMore = hasMore
      ScrollTo = ValueNone
      Ride = false
      Restore = ValueNone
      OnScroll = ValueNone
      OnRide = ValueNone
      OnNeedMore = ValueNone
    })
      .Name("GuildMembersRows")

  Border()
    .Name("GuildMembersPanel")
    .Classes(Theme.name Theme.CardBack)
    .IsVisible(isVisible)
    .Child(feed)

let view
  (props: Props<'env>)
  (model: IObservable<Model>)
  (dispatch: Dispatch<Msg>)
  : View =
  let busy = model |> Observable.map _.Busy |> Slices.share
  let now = model |> Observable.map _.Now |> Slices.share

  let inline slot(command: Commit -> unit) : ActionSlot voption =
    ValueSome { Command = command; Busy = busy }

  let actions =
    props.Session
    |> Option.map(fun session ->
      RowActions.create {
        Env = props.Env
        Session = session
        Now = now
        OfferBasicActions = false
        OnUpdated = CommitUpdated >> dispatch
        OnDeleted = CommitDeleted >> dispatch
        OnDialog = props.OnDialog
        Flyout = props.Flyout
      })

  let rowProps: RowProps = {
    OnEvent =
      fun event ->
        actions |> Option.iter(fun current -> current.Handle event)

        match event with
        | CommitCard.Opened commit -> dispatch(Opened commit)
        | CommitCard.ReplyToggled commit -> dispatch(ReplyRequested commit)
        | CommitCard.QuoteRequested commit -> dispatch(QuoteRequested commit)
        | CommitCard.PollChoiceChanged(commit, option, chosen) ->
          dispatch(PollChoiceChanged(commit, option, chosen))
        | _ -> ()
    OnOpenExternal = props.OnOpenExternal
    ViewerId = props.ViewerId
    ViewerOrgs =
      props.Session
      |> Option.map(fun session -> viewerOrgs session.Session)
      |> Option.defaultValue []
    Pasteis = model |> Observable.map _.Pasteis |> Slices.share
    Now = now
    PollChoices = model |> Observable.map _.PollChoices |> Slices.share
    Dense = true
    Images = props.Images
    Flyout = actions |> Option.map _.Flyout |> Option.defaultValue props.Flyout
    Pin = ValueNone
    Star = slot(fun commit -> dispatch(StarToggled commit))
    Stars = ValueNone
    Vote = slot(fun commit -> dispatch(PollVoteRequested commit))
    Pastel = slot(fun commit -> dispatch(PastelGiven commit))
    Menu =
      match actions with
      | Some current -> current.Menu
      | None -> ValueNone
    Translation =
      actions
      |> Option.map _.Translation
      |> Option.defaultValue(Observable.single(fun (_: Commit) -> ValueNone))
    Zone = props.Zone
  }

  let card = CommitCard.feedRow rowProps

  let viewerHandle =
    props.Session
    |> Option.map(fun session -> session.Session.User.Handle)
    |> Option.defaultValue ""

  let refused =
    TextBlock()
      .Name("GuildBoardRefused")
      .Classes(Theme.name Theme.Muted)
      .Margin(16.0)
      .Text("This guild is no longer available.")
      .IsVisible(
        model
        |> Observable.map _.Board.Refused
        |> Observable.distinctUntilChanged
      )

  let loading =
    TextBlock()
      .Name("GuildBoardLoading")
      .Classes(Theme.name Theme.Muted)
      .Margin(16.0)
      .Text("Loading the board…")
      .IsVisible(
        model
        |> Observable.map(fun current ->
          current.Board.Loading && current.Board.Commits.IsEmpty)
        |> Observable.distinctUntilChanged
      )

  let failed =
    StackPanel()
      .Name("GuildBoardFailed")
      .Margin(16.0)
      .Spacing(8.0)
      .IsVisible(
        model
        |> Observable.map(fun current ->
          current.Board.Failed && not current.Board.Loading)
        |> Observable.distinctUntilChanged
      )
      .Children(
        TextBlock()
          .Classes(Theme.name Theme.Muted)
          .Text("The board did not load."),
        Button()
          .Name("GuildBoardRetry")
          .Classes(Theme.name Theme.GhostButton)
          .HorizontalAlignment(HorizontalAlignment.Left)
          .Content("TRY AGAIN")
          .OnClickHandler(fun _ _ -> dispatch BoardLoad)
      )

  let empty =
    TextBlock()
      .Name("GuildBoardEmpty")
      .Classes(Theme.name Theme.Muted)
      .Margin(16.0)
      .Text($"No commits yet. Include #{props.Handle} in a commit.")
      .IsVisible(
        model
        |> Observable.map(fun current ->
          not current.Board.Loading
          && not current.Board.Refused
          && not current.Board.Failed
          && current.Board.Guild.IsSome
          && current.Board.Commits.IsEmpty
          && current.Board.Pinned.IsNone)
        |> Observable.distinctUntilChanged
      )

  let actionError =
    TextBlock()
      .Name("GuildBoardActionError")
      .Classes(Theme.name Theme.Muted)
      .Margin(16.0)
      .Text(
        model
        |> Observable.map(fun current ->
          current.Error |> Option.map describe |> Option.defaultValue "")
        |> Observable.distinctUntilChanged
      )
      .IsVisible(
        model
        |> Observable.map _.Error.IsSome
        |> Observable.distinctUntilChanged
      )

  let loadMore =
    Button()
      .Name("GuildBoardLoadMore")
      .Classes(Theme.name Theme.GhostButton)
      .Margin(16.0, 4.0, 16.0, 12.0)
      .HorizontalAlignment(HorizontalAlignment.Center)
      .Content("LOAD MORE")
      .OnClickHandler(fun _ _ -> dispatch BoardMore)
      .IsVisible(
        model
        |> Observable.map _.Board.HasMore
        |> Observable.distinctUntilChanged
      )

  let pinnedMarker() =
    StackPanel()
      .Orientation(Orientation.Horizontal)
      .Spacing(6.0)
      .VerticalAlignment(VerticalAlignment.Center)
      .Children(
        Icons.iconAt(Glyph.Pin, 12.0),
        TextBlock()
          .Classes(Theme.name Theme.Mono, Theme.name Theme.FgMuted)
          .FontSize(12.0)
          .Text("pinned to board")
      )

  let rowsOf
    (board: BoardState, readFrom: DateTimeOffset option, pinBusy: bool)
    : BoardRow list =
    let ordered = GuildBoard.ordered board

    let nonPinned =
      ordered
      |> List.choose(fun (node, pinned) -> if pinned then None else Some node)

    let firstRead =
      readFrom
      |> Option.bind(fun watermark ->
        GuildBoard.firstReadCommitId(nonPinned, watermark, viewerHandle))

    ordered
    |> List.collect(fun (node, pinned) ->
      if pinned then
        [ PinnedRow(node, board.CanModerate, pinBusy) ]
      else
        match firstRead with
        | Some targetId when nodeKey node = targetId -> [
            UnseenDivider
            PlainRow(node, board.CanModerate, pinBusy)
          ]
        | _ -> [ PlainRow(node, board.CanModerate, pinBusy) ])

  let row(item: BoardRow) : Control =
    if isNull(box item) then
      Panel()
    else
      match item with
      | PinnedRow(node, canModerate, pinBusy) ->
        let topBar: Control =
          match canModerate, node with
          | true, LiveCommit commit when Option.isNone commit.ParentId ->
            DockPanel()
              .Margin(16.0, 8.0, 16.0, 0.0)
              .LastChildFill(true)
              .Children(
                boardPinButton(
                  {
                    Commit = commit
                    Pinned = true
                    Busy = pinBusy
                  },
                  dispatch
                )
                  .DockRight(),
                pinnedMarker()
              )
          | _ -> pinnedMarker().Margin(16.0, 8.0, 16.0, 0.0)

        let parts: Control array = [|
          topBar
          match node with
          | LiveCommit commit when Option.isSome commit.ParentId ->
            replyParentBar(commit, dispatch)
          | _ -> ()
          card node
        |]

        StackPanel().Children(parts)
      | PlainRow(node, canModerate, pinBusy) ->
        match node with
        | LiveCommit commit when Option.isSome commit.ParentId ->
          StackPanel().Children(replyParentBar(commit, dispatch), card node)
        | LiveCommit commit when canModerate ->
          StackPanel()
            .Children(
              card node,
              StackPanel()
                .Orientation(Orientation.Horizontal)
                .HorizontalAlignment(HorizontalAlignment.Right)
                .Margin(16.0, 0.0, 16.0, 4.0)
                .Children(
                  boardPinButton(
                    {
                      Commit = commit
                      Pinned = false
                      Busy = pinBusy
                    },
                    dispatch
                  )
                )
            )
        | _ -> card node
      | UnseenDivider -> unseenDivider()

  let items =
    model
    |> Observable.map(fun current ->
      current.Board, current.ReadFrom, current.PinBusy.IsSome)
    |> Observable.distinctUntilChanged
    |> Observable.map rowsOf
    |> Observable.distinctUntilChanged
    |> Slices.share

  let center =
    Feed.view {
      Header =
        ValueSome(
          StackPanel()
            .Children(
              header(props, model, dispatch),
              refused,
              loading,
              failed,
              empty,
              actionError
            )
        )
      Items = items
      KeyOf = rowKey
      Row = row
      Footer = ValueSome loadMore
      HasMore =
        model
        |> Observable.map _.Board.HasMore
        |> Observable.distinctUntilChanged
      ScrollTo = ValueNone
      Ride = false
      Restore = ValueNone
      OnScroll = ValueNone
      OnRide = ValueNone
      OnNeedMore = ValueNone
    }

  {
    Center = center
    Members = membersDrawer(props, model, dispatch)
  }

let program(props: Props<'env>) =
  Program.mkProgram
    (fun () -> init props)
    (fun msg model -> update(props, msg, model))
    (view props)
  |> Program.withSubscription(subscribe props)
