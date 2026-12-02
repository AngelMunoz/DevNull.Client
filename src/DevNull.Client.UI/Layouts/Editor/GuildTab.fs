module DevNull.Client.Editor.GuildTab

open System
open System.Reactive.Disposables
open System.Reactive.Subjects
open Avalonia
open Avalonia.Controls
open Avalonia.Layout
open Avalonia.Media
open Avalonia.Threading
open NXUI.Extensions
open FSharp.Control.Reactive
open IcedTasks
open Microsoft.Extensions.Logging
open MVUish.Avalonia
open DevNull.Client
open DevNull.Client.AttachmentSources
open DevNull.Client.Components
open DevNull.Client.Components.AsyncImage
open DevNull.Client.Components.CommitCard
open DevNull.Client.Components.FeedParts
open DevNull.Client.Components.PageChrome
open DevNull.Client.Core.Api
open DevNull.Client.Core.ApiTypes
open DevNull.Client.Core.Capabilities
open DevNull.Client.Core.Http
open DevNull.Client.Env
open DevNull.Client.Errors
open DevNull.Client.Formatting
open DevNull.Client.GuildBoard
open DevNull.Client.ImageCache
open DevNull.Client.Profiles
open DevNull.Client.Remotes
open DevNull.Client.Stores
open DevNull.Client.TranslationCache
open DevNull.Client.UiClock
open DevNull.Client.UserSettingsStore

[<Struct>]
type Snapshot = {
  Guild: Guild option
  CanModerate: bool
  FetchedAt: DateTimeOffset option
}

type Props<'env
  when 'env :> IProvideClock
  and 'env :> IProvideNonceSource
  and 'env :> IProvideSigner
  and 'env :> IProvideHttp
  and 'env :> IProvideUiClock
  and 'env :> IProvideImageCache
  and 'env :> IProvideProfiles
  and 'env :> IProvideDispatcher
  and 'env :> IProvideRemotes
  and 'env :> IProvideTranslations
  and 'env :> IProvideUserSettings
  and 'env :> IProvideAttachmentSources
  and 'env :> IProvideLogging
  and 'env :> IProvideBrowser> = {
  Env: 'env
  Session: SignedInSession
  Handle: string
  Zone: Zone
  Now: unit -> DateTimeOffset
  Refresh: IObservable<unit>
  JoinedGuilds: JoinedGuildHooks
  Notice: IObservable<string option>
  OnSnapshot: Snapshot -> unit
  OnOpenThread: Commit -> unit
  OnReply: Commit -> unit
  OnQuote: Commit -> unit
  OnOpenRepo: string -> unit
  OnOpenOrg: string -> unit
  OnShared: User -> unit
  OnOpenGuild: string -> unit
  OnStage: string -> unit
  OnEditGuild: Guild -> unit
  OnClaimGuild: string -> unit
  OnReportGuild: string -> unit
}

let cardsProps(props: Props<'env>) : EditorCards.Props<'env> = {
  Env = props.Env
  Session = props.Session
  Zone = props.Zone
  Surface = EditorCards.Feed
  Now = props.Now
  OnOpenRepo = props.OnOpenRepo
  OnOpenOrg = props.OnOpenOrg
  OnShared = props.OnShared
  OnOpenGuild = props.OnOpenGuild
}

module State =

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
    Cards: EditorCards.State
    Now: DateTimeOffset
    FetchedAt: DateTimeOffset option
    Error: AppError option
    ReadFrom: DateTimeOffset option
    MarkedRead: bool
    MembershipBusy: bool
    MuteBusy: bool
    PinBusy: string option
    ActionError: string option
    Notice: string option
    Members: MembersState
  }

  type Msg =
    | BoardLoad
    | BoardMore
    | BoardArrived of page: int * Result<GuildBoard, AppError>
    | MarkReadDone of Result<unit, AppError>
    | JoinToggled
    | JoinDone of joining: bool * Result<unit, AppError>
    | MuteToggled
    | MuteDone of muting: bool * Result<unit, AppError>
    | MembersToggled
    | MembersClosed
    | MembersMore
    | MembersArrived of page: int * Result<GuildMembersPage, AppError>
    | MemberFollowToggled of User
    | MemberFollowDone of
      handle: string *
      following: bool *
      Result<unit, AppError>
    | BoardPinToggled of commit: Commit * pinning: bool
    | BoardPinDone of commit: Commit * pinning: bool * Result<unit, AppError>
    | NoticeChanged of string option
    | NoticeDismissed
    | RefreshRequested
    | Opened of Commit
    | CardMsg of EditorCards.Msg
    | ClockTicked of moment: DateTimeOffset

  let emptyMembers = {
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

  let snapshot(model: Model) : Snapshot = {
    Guild = model.Board.Guild
    CanModerate = model.Board.CanModerate
    FetchedAt = model.FetchedAt
  }

  let inline loggerOf(props: Props<'env>) =
    props.Env.LoggerFactory.CreateLogger "DevNull.Client.Editor.GuildTab"

  let showPage
    (props: Props<'env>, page: int)
    : Async<int * Result<GuildBoard, AppError>> = asyncEx {
    let! outcome =
      Guilds.show(
        props.Env,
        {
          KeyFile = props.Session.KeyFile
          Handle = props.Handle
          Page = page
        }
      )

    return page, outcome
  }

  let markBoardRead(props: Props<'env>) : Async<Result<unit, AppError>> =
    Guilds.markRead(
      props.Env,
      {
        KeyFile = props.Session.KeyFile
        Handle = props.Handle
      }
    )

  let toggleJoin
    (props: Props<'env>, joining: bool)
    : Async<bool * Result<unit, AppError>> = asyncEx {
    let request: Guilds.HandleRequest = {
      KeyFile = props.Session.KeyFile
      Handle = props.Handle
    }

    let! outcome =
      if joining then
        Guilds.join(props.Env, request)
      else
        Guilds.leave(props.Env, request)

    return joining, outcome
  }

  let toggleMute
    (props: Props<'env>, muting: bool)
    : Async<bool * Result<unit, AppError>> = asyncEx {
    let request: Guilds.HandleRequest = {
      KeyFile = props.Session.KeyFile
      Handle = props.Handle
    }

    let! outcome =
      if muting then
        Guilds.mute(props.Env, request)
      else
        Guilds.unmute(props.Env, request)

    return muting, outcome
  }

  let fetchMembers
    (props: Props<'env>, page: int)
    : Async<int * Result<GuildMembersPage, AppError>> = asyncEx {
    let! outcome =
      Guilds.members(
        props.Env,
        {
          KeyFile = props.Session.KeyFile
          Handle = props.Handle
          Page = page
        }
      )

    return page, outcome
  }

  let toggleMemberFollow
    (props: Props<'env>, user: User)
    : Async<string * bool * Result<unit, AppError>> = asyncEx {
    let following = user.IsFollowed <> Some true

    let request: Users.Request = {
      KeyFile = props.Session.KeyFile
      Username = user.Handle
    }

    let! outcome =
      if following then
        Users.follow(props.Env, request)
      else
        Users.unfollow(props.Env, request)

    return user.Handle, following, outcome
  }

  let toggleBoardPin
    (props: Props<'env>, commit: Commit, pinning: bool)
    : Async<Commit * bool * Result<unit, AppError>> = asyncEx {
    let request: Guilds.PinCommitRequest = {
      KeyFile = props.Session.KeyFile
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

  let announce(props: Props<'env>, model: Model) =
    Cmd.ofAction(fun () -> props.OnSnapshot(snapshot model))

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

  let init(props: Props<'env>) : Model * Cmd<Msg> =
    let model = {
      Board = GuildBoard.load GuildBoard.empty
      Cards = EditorCards.initial(cardsProps props)
      Now = props.Now()
      FetchedAt = None
      Error = None
      ReadFrom = props.JoinedGuilds.ReadFrom props.Handle
      MarkedRead = false
      MembershipBusy = false
      MuteBusy = false
      PinBusy = None
      ActionError = None
      Notice = None
      Members = emptyMembers
    }

    model,
    Cmd.batch [
      Cmd.OfAsync.perform showPage (props, 1) BoardArrived
      announce(props, model)
    ]

  let update(props: Props<'env>, msg: Msg, model: Model) : Model * Cmd<Msg> =
    match msg with
    | BoardLoad ->
      {
        model with
            Board = GuildBoard.load model.Board
            ActionError = None
      },
      Cmd.OfAsync.perform showPage (props, 1) BoardArrived
    | BoardMore ->
      let next = GuildBoard.more model.Board

      let cmd =
        match next.Wanted with
        | ValueSome page when next.Wanted <> model.Board.Wanted ->
          Cmd.OfAsync.perform showPage (props, page) BoardArrived
        | _ -> Cmd.none

      { model with Board = next }, cmd
    | BoardArrived(page, outcome) ->
      let wasWanted = model.Board.Wanted = ValueSome page

      match outcome with
      | Ok _ -> ()
      | Error error ->
        (loggerOf props)
          .LogWarning(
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
          |> Option.orElseWith(fun () ->
            props.JoinedGuilds.ReadFrom props.Handle)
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

      landed, Cmd.batch [ announce(props, landed); markCmd ]
    | MarkReadDone(Ok()) -> model, Cmd.none
    | MarkReadDone(Error error) ->
      (loggerOf props)
        .LogWarning(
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
      Cmd.batch [
        announce(props, next)
        Cmd.ofAction props.JoinedGuilds.Refresh
      ]
    | JoinDone(_, Error error) ->
      (loggerOf props)
        .LogWarning(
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
      | Some guild when guild.IsJoined && not model.MuteBusy ->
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
      Cmd.batch [
        announce(props, next)
        Cmd.ofAction props.JoinedGuilds.Refresh
      ]
    | MuteDone(_, Error error) ->
      (loggerOf props)
        .LogWarning(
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
    | MembersToggled ->
      if model.Members.Open then
        {
          model with
              Members = { model.Members with Open = false }
        },
        Cmd.none
      else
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
        Cmd.OfAsync.perform fetchMembers (props, 1) MembersArrived
    | MembersClosed ->
      {
        model with
            Members = { model.Members with Open = false }
      },
      Cmd.none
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
      (loggerOf props)
        .LogWarning(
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
        (loggerOf props)
          .LogWarning(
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
      (loggerOf props)
        .LogWarning(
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
    | NoticeChanged notice -> { model with Notice = notice }, Cmd.none
    | NoticeDismissed -> { model with Notice = None }, Cmd.none
    | RefreshRequested ->
      {
        model with
            Board = GuildBoard.load model.Board
      },
      Cmd.OfAsync.perform showPage (props, 1) BoardArrived
    | Opened commit -> model, Cmd.ofAction(fun () -> props.OnOpenThread commit)
    | CardMsg msg ->
      let cards, cmd, effects =
        EditorCards.update(cardsProps props, msg, model.Cards)

      let next =
        effects
        |> List.fold
          (fun (current: Model) effect ->
            match effect with
            | EditorCards.CommitChanged updated -> {
                current with
                    Board = replaceNode(updated, current.Board)
              }
            | EditorCards.CommitDeleted commitId ->
              deleteNode(commitId, current)
            | EditorCards.PinChanged _ -> current
            | EditorCards.Failed error -> { current with Error = Some error })
          { model with Cards = cards }

      next, EditorCards.mapCmd(CardMsg, cmd)
    | ClockTicked moment -> { model with Now = moment }, Cmd.none

  let subscribe(props: Props<'env>, _: Model) : Sub<Msg> =
    [
      Sub.fromObservable
        "clock"
        (props.Env.UiClock.Minute |> Observable.map ClockTicked)

      Sub.fromObservable
        "card-clock"
        (props.Env.UiClock.Minute
         |> Observable.map(fun tick -> CardMsg(EditorCards.ClockTicked tick)))

      Sub.fromObservable
        "refresh"
        (props.Refresh |> Observable.map(fun () -> RefreshRequested))

      Sub.fromObservable "notice" (props.Notice |> Observable.map NoticeChanged)
    ]
    |> Sub.batch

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
          Cache = props.Env.ImageCache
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

let inline metaLine(guild: Guild) : string =
  let kind =
    if guild.IsPaused then
      "Public guild · Paused"
    else
      "Public guild"

  $"#{guild.Handle} · {kind} · {shortCount guild.MemberCount} members"

[<Struct>]
type ActionButtonArgs = {
  Name: string
  Label: string
  Enabled: bool
  OnClick: unit -> unit
}

let inline actionButton(args: ActionButtonArgs) : Control =
  Button()
    .Name(args.Name)
    .Classes(Theme.name Theme.GhostButton)
    .Padding(Thickness(8.0, 4.0))
    .IsEnabled(args.Enabled)
    .Content(
      TextBlock().Classes(Theme.name Theme.Mono).FontSize(11.0).Text(args.Label)
    )
    .OnClickHandler(fun _ _ -> args.OnClick())

let headerBody
  (props: Props<'env>, current: State.Model, dispatch: Dispatch<State.Msg>)
  : Control =
  match current.Board.Guild with
  | None -> Panel()
  | Some found ->
    let actions: Control array = [|
      if not found.IsPaused then
        Button()
          .Name("GuildTabStage")
          .Classes(Theme.name Theme.GhostButton)
          .Padding(Thickness(8.0, 4.0))
          .Content(
            TextBlock()
              .Classes(Theme.name Theme.Mono, Theme.name Theme.FgAccent)
              .FontSize(11.0)
              .Text($"STAGE → #{props.Handle}")
          )
          .OnClickHandler(fun _ _ -> props.OnStage props.Handle)

      actionButton {
        Name = "GuildTabJoin"
        Label = if found.IsJoined then "LEAVE" else "JOIN"
        Enabled = not current.MembershipBusy
        OnClick = fun () -> dispatch State.JoinToggled
      }

      if found.IsJoined then
        actionButton {
          Name = "GuildTabMute"
          Label = if found.IsMuted then "UNMUTE" else "MUTE"
          Enabled = not current.MuteBusy
          OnClick = fun () -> dispatch State.MuteToggled
        }

      actionButton {
        Name = "GuildTabMembers"
        Label = $"MEMBERS ({shortCount found.MemberCount})"
        Enabled = true
        OnClick = fun () -> dispatch State.MembersToggled
      }

      if not current.Board.CanModerate then
        actionButton {
          Name = "GuildTabReport"
          Label = "REPORT"
          Enabled = true
          OnClick = fun () -> props.OnReportGuild found.Handle
        }

      if current.Board.CanModerate then
        actionButton {
          Name = "GuildTabEdit"
          Label = "EDIT"
          Enabled = true
          OnClick = fun () -> props.OnEditGuild found
        }

      if found.IsPaused then
        actionButton {
          Name = "GuildTabClaim"
          Label = "CLAIM"
          Enabled = true
          OnClick = fun () -> props.OnClaimGuild found.Handle
        }
    |]

    let actionBar =
      WrapPanel()
        .Orientation(Orientation.Horizontal)
        .ItemSpacing(6.0)
        .LineSpacing(4.0)
        .Children(actions)

    let details: Control array = [|
      StackPanel()
        .Orientation(Orientation.Horizontal)
        .Spacing(10.0)
        .Children(
          markOf(props, found),
          TextBlock()
            .Classes(Theme.name Theme.Subtitle)
            .VerticalAlignment(VerticalAlignment.Center)
            .Text(found.Name)
        )
      TextBlock()
        .Classes(Theme.name Theme.Mono, Theme.name Theme.FgMuted)
        .FontSize(12.0)
        .TextTrimming(TextTrimming.CharacterEllipsis)
        .Text(metaLine found)
      match found.Description with
      | Some text ->
        TextBlock()
          .Classes(Theme.name Theme.Muted)
          .FontSize(12.0)
          .TextWrapping(TextWrapping.Wrap)
          .Text(text)
      | None -> ()
      if found.IsPaused then
        TextBlock()
          .Name("GuildTabPaused")
          .Classes(Theme.name Theme.Muted)
          .FontSize(12.0)
          .TextWrapping(TextWrapping.Wrap)
          .Text(
            "This guild is paused until it has a moderator. Its board and members are preserved."
          )
      actionBar
      match current.ActionError with
      | Some message ->
        TextBlock()
          .Name("GuildTabActionError")
          .Classes(Theme.name Theme.Mono, Theme.name Theme.FgDanger)
          .FontSize(12.0)
          .TextWrapping(TextWrapping.Wrap)
          .Text(message)
      | None -> ()
      match current.Notice with
      | Some message ->
        Border()
          .Name("GuildTabNotice")
          .Classes(Theme.name Theme.SurfaceBack, Theme.name Theme.Hairline)
          .BorderThickness(Thickness(1.0))
          .CornerRadius(CornerRadius 4.0)
          .Padding(Thickness(10.0, 6.0))
          .Child(
            DockPanel()
              .LastChildFill(true)
              .Children(
                Button()
                  .Name("GuildTabNoticeDismiss")
                  .Classes(Theme.name Theme.GhostButton)
                  .Padding(Thickness(4.0, 0.0))
                  .Content(TextBlock().Text("×"))
                  .OnClickHandler(fun _ _ -> dispatch State.NoticeDismissed)
                  .DockRight(),
                TextBlock()
                  .Classes(Theme.name Theme.Mono, Theme.name Theme.FgAccent)
                  .FontSize(12.0)
                  .TextWrapping(TextWrapping.Wrap)
                  .VerticalAlignment(VerticalAlignment.Center)
                  .Text(message)
              )
          )
      | None -> ()
    |]

    Border()
      .Name("GuildTabHead")
      .Classes(Theme.name Theme.Hairline)
      .BorderThickness(Thickness(0.0, 0.0, 0.0, 1.0))
      .Padding(Thickness(16.0, 10.0, 16.0, 10.0))
      .Child(StackPanel().Spacing(6.0).Children(details))

let header
  (
    props: Props<'env>,
    model: IObservable<State.Model>,
    dispatch: Dispatch<State.Msg>
  ) : Control =
  ContentControl()
    .Content(
      rebuildOn(
        model,
        (fun current ->
          current.Board.Guild,
          current.Board.CanModerate,
          current.MembershipBusy,
          current.MuteBusy,
          current.ActionError,
          current.Notice),
        fun current -> headerBody(props, current, dispatch)
      )
      |> _.ToBinding()
    )

[<Struct>]
type MemberRowItem = {
  User: User
  IsModerator: bool
  FollowBusy: bool
}

let memberRow
  (props: Props<'env>, item: MemberRowItem, dispatch: Dispatch<State.Msg>)
  : Control =
  let user = item.User

  let nameParts: Control array = [|
    TextBlock()
      .Classes(Theme.name Theme.Subtitle)
      .VerticalAlignment(VerticalAlignment.Center)
      .TextTrimming(TextTrimming.CharacterEllipsis)
      .Text(user.Name)
    if item.IsModerator then
      TextBlock()
        .Name($"GuildMemberMod-{user.Handle}")
        .Classes(Theme.name Theme.Mono, Theme.name Theme.FgAccent)
        .FontSize(11.0)
        .VerticalAlignment(VerticalAlignment.Center)
        .Text("MOD")
  |]

  let identity =
    Button()
      .Name($"GuildMember-{user.Handle}")
      .Classes(Theme.name Theme.NavItem)
      .HorizontalAlignment(HorizontalAlignment.Stretch)
      .HorizontalContentAlignment(HorizontalAlignment.Left)
      .Content(
        StackPanel()
          .Orientation(Orientation.Horizontal)
          .Spacing(8.0)
          .Children(
            Avatar.view {
              Name = user.Name
              Url = user.AvatarUrl
              Lane = user.Lane
              Size = 28.0
              Cache = props.Env.ImageCache
              Square = false
              Viewable = false
            },
            StackPanel()
              .VerticalAlignment(VerticalAlignment.Center)
              .Spacing(1.0)
              .Children(
                StackPanel()
                  .Orientation(Orientation.Horizontal)
                  .Spacing(6.0)
                  .Children(nameParts),
                ProfileCard.laneHandle(user.Lane, user.Handle)
              )
          )
      )
      .OnClickHandler(fun _ _ -> props.OnOpenRepo user.Handle)

  let trailing: Control =
    if user.Id = props.Session.Session.User.Id then
      Panel()
    else
      let label =
        if user.IsFollowed = Some true then
          "FOLLOWING"
        else
          "FOLLOW"

      Button()
        .Name($"GuildMemberFollow-{user.Handle}")
        .Classes(Theme.name Theme.GhostButton)
        .Padding(Thickness(8.0, 4.0))
        .VerticalAlignment(VerticalAlignment.Center)
        .IsEnabled(not item.FollowBusy)
        .Content(
          TextBlock().Classes(Theme.name Theme.Mono).FontSize(11.0).Text(label)
        )
        .OnClickHandler(fun _ args ->
          args.Handled <- true
          dispatch(State.MemberFollowToggled user))

  Grid(ColumnDefinitions = ColumnDefinitions "*,Auto")
    .Margin(Thickness(0.0, 2.0))
    .Children(identity.Column(0), trailing.Column(1))

let membersSection
  (
    props: Props<'env>,
    model: IObservable<State.Model>,
    dispatch: Dispatch<State.Msg>
  ) : Control =
  let members =
    model |> Observable.map _.Members |> Slices.gateByRef |> Slices.share

  let bar =
    DockPanel()
      .LastChildFill(true)
      .Children(
        Button()
          .Name("GuildTabMembersClose")
          .Classes(Theme.name Theme.GhostButton)
          .Padding(Thickness(4.0, 0.0))
          .Content(TextBlock().Text("×"))
          .OnClickHandler(fun _ _ -> dispatch State.MembersClosed)
          .DockRight(),
        TextBlock()
          .Name("GuildTabMembersHead")
          .Classes(Theme.name Theme.Mono, Theme.name Theme.FgMuted)
          .FontSize(12.0)
          .VerticalAlignment(VerticalAlignment.Center)
          .Text(
            members
            |> Observable.map(fun current ->
              $"MEMBERS · #{props.Handle} · {shortCount current.Total}")
            |> Observable.distinctUntilChanged
          )
      )

  let loading =
    TextBlock()
      .Name("GuildTabMembersLoading")
      .Classes(Theme.name Theme.Mono, Theme.name Theme.FgMuted)
      .FontSize(12.0)
      .Text("Reading members…")
      .IsVisible(
        members
        |> Observable.map(fun current ->
          current.Loading && current.Items.IsEmpty)
        |> Observable.distinctUntilChanged
      )

  let errorLine =
    TextBlock()
      .Name("GuildTabMembersError")
      .Classes(Theme.name Theme.Mono, Theme.name Theme.FgDanger)
      .FontSize(12.0)
      .TextWrapping(TextWrapping.Wrap)
      .Text(
        members
        |> Observable.map(fun current ->
          current.Error |> Option.defaultValue "")
        |> Observable.distinctUntilChanged
      )
      .IsVisible(
        members
        |> Observable.map _.Error.IsSome
        |> Observable.distinctUntilChanged
      )

  let hasMore =
    members
    |> Observable.map(fun current -> current.CurrentPage < current.LastPage)
    |> Observable.distinctUntilChanged
    |> Slices.share

  let loadMore =
    Button()
      .Name("GuildTabMembersMore")
      .Classes(Theme.name Theme.GhostButton)
      .HorizontalAlignment(HorizontalAlignment.Center)
      .Margin(Thickness(0.0, 6.0, 0.0, 4.0))
      .Content(
        TextBlock()
          .Classes(Theme.name Theme.Mono)
          .FontSize(11.0)
          .Text("LOAD MORE")
      )
      .IsVisible(
        members
        |> Observable.map(fun current ->
          current.CurrentPage < current.LastPage
          && not current.Loading
          && current.Error.IsNone)
        |> Observable.distinctUntilChanged
      )
      .OnClickHandler(fun _ _ -> dispatch State.MembersMore)

  let rows =
    members
    |> Observable.map(fun current ->
      current.Items
      |> List.map(fun user -> {
        User = user
        IsModerator = current.ModeratorId = Some user.Id
        FollowBusy = current.FollowBusy.Contains user.Handle
      }))
    |> Observable.distinctUntilChanged

  let feed =
    (Feed.view {
      Header = ValueNone
      Items = rows
      KeyOf = fun item -> item.User.Id
      Row = fun item -> memberRow(props, item, dispatch)
      Footer = ValueSome loadMore
      HasMore = hasMore
      ScrollTo = ValueNone
      Ride = false
      Restore = ValueNone
      OnScroll = ValueNone
      OnRide = ValueNone
      OnNeedMore = ValueNone
    })
      .MaxHeight(320.0)

  Border()
    .Name("GuildTabMembersSection")
    .Classes(Theme.name Theme.Hairline)
    .BorderThickness(Thickness(0.0, 0.0, 0.0, 1.0))
    .Padding(Thickness(16.0, 8.0, 16.0, 8.0))
    .IsVisible(
      members |> Observable.map _.Open |> Observable.distinctUntilChanged
    )
    .Child(StackPanel().Spacing(6.0).Children(bar, loading, errorLine, feed))

type BoardRow =
  | Pinned of node: CommitNode * canModerate: bool * pinBusy: bool
  | Plain of node: CommitNode * canModerate: bool * pinBusy: bool
  | UnseenDivider

let inline rowKey(row: BoardRow) : string =
  match row with
  | Pinned(node, _, _) -> "pinned:" + nodeKey node
  | Plain(node, _, _) -> nodeKey node
  | UnseenDivider -> "unseen-divider"

let excerptOf(text: string) : string =
  let compact =
    text.Replace("\r", " ").Replace("\n", " ").Replace("\t", " ").Trim()

  if compact.Length <= 72 then
    compact
  else
    compact.Substring(0, 71).TrimEnd() + "…"

let replyBar(props: Props<'env>, commit: Commit) : Control =
  let openThread =
    Button()
      .Name($"GuildTabOpenThread-{commit.Id}")
      .Classes(Theme.name Theme.GhostButton)
      .Padding(Thickness(6.0, 2.0))
      .Content(
        TextBlock()
          .Classes(Theme.name Theme.Mono, Theme.name Theme.FgAccent)
          .FontSize(11.0)
          .Text("OPEN THREAD →")
      )
      .OnClickHandler(fun _ args ->
        args.Handled <- true
        props.OnOpenThread commit)

  let context: Control =
    match commit.Parent with
    | Some(LiveCommit parent) ->
      let excerpt = excerptOf parent.Body
      let handle = Author.handle parent.Author

      let line =
        if String.IsNullOrEmpty excerpt then
          $"// reply to @{handle}"
        else
          $"// reply to @{handle}: {excerpt}"

      Button()
        .Name($"GuildTabReplyParent-{commit.Id}")
        .Classes(Theme.name Theme.GhostButton)
        .Padding(Thickness(0.0, 2.0))
        .HorizontalContentAlignment(HorizontalAlignment.Left)
        .Content(
          TextBlock()
            .Classes(Theme.name Theme.Mono, Theme.name Theme.FgMuted)
            .FontSize(11.0)
            .TextTrimming(TextTrimming.CharacterEllipsis)
            .Text(line)
        )
        .OnClickHandler(fun _ args ->
          args.Handled <- true
          props.OnOpenThread parent)
    | _ ->
      TextBlock()
        .Name($"GuildTabReplyDeleted-{commit.Id}")
        .Classes(Theme.name Theme.Mono, Theme.name Theme.FgMuted)
        .FontSize(11.0)
        .VerticalAlignment(VerticalAlignment.Center)
        .Text("// reply to [deleted commit]")

  DockPanel()
    .Margin(Thickness(16.0, 8.0, 16.0, 0.0))
    .LastChildFill(true)
    .Children(openThread.DockRight(), context)

[<Struct>]
type PinButtonArgs = {
  Commit: Commit
  Pinned: bool
  Busy: bool
}

let boardPinButton
  (args: PinButtonArgs, dispatch: Dispatch<State.Msg>)
  : Control =
  Button()
    .Name($"GuildTabPin-{args.Commit.Id}")
    .Classes(Theme.name Theme.GhostButton)
    .Padding(Thickness(8.0, 2.0))
    .IsEnabled(not args.Busy)
    .Content(
      TextBlock()
        .Classes(Theme.name Theme.Mono, Theme.name Theme.FgMuted)
        .FontSize(11.0)
        .Text(if args.Pinned then "UNPIN" else "PIN")
    )
    .OnClickHandler(fun _ eventArgs ->
      eventArgs.Handled <- true
      dispatch(State.BoardPinToggled(args.Commit, not args.Pinned)))

let unseenDivider() : Control =
  let rule =
    Border()
      .Height(1.0)
      .VerticalAlignment(VerticalAlignment.Center)
      .Classes(Theme.name Theme.AccentBack)
      .Opacity(0.45)

  let label =
    TextBlock()
      .Classes(Theme.name Theme.Mono, Theme.name Theme.FgAccent)
      .FontSize(11.0)
      .Margin(Thickness(0.0, 0.0, 10.0, 0.0))
      .VerticalAlignment(VerticalAlignment.Center)
      .Text("// NEW SINCE LAST VISIT")

  Grid(ColumnDefinitions = ColumnDefinitions "Auto,*")
    .Name("GuildTabUnseenDivider")
    .Margin(Thickness(16.0, 10.0, 16.0, 10.0))
    .Children(label.Column(0), rule.Column(1))

[<Struct>]
type RowsArgs = {
  Board: BoardState
  ReadFrom: DateTimeOffset option
  PinBusy: bool
  ViewerHandle: string
}

let rowsOf(args: RowsArgs) : BoardRow list =
  let ordered = GuildBoard.ordered args.Board

  let nonPinned =
    ordered
    |> List.choose(fun (node, pinned) -> if pinned then None else Some node)

  let firstRead =
    args.ReadFrom
    |> Option.bind(fun watermark ->
      GuildBoard.firstReadCommitId(nonPinned, watermark, args.ViewerHandle))

  ordered
  |> List.collect(fun (node, pinned) ->
    if pinned then
      [ Pinned(node, args.Board.CanModerate, args.PinBusy) ]
    else
      match firstRead with
      | Some targetId when nodeKey node = targetId -> [
          UnseenDivider
          Plain(node, args.Board.CanModerate, args.PinBusy)
        ]
      | _ -> [ Plain(node, args.Board.CanModerate, args.PinBusy) ])

let cardWithContext
  (props: Props<'env>, rowProps: CommitCard.RowProps, node: CommitNode)
  : Control =
  match node with
  | LiveCommit commit when Option.isSome commit.ParentId ->
    StackPanel().Children(replyBar(props, commit), feedRow rowProps node)
  | _ -> feedRow rowProps node

let view
  (
    props: Props<'env>,
    model: IObservable<State.Model>,
    dispatch: Dispatch<State.Msg>
  ) : Control =
  let cards = model |> Observable.map _.Cards |> Slices.share

  let cardDispatch msg = dispatch(State.CardMsg msg)

  let fallback =
    function
    | Opened commit -> dispatch(State.Opened commit)
    | ReplyToggled commit -> props.OnReply commit
    | QuoteRequested commit -> props.OnQuote commit
    | MoreRepliesRequested commit -> props.OnOpenThread commit
    | _ -> ()

  let rowProps =
    EditorCards.row {
      Props = cardsProps props
      State = cards
      Dispatch = cardDispatch
      OnEvent = EditorCards.event(cardDispatch, fallback)
    }

  let refused =
    TextBlock()
      .Name("GuildTabRefused")
      .Classes(Theme.name Theme.Muted)
      .Margin(16.0)
      .Text("Guilds are not available on this server.")
      .IsVisible(
        model
        |> Observable.map _.Board.Refused
        |> Observable.distinctUntilChanged
      )

  let failed =
    StackPanel()
      .Spacing(8.0)
      .Margin(16.0)
      .Children(
        TextBlock()
          .Name("GuildTabFailed")
          .Classes(Theme.name Theme.Muted)
          .Text("The board did not load."),
        Button()
          .Name("GuildTabRetry")
          .Classes(Theme.name Theme.GhostButton)
          .Content("RETRY")
          .OnClickHandler(fun _ _ -> dispatch State.BoardLoad)
      )
      .IsVisible(
        model
        |> Observable.map _.Board.Failed
        |> Observable.distinctUntilChanged
      )

  let empty =
    TextBlock()
      .Name("GuildTabEmpty")
      .Classes(Theme.name Theme.Muted)
      .Margin(16.0)
      .Text("No commits on this board yet.")
      .IsVisible(
        model
        |> Observable.map(fun current ->
          not current.Board.Loading
          && not current.Board.Refused
          && not current.Board.Failed
          && current.Board.Guild.IsSome
          && GuildBoard.ordered current.Board |> List.isEmpty)
        |> Observable.distinctUntilChanged
      )

  let actionError = errorPanel(model |> Observable.map _.Error)

  let loadMore =
    Button()
      .Name("GuildTabMore")
      .Classes(Theme.name Theme.GhostButton)
      .HorizontalAlignment(HorizontalAlignment.Center)
      .Margin(16.0)
      .Content("LOAD MORE")
      .OnClickHandler(fun _ _ -> dispatch State.BoardMore)
      .IsVisible(
        model
        |> Observable.map _.Board.HasMore
        |> Observable.distinctUntilChanged
      )

  let viewerHandle = props.Session.Session.User.Handle

  let items =
    model
    |> Observable.map(fun current ->
      current.Board, current.ReadFrom, current.PinBusy.IsSome)
    |> Observable.distinctUntilChanged
    |> Observable.map(fun (board, readFrom, pinBusy) ->
      rowsOf {
        Board = board
        ReadFrom = readFrom
        PinBusy = pinBusy
        ViewerHandle = viewerHandle
      })
    |> Observable.distinctUntilChanged
    |> Slices.share

  let renderRow(row: BoardRow) : Control =
    match row with
    | Pinned(node, canModerate, pinBusy) ->
      let marker =
        TextBlock()
          .Classes(Theme.name Theme.Mono, Theme.name Theme.FgMuted)
          .FontSize(11.0)
          .VerticalAlignment(VerticalAlignment.Center)
          .Text("PINNED")

      let topBar: Control =
        match canModerate, node with
        | true, LiveCommit commit when Option.isNone commit.ParentId ->
          DockPanel()
            .Margin(Thickness(16.0, 8.0, 16.0, 0.0))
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
              marker
            )
        | _ -> marker.Margin(Thickness(16.0, 8.0, 0.0, 0.0))

      StackPanel()
        .Spacing(4.0)
        .Children(topBar, cardWithContext(props, rowProps, node))
    | Plain(node, canModerate, pinBusy) ->
      match canModerate, node with
      | true, LiveCommit commit when Option.isNone commit.ParentId ->
        StackPanel()
          .Children(
            feedRow rowProps node,
            StackPanel()
              .Orientation(Orientation.Horizontal)
              .HorizontalAlignment(HorizontalAlignment.Right)
              .Margin(Thickness(16.0, 0.0, 16.0, 4.0))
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
      | _ -> cardWithContext(props, rowProps, node)
    | UnseenDivider -> unseenDivider()

  let feed =
    Feed.view {
      Header =
        ValueSome(
          StackPanel()
            .Children(
              header(props, model, dispatch),
              membersSection(props, model, dispatch),
              refused,
              failed,
              empty,
              actionError
            )
        )
      Items = items
      KeyOf = rowKey
      Row = renderRow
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

  Grid()
    .Name($"EditorGuildTab-{props.Handle}")
    .Children(feed, EditorCards.layer(cardsProps props, cards, cardDispatch))

let program(props: Props<'env>) =
  Program.mkProgram
    (fun () -> State.init props)
    (fun msg model -> State.update(props, msg, model))
    (fun model dispatch -> view(props, model, dispatch))
  |> Program.withSubscription(fun model -> State.subscribe(props, model))

module Live =

  let count = new BehaviorSubject<int>(0)

  let started() = count.OnNext(count.Value + 1)

  let stopped() = count.OnNext(max 0 (count.Value - 1))

  let current() = count.Value

  let observe = count :> IObservable<int>

let mount(dispatcher: IDispatcher, props: Props<'env>) =
  let view, handle = DevNull.Client.Programs.runPage(dispatcher, program props)

  Live.started()

  let once = new BooleanDisposable()

  let lifetime =
    Disposable.Create(fun () ->
      if not once.IsDisposed then
        once.Dispose()
        handle.Dispose()
        Live.stopped())

  view, lifetime
