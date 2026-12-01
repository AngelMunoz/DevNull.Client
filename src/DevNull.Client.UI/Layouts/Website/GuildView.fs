module DevNull.Client.Layout.Website.GuildView

open System
open Avalonia
open Avalonia.Controls
open Avalonia.Controls.Primitives
open Avalonia.Layout
open Avalonia.Media
open NXUI.Extensions
open FSharp.Control.Reactive
open IcedTasks
open MVUish.Avalonia
open Navs
open DevNull.Client
open DevNull.Client.AttachmentSources
open DevNull.Client.Components
open DevNull.Client.Components.AsyncImage
open DevNull.Client.Components.CommitCard
open DevNull.Client.Components.Composer
open DevNull.Client.Components.DialogChrome
open DevNull.Client.Components.Feed
open DevNull.Client.Components.GuildFormDialog
open DevNull.Client.Core.Api
open DevNull.Client.Core.ApiTypes
open DevNull.Client.Core.Capabilities
open DevNull.Client.Core.Http
open DevNull.Client.Core.Types
open DevNull.Client.Env
open DevNull.Client.Errors
open DevNull.Client.Formatting
open DevNull.Client.GuildBoard
open DevNull.Client.Icons
open DevNull.Client.ImageCache
open DevNull.Client.Navigation
open DevNull.Client.Programs
open DevNull.Client.Profiles
open DevNull.Client.Stores
open DevNull.Client.Theme
open DevNull.Client.UiClock
open DevNull.Client.UserSettingsStore
open Microsoft.Extensions.Logging

[<Struct>]
type JoinedGuildHooks = {
  ReadFrom: string -> DateTimeOffset option
  ClearMissed: string -> unit
  Refresh: unit -> unit
}

type Props<'env
  when 'env :> IProvideClock
  and 'env :> IProvideNonceSource
  and 'env :> IProvideSigner
  and 'env :> IProvideHttp
  and 'env :> IProvideDispatcher
  and 'env :> IProvideSession
  and 'env :> IProvideUiClock
  and 'env :> IProvideImageCache
  and 'env :> IProvideAttachmentSources
  and 'env :> IProvideProfiles
  and 'env :> IProvideUserSettings
  and 'env :> IProvideBrowser
  and 'env :> IProvideLogging> = {
  Env: 'env
  Session: SignedInSession
  Handle: string
  Nav: INavigable
  JoinedGuilds: JoinedGuildHooks
}

module State =

  /// The form the page holds open, whole: the claim of this paused
  /// guild by its handle, or the edit of it by its moderator. The
  /// header builds the mode where the click happens, so the dialog
  /// reads it at once on the open edge.
  type FormOpen = GuildFormDialog.FormMode

  type ReportState = {
    Open: bool
    Text: string
    Busy: bool
    Error: string option
    Submitted: bool
  }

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
    ReadFrom: DateTimeOffset option
    MarkedRead: bool
    MembershipBusy: bool
    MuteBusy: bool
    PinBusy: string option
    ActionError: string option
    Report: ReportState
    Members: MembersState
    Form: FormOpen voption
    Notice: string option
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
    | ReportOpened
    | ReportClosed
    | ReportTextChanged of string
    | ReportSubmit
    | ReportDone of Result<unit, AppError>
    | MembersOpened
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
    | FormOpened of mode: FormOpen
    | FormClosed
    | FormSaved
    | FormPending of message: string
    | ClockTicked of moment: DateTimeOffset

  let emptyReport = {
    Open = false
    Text = ""
    Busy = false
    Error = None
    Submitted = false
  }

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

  let showPage(props: Props<'env>, page: int) =
    Guilds.show(
      props.Env,
      {
        KeyFile = props.Session.KeyFile
        Handle = props.Handle
        Page = page
      }
    )

  let markBoardRead(props: Props<'env>) =
    Guilds.markRead(
      props.Env,
      {
        KeyFile = props.Session.KeyFile
        Handle = props.Handle
      }
    )

  let toggleJoin(props: Props<'env>, joining: bool) = asyncEx {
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

  let toggleMute(props: Props<'env>, muting: bool) = asyncEx {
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

  let sendReport(props: Props<'env>, details: GuildReportDetails) =
    Guilds.report(
      props.Env,
      {
        KeyFile = props.Session.KeyFile
        Handle = props.Handle
        Details = details
      }
    )

  let fetchMembers(props: Props<'env>, page: int) = asyncEx {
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

  let toggleMemberFollow(props: Props<'env>, user: User) = asyncEx {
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

  let toggleBoardPin(props: Props<'env>, commit: Commit, pinning: bool) =
    asyncEx {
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

  let init (props: Props<'env>) () : Model * Cmd<Msg> =
    {
      Board = GuildBoard.load GuildBoard.empty
      Now = DateTimeOffset.UtcNow
      ReadFrom = props.JoinedGuilds.ReadFrom props.Handle
      MarkedRead = false
      MembershipBusy = false
      MuteBusy = false
      PinBusy = None
      ActionError = None
      Report = emptyReport
      Members = emptyMembers
      Form = ValueNone
      Notice = None
    },
    Cmd.OfAsync.perform showPage (props, 1) (fun outcome ->
      BoardArrived(1, outcome))

  let loggerOf(props: Props<'env>) =
    props.Env.LoggerFactory.CreateLogger
      "DevNull.Client.Layout.Website.GuildView"

  let updateCore
    (log: ILogger, props: Props<'env>)
    msg
    (model: Model)
    : Model * Cmd<Msg> =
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
        log.LogWarning(
          "The board page {Page} of {Handle} did not arrive: {Error}",
          page,
          props.Handle,
          bounded 300 (describe error)
        )

      let nextBoard = GuildBoard.arrived(model.Board, page, outcome)

      let shouldMark =
        wasWanted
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

      let cmd =
        if shouldMark then
          Cmd.batch [
            Cmd.ofAction(fun () -> props.JoinedGuilds.ClearMissed props.Handle)
            Cmd.OfAsync.perform markBoardRead props MarkReadDone
          ]
        else
          Cmd.none

      {
        model with
            Board = nextBoard
            ReadFrom = readFrom
            MarkedRead = model.MarkedRead || shouldMark
      },
      cmd
    | MarkReadDone(Ok()) -> model, Cmd.none
    | MarkReadDone(Error error) ->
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
      let nextBoard = GuildBoard.withJoined(model.Board, joining)

      {
        model with
            Board = nextBoard
            MembershipBusy = false
            ActionError = None
      },
      Cmd.ofAction props.JoinedGuilds.Refresh
    | JoinDone(_, Error error) ->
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
      {
        model with
            Board = GuildBoard.withMuted(model.Board, muting)
            MuteBusy = false
            ActionError = None
      },
      Cmd.ofAction props.JoinedGuilds.Refresh
    | MuteDone(_, Error error) ->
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
    | ReportOpened ->
      if model.Board.CanModerate then
        model, Cmd.none
      else
        {
          model with
              Report = { emptyReport with Open = true }
        },
        Cmd.none
    | ReportClosed ->
      {
        model with
            Report = { model.Report with Open = false }
      },
      Cmd.none
    | ReportTextChanged text ->
      {
        model with
            Report = {
              model.Report with
                  Text = text
                  Error = None
            }
      },
      Cmd.none
    | ReportSubmit ->
      if model.Report.Busy || model.Report.Submitted then
        model, Cmd.none
      else
        match GuildReportDetails.parse<AppError> model.Report.Text with
        | Error error ->
          {
            model with
                Report = {
                  model.Report with
                      Error = Some(describe error)
                }
          },
          Cmd.none
        | Ok details ->
          {
            model with
                Report = {
                  model.Report with
                      Busy = true
                      Error = None
                }
          },
          Cmd.OfAsync.perform sendReport (props, details) ReportDone
    | ReportDone(Ok()) ->
      {
        model with
            Report = {
              model.Report with
                  Busy = false
                  Submitted = true
                  Error = None
            }
      },
      Cmd.none
    | ReportDone(Error error) ->
      log.LogWarning(
        "Report on {Handle} failed: {Error}",
        props.Handle,
        bounded 300 (describe error)
      )

      {
        model with
            Report = {
              model.Report with
                  Busy = false
                  Error = Some(describe error)
            }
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
    | FormOpened mode ->
      {
        model with
            Form = ValueSome mode
            Notice = None
      },
      Cmd.none
    | FormClosed -> { model with Form = ValueNone }, Cmd.none
    | FormSaved ->
      {
        model with
            Form = ValueNone
            Notice = None
      },
      Cmd.batch [ Cmd.ofMsg BoardLoad; Cmd.ofAction props.JoinedGuilds.Refresh ]
    | FormPending message ->
      {
        model with
            Form = ValueNone
            Notice = Some message
      },
      Cmd.none
    | ClockTicked moment -> { model with Now = moment }, Cmd.none

  let update(props: Props<'env>) = updateCore(loggerOf props, props)

  let subscribe (props: Props<'env>) (_: Model) : Sub<Msg> =
    Sub.fromObservable
      "clock"
      (props.Env.UiClock.Minute |> Observable.map ClockTicked)

// One row of the bulletin board: the pinned commit leads, its marker
// above it, the way the site's own guild page orders them.
type BoardRow =
  | Pinned of node: CommitNode * canModerate: bool * pinBusy: bool
  | Plain of node: CommitNode * canModerate: bool * pinBusy: bool
  | UnseenDivider

// One row in the virtualized guild members dialog.
type MemberRowItem = {
  User: User
  IsModerator: bool
  FollowBusy: bool
}

module Parts =

  let inline followWord(user: User) : string =
    if user.IsFollowed = Some true then "Unfollow"
    elif user.FollowsYou = Some true then "Follow back"
    else "Follow"

  let mark(cache: ImageCacheService, guild: Guild) : Control =
    match guild.IconUrl with
    | Some url ->
      Border()
        .Width(48.0)
        .Height(48.0)
        .CornerRadius(CornerRadius 8.0)
        .ClipToBounds(true)
        .Child(
          AsyncImage.view {
            Cache = cache
            Url = url
            DecodeWidth = 96
            DecodeHeight = ValueNone
            Stretch = Stretch.UniformToFill
            ToolTip = ValueSome guild.Name
          }
        )
    | None ->
      TextBlock()
        .FontSize(28.0)
        .VerticalAlignment(VerticalAlignment.Center)
        .Text(guild.Emoji)

  let headerOf
    (
      cache: ImageCacheService,
      current: State.Model,
      dispatch: Dispatch<State.Msg>
    ) : Control =
    match current.Board.Guild with
    | None -> Panel()
    | Some guild ->
      let kind =
        if guild.IsPaused then
          "Public guild · Paused"
        else
          "Public guild"

      let joinStyle =
        if guild.IsJoined then
          Theme.GhostButton
        else
          Theme.AccentButton

      let joinButton =
        Button()
          .Name("GuildJoinButton")
          .Classes(Theme.name joinStyle)
          .Padding(12.0, 6.0)
          .IsEnabled(not current.MembershipBusy)
          .Content(if guild.IsJoined then "Leave" else "Join")
          .OnClickHandler(fun _ _ -> dispatch State.JoinToggled)

      let showMute = not guild.IsJoined || guild.IsMuted

      let actions: Control array = [|
        joinButton
        if showMute then
          Button()
            .Name("GuildMuteButton")
            .Classes(Theme.name Theme.GhostButton)
            .Padding(12.0, 6.0)
            .IsEnabled(not current.MuteBusy)
            .Content(if guild.IsMuted then "Unmute" else "Mute")
            .OnClickHandler(fun _ _ -> dispatch State.MuteToggled)
        if guild.IsPaused && not current.Board.CanModerate then
          Button()
            .Name("GuildClaimButton")
            .Classes(Theme.name Theme.GhostButton)
            .Padding(10.0, 6.0)
            .Content("Claim guild")
            .OnClickHandler(fun _ _ ->
              dispatch(State.FormOpened(Claim guild.Handle)))
        if current.Board.CanModerate then
          Button()
            .Name("GuildEditButton")
            .Classes(Theme.name Theme.GhostButton)
            .Padding(10.0, 6.0)
            .Content("Edit guild")
            .OnClickHandler(fun _ _ -> dispatch(State.FormOpened(Edit guild)))
        if not current.Board.CanModerate then
          Button()
            .Name("GuildReportButton")
            .Classes(Theme.name Theme.GhostButton)
            .Padding(10.0, 6.0)
            .Content(
              StackPanel()
                .Orientation(Orientation.Horizontal)
                .Spacing(4.0)
                .Children(
                  Icons.iconAt(Glyph.Report, 14.0),
                  TextBlock().Text("Report")
                )
            )
            .OnClickHandler(fun _ _ -> dispatch State.ReportOpened)
      |]

      let identityRow =
        DockPanel()
          .LastChildFill(true)
          .Children(
            StackPanel()
              .Orientation(Orientation.Horizontal)
              .Spacing(8.0)
              .VerticalAlignment(VerticalAlignment.Center)
              .DockRight()
              .Children(actions),
            StackPanel()
              .Orientation(Orientation.Horizontal)
              .Spacing(12.0)
              .Children(
                mark(cache, guild),
                TextBlock()
                  .Classes(Theme.name Theme.Title)
                  .VerticalAlignment(VerticalAlignment.Center)
                  .Text(guild.Name)
              )
          )

      let membersButton =
        Button()
          .Name("GuildMembersButton")
          .Classes(Theme.name Theme.GhostButton)
          .Padding(4.0, 1.0)
          .VerticalAlignment(VerticalAlignment.Center)
          .Content(
            TextBlock()
              .Classes(Theme.name Theme.Mono, Theme.name Theme.FgMuted)
              .FontSize(12.0)
              .Text($"{shortCount guild.MemberCount} members")
          )
          .OnClickHandler(fun _ _ -> dispatch State.MembersOpened)

      let metaRow =
        StackPanel()
          .Orientation(Orientation.Horizontal)
          .Spacing(4.0)
          .VerticalAlignment(VerticalAlignment.Center)
          .Children(
            TextBlock()
              .Classes(Theme.name Theme.Mono, Theme.name Theme.FgMuted)
              .FontSize(12.0)
              .VerticalAlignment(VerticalAlignment.Center)
              .Text($"#{guild.Handle} · {kind} ·"),
            membersButton
          )

      let description: Control array = [|
        match guild.Description with
        | Some text ->
          TextBlock()
            .Classes(Theme.name Theme.Muted)
            .TextWrapping(TextWrapping.Wrap)
            .Text(text)
        | None -> ()
      |]

      let actionError: Control array = [|
        match current.ActionError with
        | Some message ->
          TextBlock()
            .Name("GuildActionError")
            .Classes(Theme.name Theme.FgDanger)
            .FontSize(12.0)
            .TextWrapping(TextWrapping.Wrap)
            .Text(message)
        | None -> ()
      |]

      let formNotice: Control array = [|
        match current.Notice with
        | Some message ->
          TextBlock()
            .Name("GuildFormNotice")
            .Classes(Theme.name Theme.FgWarning)
            .FontSize(12.0)
            .TextWrapping(TextWrapping.Wrap)
            .Text(message)
        | None -> ()
      |]

      let hint =
        TextBlock()
          .Classes(Theme.name Theme.Muted)
          .FontSize(12.0)
          .TextWrapping(TextWrapping.Wrap)
          .Text(
            if guild.IsPaused then
              "This guild is paused until it has a moderator. Its board and members are preserved."
            else
              $"Include #{guild.Handle} in any commit to post here."
          )

      StackPanel()
        .Margin(16.0, 16.0, 16.0, 0.0)
        .Spacing(8.0)
        .Children(
          (Array.concat [
            [| identityRow :> Control; metaRow :> Control |]
            description
            [| hint :> Control |]
            actionError
            formNotice
          ])
        )

  let reportDialog
    (
      handle: string,
      model: IObservable<State.Model>,
      dispatch: Dispatch<State.Msg>
    ) : Control =
    let card =
      Border()
        .Name("GuildReportDialogCard")
        .Classes(Theme.name Theme.Card)
        .Width(460.0)
        .MaxWidth(520.0)

    let reportStream =
      model
      |> Observable.map _.Report
      |> Observable.distinctUntilChanged
      |> Observable.takeUntilOther card.DetachedFromVisualTree

    let notSubmitted =
      reportStream
      |> Observable.map(fun report -> not report.Submitted)
      |> Observable.distinctUntilChanged

    let submitted =
      reportStream
      |> Observable.map _.Submitted
      |> Observable.distinctUntilChanged

    let input =
      TextBox()
        .Name("GuildReportDetails")
        .AcceptsReturn(true)
        .TextWrapping(TextWrapping.Wrap)
        .MaxLength(GuildReportDetails.maxLength)
        .MinHeight(100.0)
        .PlaceholderText("Describe why you are reporting this guild...")
        .IsEnabled(
          reportStream
          |> Observable.map(fun report -> not report.Busy)
          |> Observable.distinctUntilChanged
        )
        .Text(
          reportStream
          |> Observable.map _.Text
          |> Observable.distinctUntilChanged
        )
        .OnTextChangedHandler(fun box _ ->
          box.Text
          |> Option.ofObj
          |> Option.iter(State.ReportTextChanged >> dispatch))

    let counter =
      TextBlock()
        .Name("GuildReportCounter")
        .Classes(Theme.name Theme.Mono, Theme.name Theme.FgMuted)
        .FontSize(11.0)
        .HorizontalAlignment(HorizontalAlignment.Right)
        .Text(
          reportStream
          |> Observable.map(fun report ->
            let count = CommitBodies.codePointCount(report.Text.Trim())
            $"{count} / {GuildReportDetails.maxLength}")
          |> Observable.distinctUntilChanged
        )

    let errorLine =
      TextBlock()
        .Name("GuildReportError")
        .Classes(Theme.name Theme.FgDanger)
        .TextWrapping(TextWrapping.Wrap)
        .Text(
          reportStream
          |> Observable.map(fun report ->
            report.Error |> Option.defaultValue "")
          |> Observable.distinctUntilChanged
        )
        .IsVisible(
          reportStream
          |> Observable.map _.Error.IsSome
          |> Observable.distinctUntilChanged
        )

    let formBody =
      StackPanel()
        .Spacing(8.0)
        .IsVisible(notSubmitted)
        .Children(
          TextBlock()
            .Classes(Theme.name Theme.Muted)
            .TextWrapping(TextWrapping.Wrap)
            .Text(
              "Explain why you are reporting this guild. Up to 500 characters."
            ),
          input,
          counter,
          errorLine,
          StackPanel()
            .Orientation(Orientation.Horizontal)
            .HorizontalAlignment(HorizontalAlignment.Right)
            .Spacing(8.0)
            .Margin(0.0, 4.0, 0.0, 0.0)
            .Children(
              Button()
                .Name("GuildReportCancel")
                .Classes(Theme.name Theme.GhostButton)
                .Content("Cancel")
                .OnClickHandler(fun _ _ -> dispatch State.ReportClosed),
              Button()
                .Name("GuildReportSubmit")
                .Classes(Theme.name Theme.AccentButton)
                .Content("Submit report")
                .IsEnabled(
                  reportStream
                  |> Observable.map(fun report ->
                    not report.Busy
                    && not(String.IsNullOrWhiteSpace report.Text))
                  |> Observable.distinctUntilChanged
                )
                .OnClickHandler(fun _ _ -> dispatch State.ReportSubmit)
            )
        )

    let confirmationBody =
      StackPanel()
        .Spacing(12.0)
        .IsVisible(submitted)
        .Children(
          TextBlock()
            .Name("GuildReportConfirmation")
            .Classes(Theme.name Theme.Muted)
            .TextWrapping(TextWrapping.Wrap)
            .Text("Report submitted. Moderators will review this guild."),
          Button()
            .Name("GuildReportDone")
            .Classes(Theme.name Theme.AccentButton)
            .HorizontalAlignment(HorizontalAlignment.Right)
            .Content("Close")
            .OnClickHandler(fun _ _ -> dispatch State.ReportClosed)
        )

    card.Child(
      StackPanel()
        .Spacing(12.0)
        .Children(
          TextBlock()
            .Name("GuildReportTitle")
            .Classes(Theme.name Theme.Title)
            .Text($"Report #{handle}"),
          formBody,
          confirmationBody
        )
    )

  let memberRow
    (props: Props<'env>, dispatch: Dispatch<State.Msg>, item: MemberRowItem)
    : Control =
    let user = item.User

    let avatar =
      Avatar.view {
        Name = user.Name
        Url = user.AvatarUrl
        Lane = user.Lane
        Size = 36.0
        Cache = props.Env.ImageCache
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
          .Name($"MemberModerator_{user.Handle}")
          .Classes(Theme.name Theme.Mono, Theme.name Theme.FgAccent)
          .FontSize(12.0)
          .VerticalAlignment(VerticalAlignment.Center)
          .Text("(moderator)")
    |]

    let identity =
      Button()
        .Classes(Theme.name Theme.GhostButton)
        .HorizontalContentAlignment(HorizontalAlignment.Left)
        .Padding(4.0, 2.0)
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
        .OnClickHandler(fun _ _ ->
          dispatch State.MembersClosed

          Navigation.go(
            props.Nav,
            "/profile/" + Uri.EscapeDataString user.Handle,
            ignore
          ))

    let trailing: Control =
      if user.Id = props.Session.Session.User.Id then
        Panel()
      else
        let style =
          if user.IsFollowed = Some true then
            Theme.GhostButton
          else
            Theme.AccentButton

        Button()
          .Name($"MemberFollow_{user.Handle}")
          .Classes(Theme.name style)
          .Padding(10.0, 4.0)
          .FontSize(12.0)
          .VerticalAlignment(VerticalAlignment.Center)
          .IsEnabled(not item.FollowBusy)
          .Content(followWord user)
          .OnClickHandler(fun _ args ->
            args.Handled <- true
            dispatch(State.MemberFollowToggled user))

    let grid = Grid()
    grid.ColumnDefinitions <- ColumnDefinitions("*,Auto")
    grid.Margin <- Thickness(0.0, 4.0)
    grid.Children(identity.Column(0), trailing.Column(1))

  let membersDialog
    (
      props: Props<'env>,
      model: IObservable<State.Model>,
      dispatch: Dispatch<State.Msg>
    ) : Control =
    let card =
      Border()
        .Name("GuildMembersDialogCard")
        .Classes(Theme.name Theme.Card)
        .Width(480.0)
        .MaxWidth(520.0)
        .MaxHeight(560.0)

    let membersStream =
      model
      |> Observable.map _.Members
      |> Observable.distinctUntilChanged
      |> Observable.takeUntilOther card.DetachedFromVisualTree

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

    let loadMore =
      Button()
        .Name("GuildMembersLoadMore")
        .Classes(Theme.name Theme.GhostButton)
        .HorizontalAlignment(HorizontalAlignment.Center)
        .Margin(0.0, 8.0, 0.0, 4.0)
        .Content("Load more")
        .IsVisible(
          membersStream
          |> Observable.map(fun current ->
            current.CurrentPage < current.LastPage
            && not current.Loading
            && current.Error.IsNone)
          |> Observable.distinctUntilChanged
        )
        .OnClickHandler(fun _ _ -> dispatch State.MembersMore)

    let loading =
      PageChrome
        .marquee(
          membersStream
          |> Observable.map _.Loading
          |> Observable.distinctUntilChanged,
          Thickness(0.0, 4.0)
        )
        .Name("GuildMembersLoading")

    let errorLine =
      TextBlock()
        .Name("GuildMembersError")
        .Classes(Theme.name Theme.FgDanger)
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

    let feed =
      (Feed.view {
        Header = ValueNone
        Items = rows
        KeyOf = fun item -> item.User.Id
        Row = fun item -> memberRow(props, dispatch, item)
        Footer =
          ValueSome(
            StackPanel().Spacing(4.0).Children(loading, errorLine, loadMore)
          )
        HasMore = hasMore
        ScrollTo = ValueNone
        Ride = false
        Restore = ValueNone
        OnScroll = ValueNone
        OnRide = ValueNone
        OnNeedMore = ValueNone
      })
        .Height(340.0)

    let header =
      DockPanel()
        .LastChildFill(true)
        .Children(
          Button()
            .Name("GuildMembersClose")
            .Classes(Theme.name Theme.GhostButton)
            .DockRight()
            .Content("Close")
            .OnClickHandler(fun _ _ -> dispatch State.MembersClosed),
          StackPanel()
            .Spacing(2.0)
            .Children(
              TextBlock()
                .Name("GuildMembersTitle")
                .Classes(Theme.name Theme.Title)
                .Text("Members"),
              TextBlock()
                .Name("GuildMembersCount")
                .Classes(Theme.name Theme.Mono, Theme.name Theme.FgMuted)
                .FontSize(12.0)
                .Text(
                  membersStream
                  |> Observable.map(fun current ->
                    $"{shortCount current.Total} members")
                  |> Observable.distinctUntilChanged
                )
            )
        )

    card.Child(StackPanel().Spacing(10.0).Children(header, feed))

  // One moderator pin affordance on one board row: the commit it acts
  // on, whether its pin stands, and whether a pin call is in flight.
  [<Struct>]
  type BoardPinSlot = {
    Commit: Commit
    Pinned: bool
    Busy: bool
  }

  let boardPinButton
    (slot: BoardPinSlot, dispatch: Dispatch<State.Msg>)
    : Control =
    let glyph = if slot.Pinned then Glyph.PinOff else Glyph.Pin

    let label = if slot.Pinned then "Unpin from board" else "Pin to board"

    Button()
      .Name($"BoardPin_{slot.Commit.Id}")
      .Classes(Theme.name Theme.GhostButton)
      .Padding(8.0, 2.0)
      .FontSize(12.0)
      .IsEnabled(not slot.Busy)
      .Content(
        StackPanel()
          .Orientation(Orientation.Horizontal)
          .Spacing(4.0)
          .Children(Icons.iconAt(glyph, 12.0), TextBlock().Text(label))
      )
      .OnClickHandler(fun _ args ->
        args.Handled <- true
        dispatch(State.BoardPinToggled(slot.Commit, not slot.Pinned)))

  // One reply row's affordance: the ghost button that opens the
  // thread the reply answers. It takes the pin's place on a reply,
  // which the board never pins.
  let viewThreadButton(nav: INavigable, commit: Commit) : Control =
    Button()
      .Name($"ViewThread_{commit.Id}")
      .Classes(Theme.name Theme.GhostButton)
      .Padding(8.0, 2.0)
      .FontSize(12.0)
      .Content(TextBlock().Text("View full thread"))
      .OnClickHandler(fun _ args ->
        args.Handled <- true

        Navigation.go(nav, "/commit/" + Uri.EscapeDataString commit.Id, ignore))

let view
  (props: Props<'env>)
  (model: IObservable<State.Model>)
  (dispatch: Dispatch<State.Msg>)
  : Control =

  // The hover-card source the rows share: every open stays inside the
  // app, a guild chip included.
  let source: UserFlyout.Source = {
    Fetch = props.Env.Profiles.Fetch
    OnOpen =
      fun username ->
        Navigation.go(
          props.Nav,
          "/profile/" + Uri.EscapeDataString username,
          ignore
        )
    OnOpenOrg =
      fun handle ->
        Navigation.go(props.Nav, "/org/" + Uri.EscapeDataString handle, ignore)
    OnOpenGuild =
      fun handle ->
        Navigation.go(
          props.Nav,
          "/guilds/" + Uri.EscapeDataString handle,
          ignore
        )
    OnOpenTag =
      fun tag ->
        Navigation.go(props.Nav, "/search/" + Uri.EscapeDataString tag, ignore)
    Cache = props.Env.ImageCache
  }

  let cards: CommitCard.RowProps = {
    OnEvent = ignore
    OnOpenExternal = fun url -> props.Env.Browser.Open url |> ignore
    ViewerId = props.Session.Session.User.Id
    ViewerOrgs = viewerOrgs props.Session.Session
    Pasteis = Observable.single false
    Now = model |> Observable.map _.Now
    PollChoices = Observable.single Map.empty
    Dense = false
    Images = props.Env.ImageCache
    Flyout = ValueSome source
    Pin = ValueNone
    Star = ValueNone
    Stars = ValueNone
    Vote = ValueNone
    Pastel = ValueNone
    Menu = ValueNone
    Translation = Observable.single(fun _ -> ValueNone)
    Zone = zoneOf props.Env.UserSettings.Current
  }

  let nodeId(node: CommitNode) =
    match node with
    | LiveCommit commit -> commit.Id
    | Tombstone stone -> stone.Id

  let rowId(item: BoardRow) =
    match item with
    | Pinned(node, _, _) -> "pinned:" + nodeId node
    | Plain(node, _, _) -> nodeId node
    | UnseenDivider -> "unseen-divider"

  let header =
    ContentControl()
      .Content(
        PageChrome.rebuildOn(
          model,
          (fun current ->
            current.Board.Guild,
            current.Board.CanModerate,
            current.MembershipBusy,
            current.MuteBusy,
            current.ActionError,
            current.Notice),
          fun current -> Parts.headerOf(props.Env.ImageCache, current, dispatch)
        )
        |> _.ToBinding()
      )

  // The composer the board answers with, aimed at the guild; a paused
  // guild shows none, the way the site's own page does. The key holds
  // value-comparable parts only — presence, handle, paused — so a
  // join or mute toggle never tears down an open draft, and a clock
  // tick never rebuilds anything.
  let composerHost =
    ContentControl()
      .Content(
        PageChrome.rebuildOn(
          model,
          (fun current ->
            match current.Board.Guild with
            | Some guild -> (true, guild.Handle, guild.IsPaused)
            | None -> (false, "", false)),
          fun current ->
            match current.Board.Guild with
            | Some guild when not guild.IsPaused ->
              Composer.Page {
                Env = props.Env
                Session = props.Session
                Target = Composer.Fresh
                Participants = ValueNone
                Guilds = ValueSome(fun () -> [ guild ])
                Guild = ValueSome props.Handle
                OnCommitted = fun _ -> dispatch State.BoardLoad
                OnScheduled = ValueNone
                OnOpenQueue =
                  ValueSome(fun () ->
                    Navigation.go(props.Nav, "/scheduled", ignore))
                Draft = ValueNone
                OnBodyReady = ValueNone
                AvatarHost = ValueNone
              }
            | _ -> Panel()
        )
        |> _.ToBinding()
      )

  let boardHeading =
    TextBlock()
      .Name("BoardHeading")
      .Classes(Theme.name Theme.Title)
      .Margin(16.0, 12.0, 16.0, 8.0)
      .Text("Bulletin board · Latest commits")

  let boardRule =
    Border()
      .Name("BoardRule")
      .Classes(Theme.name Theme.Hairline)
      .BorderThickness(Thickness(0.0, 0.0, 0.0, 1.0))
      .Margin(16.0, 0.0, 16.0, 4.0)

  let refused =
    TextBlock()
      .Name("BoardRefused")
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
      .Name("BoardLoading")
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
      .Name("BoardFailed")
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
          .Name("BoardRetry")
          .Classes(Theme.name Theme.GhostButton)
          .HorizontalAlignment(HorizontalAlignment.Left)
          .Content("Try again")
          .OnClickHandler(fun _ _ -> dispatch State.BoardLoad)
      )

  let empty =
    TextBlock()
      .Name("BoardEmpty")
      .Classes(Theme.name Theme.Muted)
      .Margin(16.0, 32.0)
      .Text(
        $"No commits yet. Post to the board or include #{props.Handle} in a commit."
      )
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

  let loadMore =
    Button()
      .Name("BoardLoadMore")
      .Classes(Theme.name Theme.GhostButton)
      .Margin(16.0, 4.0, 16.0, 12.0)
      .HorizontalAlignment(HorizontalAlignment.Center)
      .Content("Load more")
      .OnClickHandler(fun _ _ -> dispatch State.BoardMore)
      .IsVisible(
        model
        |> Observable.map _.Board.HasMore
        |> Observable.distinctUntilChanged
      )

  let viewerHandle = props.Session.Session.User.Handle

  // The board's rows in the order the shared `GuildBoard.ordered`
  // states: the pinned commit leads, its marker above it, and the
  // unseen divider stands above the first read commit when newer
  // commits from other authors precede it.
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
        [ Pinned(node, board.CanModerate, pinBusy) ]
      else
        match firstRead with
        | Some targetId when nodeId node = targetId -> [
            UnseenDivider
            Plain(node, board.CanModerate, pinBusy)
          ]
        | _ -> [ Plain(node, board.CanModerate, pinBusy) ])

  let card = CommitCard.feedRow cards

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
          .Text("Pinned to board")
      )

  let unseenDivider() : Control =
    let rule() =
      Border()
        .Height(1.0)
        .VerticalAlignment(VerticalAlignment.Center)
        .Classes(Theme.name Theme.AccentBack)
        .Opacity(0.35)

    let grid = Grid()
    grid.Name <- "BoardUnseenDivider"
    grid.ColumnDefinitions <- ColumnDefinitions("*,Auto,*")
    grid.Margin <- Thickness(16.0, 10.0, 16.0, 10.0)

    let label =
      TextBlock()
        .Classes(Theme.name Theme.Mono, Theme.name Theme.FgAccent)
        .FontSize(12.0)
        .Margin(10.0, 0.0, 10.0, 0.0)
        .VerticalAlignment(VerticalAlignment.Center)
        .Text("↑ new since your last visit")

    grid.Children(rule().Column(0), label.Column(1), rule().Column(2))

  let row(item: BoardRow) : Control =
    match item with
    | Pinned(node, canModerate, pinBusy) ->
      let bar: Control =
        match canModerate, node with
        | true, LiveCommit commit when Option.isNone commit.ParentId ->
          DockPanel()
            .Margin(16.0, 8.0, 16.0, 0.0)
            .LastChildFill(true)
            .Children(
              Parts
                .boardPinButton(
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
          :> Control
        | _, LiveCommit commit when Option.isSome commit.ParentId ->
          DockPanel()
            .Margin(16.0, 8.0, 16.0, 0.0)
            .LastChildFill(true)
            .Children(
              Parts.viewThreadButton(props.Nav, commit).DockRight(),
              pinnedMarker()
            )
          :> Control
        | _ -> pinnedMarker().Margin(16.0, 8.0, 16.0, 0.0) :> Control

      StackPanel().Children(bar, card node)
    | Plain(node, canModerate, pinBusy) ->
      match canModerate, node with
      | true, LiveCommit commit when Option.isNone commit.ParentId ->
        StackPanel()
          .Children(
            card node,
            StackPanel()
              .Orientation(Orientation.Horizontal)
              .HorizontalAlignment(HorizontalAlignment.Right)
              .Margin(16.0, 0.0, 16.0, 4.0)
              .Children(
                Parts.boardPinButton(
                  {
                    Commit = commit
                    Pinned = false
                    Busy = pinBusy
                  },
                  dispatch
                )
              )
          )
      | _, LiveCommit commit when Option.isSome commit.ParentId ->
        StackPanel()
          .Children(
            card node,
            StackPanel()
              .Orientation(Orientation.Horizontal)
              .HorizontalAlignment(HorizontalAlignment.Right)
              .Margin(16.0, 0.0, 16.0, 4.0)
              .Children(Parts.viewThreadButton(props.Nav, commit))
          )
      | _ -> card node
    | UnseenDivider -> unseenDivider()

  let feed =
    Feed.view {
      Header =
        ValueSome(
          StackPanel()
            .Children(
              header,
              composerHost,
              boardHeading,
              boardRule,
              refused,
              loading,
              failed,
              empty
            )
        )
      Items =
        model
        |> Observable.map(fun current ->
          current.Board, current.ReadFrom, current.PinBusy.IsSome)
        |> Observable.distinctUntilChanged
        |> Observable.map rowsOf
        |> Observable.distinctUntilChanged
      KeyOf = rowId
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

  let reportLayer =
    DialogChrome.layer {
      Open =
        model |> Observable.map _.Report.Open |> Observable.distinctUntilChanged
      Content = fun () -> Parts.reportDialog(props.Handle, model, dispatch)
      Scrim = true
      OnScrimClick = ValueSome(fun () -> dispatch State.ReportClosed)
      Place = DialogChrome.Center
    }

  let membersLayer =
    DialogChrome.layer {
      Open =
        model
        |> Observable.map _.Members.Open
        |> Observable.distinctUntilChanged
      Content = fun () -> Parts.membersDialog(props, model, dispatch)
      Scrim = true
      OnScrimClick = ValueSome(fun () -> dispatch State.MembersClosed)
      Place = DialogChrome.Center
    }

  // The guild form's layer: the dialog mounts on the rising edge with
  // the mode the state already holds, read the way a mount edge reads
  // the model — one value, synchronous, so the page is whole before
  // the layer shows it. The layer discards the page on close, which
  // ends the dialog's program with its attachment.
  let formLayer =
    DialogChrome.layer {
      Open =
        model |> Observable.map _.Form.IsSome |> Observable.distinctUntilChanged
      Content =
        fun () ->
          let page(mode: GuildFormDialog.FormMode) : Control =
            GuildFormDialog.Page {
              Env = props.Env
              Session = props.Session
              Mode = mode
              OnSaved = fun _ -> dispatch State.FormSaved
              OnPending = fun message -> dispatch(State.FormPending message)
              Close = fun () -> dispatch State.FormClosed
            }

          let opened =
            model
            |> Observable.first
            |> Observable.toEnumerable
            |> Seq.tryHead
            |> Option.bind(_.Form >> ValueOption.toOption)

          opened |> Option.map page |> Option.defaultValue(Panel() :> Control)
      Scrim = true
      OnScrimClick = ValueSome(fun () -> dispatch State.FormClosed)
      Place = DialogChrome.Center
    }

  Grid().Children(feed, reportLayer, membersLayer, formLayer)

type Page<'env
  when 'env :> IProvideClock
  and 'env :> IProvideNonceSource
  and 'env :> IProvideSigner
  and 'env :> IProvideHttp
  and 'env :> IProvideDispatcher
  and 'env :> IProvideSession
  and 'env :> IProvideUiClock
  and 'env :> IProvideImageCache
  and 'env :> IProvideAttachmentSources
  and 'env :> IProvideProfiles
  and 'env :> IProvideUserSettings
  and 'env :> IProvideBrowser
  and 'env :> IProvideLogging>(props: Props<'env>) as this =
  inherit UserControl()

  do
    let program =
      Program.mkProgram (State.init props) (State.update props) (view props)
      |> Program.withSubscription(State.subscribe props)

    // The board is replace-only: the first detach ends the program.
    Programs.runComponentOnAttach(
      this,
      props.Env.Dispatcher,
      program,
      fun root -> this.Content <- root
    )
    |> ignore
