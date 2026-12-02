module DevNull.Client.UI.Tests.EditorGuilds

// The guilds feature in the editor: directory parking and inline writes,
// explorer joined-guild tree, status bar guild flags, board read tracking
// and unseen divider, collapsible inline members panel, moderator pins,
// reply parent context, scheduled queue guild mentions, and guild modals.

open System
open Avalonia.Controls
open Avalonia.VisualTree
open Expecto
open FSharp.Control.Reactive
open DevNull.Client
open DevNull.Client.Core.Api
open DevNull.Client.Core.ApiTypes
open DevNull.Client.Core.Capabilities
open DevNull.Client.Core.Http
open DevNull.Client.Editor
open DevNull.Client.Env
open DevNull.Client.Errors
open DevNull.Client.GuildBoard
open DevNull.Client.Stores
open DevNull.Client.UI.Tests.App
open DevNull.Client.UI.Tests.Fixtures
open DevNull.Client.UI.Tests.Guilds
open DevNull.Client.UI.Tests.Harness

let private now = DateTimeOffset(2026, 11, 12, 12, 0, 0, TimeSpan.Zero)

let private zone: DevNull.Client.Formatting.Zone = {
  Info = TimeZoneInfo.Utc
  Label = "UTC"
}

let private session: SignedInSession = {
  Session = {
    User = {
      Id = "viewer"
      Handle = "ana"
      Name = "Ana"
      AvatarUrl = None
    }
    DeviceFingerprint = "9F3A0000C1"
    UnreadNotificationsCount = 0
    PasteisMode = false
    AutomaticTranslation = false
    TermsVersion = ""
    TermsAccepted = Some true
    Remotes = None
    Organizations = []
  }
  KeyFile = "/tmp/devnull-test-key"
}

let private emptyHooks: JoinedGuildHooks = {
  ReadFrom = fun _ -> None
  ClearMissed = ignore
  Refresh = ignore
}

let private guildsProps(env: TestEnv) : GuildsTab.Props<TestEnv> = {
  Env = env
  Session = session
  Zone = zone
  Now = fun () -> now
  OnOpenGuild = ignore
  OnCount = ignore
  OnCreateGuild = ignore
  OnChanged = ignore
  OnGuilds = ignore
}

let private guildProps(env: TestEnv) : GuildTab.Props<TestEnv> = {
  Env = env
  Session = session
  Handle = "rust"
  Zone = zone
  Now = fun () -> now
  Refresh = Observable.empty
  JoinedGuilds = emptyHooks
  Notice = Observable.empty
  OnSnapshot = ignore
  OnOpenThread = ignore
  OnReply = ignore
  OnQuote = ignore
  OnOpenRepo = ignore
  OnOpenOrg = ignore
  OnShared = ignore
  OnOpenGuild = ignore
  OnStage = ignore
  OnEditGuild = ignore
  OnClaimGuild = ignore
  OnReportGuild = ignore
}

let private ask(query: string option, page: int) : GuildsTab.State.Ask = {
  Query = query
  Page = page
}

let private pageOf(rows: Guild list) : GuildsPage = {
  Items = rows
  CurrentPage = 1
  LastPage = 3
  Total = 74
}

let private directoryModel: GuildsTab.State.Model = {
  Term = ""
  Rows = []
  Settled = ValueNone
  Out = ValueSome(ask(None, 1))
  Wanted = ValueNone
  Total = 0
  LastPage = 1
  Refused = false
  Busy = Set.empty
  Error = None
}

let private editorProps(env: TestEnv) : EditorRoot.Props<TestEnv> =
  let signed =
    match (env :> IProvideSession).Session.SignedIn with
    | ValueSome s -> s
    | ValueNone -> failwith "the test env is signed out"

  {
    Env = env
    Session = signed
    Stored = EditorSettings.initial()
    Lane = Some(LaneIndex 2)
    Zone = zone
    Saved = Observable.single 4
    Active = Observable.single true
    Now = fun () -> now
    OnUseDefaultLayout = ignore
  }

let private mountEditor(api: FakeApi) : Async<Window * EditorRoot.EditorMount> =
  async {
    let env = TestEnv(signedInStore(), api :> IHttp)
    let props = editorProps env

    return!
      probeUiAsync(fun () ->
        let mounted = EditorRoot.mountFor(ui, props)

        let window =
          Window(Width = 1600.0, Height = 900.0, Content = mounted.Root)

        window.Show()
        window, mounted)
  }

let private closeEditor
  (window: Window, mounted: EditorRoot.EditorMount)
  : Async<unit> =
  onUiAsync(fun () ->
    window.Close()
    (mounted :> IDisposable).Dispose())

let private statusBarText(window: Window) : string option =
  controlByName(window, "EditorStatusBar")
  |> Option.bind(fun bar ->
    bar.GetVisualDescendants()
    |> Seq.tryPick(function
      | :? TextBlock as block -> Option.ofObj block.Text
      | _ -> None))

let private visibleNamed(window: Window, name: string) : bool =
  controlByName(window, name)
  |> Option.exists(fun control -> control.IsEffectivelyVisible)

let private namedText(window: Window, name: string) : string option =
  controlByName(window, name)
  |> Option.bind(function
    | :? TextBlock as block -> Option.ofObj block.Text
    | control ->
      control.GetVisualDescendants()
      |> Seq.tryPick(function
        | :? TextBlock as block -> Option.ofObj block.Text
        | _ -> None))

let private makeCommit(id: string, parentId: string option) : Commit = {
  Id = id
  ShortHash = id.Substring(0, min 7 id.Length)
  Body = $"Body {id}"
  BodySegments = []
  PreviewSegments = None
  Mentions = []
  ParentId = parentId
  Parent = None
  HtmlUrl = $"https://dev-null.sh/@kai-kou/{id}"
  CreatedAt = now
  StarsCount = Some 0
  RepliesCount = Some 0
  Status = CommitStatus.Approved
  Author =
    Person {
      Id = "u1"
      Handle = "kai-kou"
      Name = "Kai"
      AvatarUrl = None
      Bio = None
      Lane = Some(LaneIndex 2)
      CommitsCount = None
      FollowersCount = None
      FollowingCount = None
      FollowedByFollowingCount = None
      IsFollowed = None
      FollowsYou = None
      Live = None
    }
  Images = []
  Starred = Some false
  IsPinned = false
  PasteisCount = 0
  QuotedCommitId = None
  QuotedCommit = None
  Poll = None
  LinkPreview = None
  ReplyPreview = None
  Translation = None
  Guild = None
  JoinedGuild = None
  GuildMentions = Map.empty
}

let private makeUser(id: string, handle: string, followed: bool) : User = {
  Id = id
  Handle = handle
  Name = handle
  AvatarUrl = None
  Bio = None
  Lane = Some(LaneIndex 2)
  CommitsCount = None
  FollowersCount = None
  FollowingCount = None
  FollowedByFollowingCount = None
  IsFollowed = Some followed
  FollowsYou = None
  Live = None
}

let private createdGuildJson =
  """{"data":{"handle":"zig","name":"Zig","description":"Systems language.","emoji":"⚡","icon_url":null,"member_count":1,"is_joined":true,"is_muted":false,"is_paused":false,"html_url":"https://dev-null.sh/guilds/zig"}}"""

let private pendingGuildJson =
  """{"status":"pending_review","message":"Your guild request is waiting for moderator review."}"""

let private pausedBoardJson =
  sprintf
    """{"data":[%s],"links":{"next":null},"meta":{"current_page":1,"per_page":30},"guild":{"handle":"rust","name":"Rust","description":"Systems programming without the footguns.","emoji":"🦀","icon_url":null,"member_count":412,"is_joined":true,"is_muted":false,"is_paused":true,"html_url":"https://dev-null.sh/guilds/rust"},"pinned_commit":null,"can_moderate":false}"""
    commitJson

let tests =
  testList "editor guilds" [
    testCase "the directory applies only the waited-for answer" (fun () ->
      let env = TestEnv(signedInStore(), (directoryApi Map.empty :> IHttp))
      let props = guildsProps env

      let stale, _ =
        GuildsTab.State.update(
          props,
          GuildsTab.State.Arrived(ask(Some "x", 1), Ok(pageOf [ devGuild ])),
          directoryModel
        )

      Expect.equal stale.Rows [] "a stale answer filled the rows"
      Expect.equal stale.Settled ValueNone "a stale answer settled"

      let landed, _ =
        GuildsTab.State.update(
          props,
          GuildsTab.State.Arrived(ask(None, 1), Ok(pageOf [ devGuild ])),
          directoryModel
        )

      Expect.equal
        (landed.Rows |> List.map _.Handle)
        [ "dev" ]
        "the waited answer did not land"

      Expect.equal landed.Total 74 "the total did not land"
      Expect.equal landed.LastPage 3 "the last page did not land")

    testCase "the directory parks the newest ask behind the read out" (fun () ->
      let env = TestEnv(signedInStore(), (directoryApi Map.empty :> IHttp))
      let props = guildsProps env

      let parked, _ =
        GuildsTab.State.update(
          props,
          GuildsTab.State.Arrived(ask(None, 1), Ok(pageOf [ devGuild ])),
          {
            directoryModel with
                Wanted = ValueSome(ask(Some "ops", 1))
          }
        )

      Expect.equal
        parked.Out
        (ValueSome(ask(Some "ops", 1)))
        "the parked ask did not go out"

      Expect.equal parked.Wanted ValueNone "the parked ask stayed parked")

    testCase "a 404 refuses the directory and another failure keeps the rows"
    <| fun () ->
      let env = TestEnv(signedInStore(), (directoryApi Map.empty :> IHttp))
      let props = guildsProps env

      let refused, _ =
        GuildsTab.State.update(
          props,
          GuildsTab.State.Arrived(
            ask(None, 1),
            Error(Refused(404, None, "not found"))
          ),
          directoryModel
        )

      Expect.isTrue refused.Refused "the 404 did not refuse the directory"

      let kept, _ =
        GuildsTab.State.update(
          props,
          GuildsTab.State.Arrived(
            ask(None, 1),
            Error(Refused(429, None, "busy"))
          ),
          {
            directoryModel with
                Rows = [ devGuild ]
          }
        )

      Expect.isFalse kept.Refused "a rate limit read as refused"

      Expect.equal
        (kept.Rows |> List.map _.Handle)
        [ "dev" ]
        "the failure dropped the rows"

    testCase "the same search twice asks once" (fun () ->
      let env = TestEnv(signedInStore(), (directoryApi Map.empty :> IHttp))
      let props = guildsProps env

      let settled = {
        directoryModel with
            Term = "dev"
            Settled = ValueSome(ask(Some "dev", 1))
            Out = ValueNone
      }

      let again, _ =
        GuildsTab.State.update(props, GuildsTab.State.SearchAsked, settled)

      Expect.equal again.Out ValueNone "the settled search went out again")

    testCase
      "directory join and mute transitions use applyJoined and roll back on error"
    <| fun () ->
      let env = TestEnv(signedInStore(), (directoryApi Map.empty :> IHttp))
      let props = guildsProps env

      let startModel = {
        directoryModel with
            Rows = [ soloGuild; opsGuild ]
            Out = ValueNone
      }

      let joining, _ =
        GuildsTab.State.update(
          props,
          GuildsTab.State.JoinToggled soloGuild,
          startModel
        )

      let soloAfterJoin = joining.Rows |> List.find(fun g -> g.Handle = "solo")

      Expect.isTrue
        soloAfterJoin.IsJoined
        "optimistic join did not set IsJoined"

      Expect.equal
        soloAfterJoin.MemberCount
        (soloGuild.MemberCount + 1)
        "optimistic join did not increment MemberCount"

      Expect.isTrue
        (joining.Busy.Contains "solo")
        "join did not mark guild busy"

      let rolledBack, _ =
        GuildsTab.State.update(
          props,
          GuildsTab.State.JoinDone(
            "solo",
            soloGuild,
            true,
            Error(Refused(500, None, "boom"))
          ),
          joining
        )

      let soloReverted =
        rolledBack.Rows |> List.find(fun g -> g.Handle = "solo")

      Expect.isFalse soloReverted.IsJoined "join failure did not roll back row"
      Expect.isFalse (rolledBack.Busy.Contains "solo") "busy flag stayed set"
      Expect.isSome rolledBack.Error "join error was not recorded"

      let muting, _ =
        GuildsTab.State.update(
          props,
          GuildsTab.State.MuteToggled opsGuild,
          startModel
        )

      let opsMuted = muting.Rows |> List.find(fun g -> g.Handle = "ops")
      Expect.isTrue opsMuted.IsMuted "optimistic mute did not set IsMuted"

      let muteSettled, _ =
        GuildsTab.State.update(
          props,
          GuildsTab.State.MuteDone("ops", opsGuild, true, Ok()),
          muting
        )

      Expect.isFalse
        (muteSettled.Busy.Contains "ops")
        "mute completion kept busy flag"

      Expect.isNone muteSettled.Error "mute success recorded an error"

    testCaseAsync "the board tab reads its guild and holds the pin first"
    <| async {
      let env = TestEnv(signedInStore(), (boardApi() :> IHttp))
      let props = guildProps env

      let! board =
        Guilds.show(
          env,
          {
            KeyFile = session.KeyFile
            Handle = "rust"
            Page = 1
          }
        )

      let board =
        match board with
        | Ok answered -> answered
        | Error error -> failwith $"the board never arrived: {describe error}"

      let model, _ = GuildTab.State.init props

      let landed, _ =
        GuildTab.State.update(
          props,
          GuildTab.State.BoardArrived(1, Ok board),
          model
        )

      let snapshot = GuildTab.State.snapshot landed

      Expect.equal
        (snapshot.Guild |> Option.map _.Handle)
        (Some "rust")
        "the snapshot lost the guild"

      Expect.isSome snapshot.FetchedAt "the fetch time stayed empty"

      let ordered = GuildBoard.ordered landed.Board

      Expect.isTrue (ordered |> List.head |> snd) "the pinned row does not lead"

      let more, _ =
        GuildTab.State.update(props, GuildTab.State.BoardMore, landed)

      Expect.equal
        more.Board.Wanted
        (ValueSome 2)
        "the second page was not wanted"
    }

    testCase "board tab read tracking, members paging, and moderator pin guards"
    <| fun () ->
      let env = TestEnv(signedInStore(), (boardApi() :> IHttp))
      let watermark = DateTimeOffset(2026, 10, 20, 4, 15, 0, TimeSpan.Zero)

      let props = {
        guildProps env with
            JoinedGuilds = {
              ReadFrom = fun _ -> Some watermark
              ClearMissed = ignore
              Refresh = ignore
            }
      }

      let model, _ = GuildTab.State.init props

      Expect.equal
        model.ReadFrom
        (Some watermark)
        "init did not capture ReadFrom watermark"

      let topCommit = makeCommit("c-top", None)
      let replyCommit = makeCommit("c-reply", Some "c-top")

      let board: Core.ApiTypes.GuildBoard = {
        Items = [ LiveCommit topCommit; LiveCommit replyCommit ]
        CurrentPage = 1
        PerPage = 30
        HasMore = false
        Guild = opsGuild
        PinnedCommit = None
        CanModerate = true
      }

      let landed, _ =
        GuildTab.State.update(
          props,
          GuildTab.State.BoardArrived(1, Ok board),
          model
        )

      Expect.isTrue
        landed.MarkedRead
        "page 1 arrival for a joined guild did not mark read"

      // Moderator can pin a top-level commit, never a reply.
      let replyPinIgnored, _ =
        GuildTab.State.update(
          props,
          GuildTab.State.BoardPinToggled(replyCommit, true),
          landed
        )

      Expect.isNone replyPinIgnored.PinBusy "reply commit started a pin write"

      let topPinStarted, _ =
        GuildTab.State.update(
          props,
          GuildTab.State.BoardPinToggled(topCommit, true),
          landed
        )

      Expect.equal
        topPinStarted.PinBusy
        (Some "c-top")
        "top-level commit did not start a pin write"

      let topPinned, _ =
        GuildTab.State.update(
          props,
          GuildTab.State.BoardPinDone(topCommit, true, Ok()),
          topPinStarted
        )

      Expect.equal
        (topPinned.Board.Pinned
         |> Option.map DevNull.Client.Components.FeedParts.nodeKey)
        (Some "c-top")
        "pin completion did not update board pin"

      // Members panel orders moderator first and deduplicates across pages.
      let membersOpened, _ =
        GuildTab.State.update(props, GuildTab.State.MembersToggled, topPinned)

      Expect.isTrue membersOpened.Members.Open "members panel did not open"

      let modUser = makeUser("u-mod", "kai-kou", false)
      let memberUser = makeUser("u-1", "ada", false)
      let page2User = makeUser("u-2", "grace", false)

      let page1: GuildMembersPage = {
        Items = [ memberUser; modUser ]
        ModeratorId = Some "u-mod"
        CurrentPage = 1
        LastPage = 2
        Total = 3
      }

      let withPage1, _ =
        GuildTab.State.update(
          props,
          GuildTab.State.MembersArrived(1, Ok page1),
          membersOpened
        )

      Expect.equal
        (withPage1.Members.Items |> List.map _.Handle)
        [ "kai-kou"; "ada" ]
        "moderator did not sort first"

      let page2: GuildMembersPage = {
        Items = [ memberUser; page2User ]
        ModeratorId = None
        CurrentPage = 2
        LastPage = 2
        Total = 3
      }

      let withPage2, _ =
        GuildTab.State.update(
          props,
          GuildTab.State.MembersArrived(2, Ok page2),
          withPage1
        )

      Expect.equal
        (withPage2.Members.Items |> List.map _.Handle)
        [ "kai-kou"; "ada"; "grace" ]
        "page 2 did not append and deduplicate cleanly"

      let followed, _ =
        GuildTab.State.update(
          props,
          GuildTab.State.MemberFollowDone("ada", true, Ok()),
          withPage2
        )

      let ada = followed.Members.Items |> List.find(fun u -> u.Handle = "ada")
      Expect.equal ada.IsFollowed (Some true) "member follow did not update"

      let closed, _ =
        GuildTab.State.update(props, GuildTab.State.MembersClosed, followed)

      Expect.isFalse closed.Members.Open "members panel did not close"

    testCase "a 404 refuses the board and another failure marks it failed"
    <| fun () ->
      let env = TestEnv(signedInStore(), (boardApi() :> IHttp))
      let props = guildProps env
      let model, _ = GuildTab.State.init props

      let refused, _ =
        GuildTab.State.update(
          props,
          GuildTab.State.BoardArrived(1, Error(Refused(404, None, "not found"))),
          model
        )

      Expect.isTrue refused.Board.Refused "the 404 did not refuse the board"
      Expect.isFalse refused.Board.Failed "the 404 read as a plain failure"

      let failed, _ =
        GuildTab.State.update(
          props,
          GuildTab.State.BoardArrived(1, Error(Refused(500, None, "down"))),
          model
        )

      Expect.isTrue failed.Board.Failed "the 500 did not mark the board failed"
      Expect.isFalse failed.Board.Refused "the 500 read as refused"

    testCaseAsync
      "StatusBar renders active guild handle and paused, muted, mod tags"
    <| async {
      let! fullText, trimmedText, plainText =
        probeUiAsync(fun () ->
          let textOf(control: Control) =
            let window =
              Window(Width = 900.0, Height = 80.0, Content = control)

            window.Show()

            let found =
              window.GetVisualDescendants()
              |> Seq.tryPick(function
                | :? TextBlock as block -> Option.ofObj block.Text
                | _ -> None)
              |> Option.defaultValue ""

            window.Close()
            found

          let activeGuild: StatusBar.ActiveGuild = {
            Handle = "rust"
            IsPaused = true
            IsMuted = true
            CanModerate = true
          }

          let baseProps: StatusBar.Props = {
            Ref = Following
            ActiveGuild = Some activeGuild
            Lane = Some(LaneIndex 2)
            Key = "9F3A0000C1"
            FetchedAt = Some now
            Now = now
            NewCount = 0
            Band = Full
          }

          textOf(StatusBar.view baseProps),
          textOf(StatusBar.view { baseProps with Band = Trimmed }),
          textOf(StatusBar.view { baseProps with ActiveGuild = None }))

      Expect.stringContains
        fullText
        "#rust"
        "full status bar missed guild handle"

      Expect.stringContains
        fullText
        "paused"
        "full status bar missed paused tag"

      Expect.stringContains fullText "muted" "full status bar missed muted tag"
      Expect.stringContains fullText "mod" "full status bar missed mod tag"

      Expect.stringContains
        trimmedText
        "#rust"
        "trimmed status bar missed guild"

      Expect.stringContains
        trimmedText
        "mod"
        "trimmed status bar missed mod tag"

      Expect.isFalse
        (plainText.Contains "#rust")
        "non-guild status showed guild"
    }

    testCaseAsync
      "Explorer lists joined guilds as #<handle>.guild with missed counts and + new"
    <| async {
      let opened = ResizeArray<string>()
      let created = ResizeArray<bool>()

      let joined: JoinedGuild list = [
        {
          Handle = "rust"
          Name = "Rustaceans"
          Emoji = "🦀"
          IconUrl = None
          MissedCommits = 5
          ReadFrom = now
          HtmlUrl = "https://dev-null.sh/guilds/rust"
        }
        {
          Handle = "fsharp"
          Name = "F# Crafters"
          Emoji = "λ"
          IconUrl = None
          MissedCommits = 3
          ReadFrom = now
          HtmlUrl = "https://dev-null.sh/guilds/fsharp"
        }
        {
          Handle = "nix"
          Name = "NixOS"
          Emoji = "❄"
          IconUrl = None
          MissedCommits = 0
          ReadFrom = now
          HtmlUrl = "https://dev-null.sh/guilds/nix"
        }
      ]

      let! window =
        probeUiAsync(fun () ->
          let control =
            Explorer.view {
              Selected = Following
              Saved = 2
              Queue = 1
              QueueHint = None
              GuildCount = 12
              JoinedGuilds = joined
              MutedGuilds = Set.singleton "fsharp"
              Viewer = "ana"
              OnSelectRef = ignore
              OnOpenSaved = ignore
              OnOpenQueue = ignore
              OnOpenGuilds = ignore
              OnOpenGuild = fun h -> opened.Add h
              OnCreateGuild = fun () -> created.Add true
              OnOpenViewer = ignore
            }

          let w = Window(Width = 400.0, Height = 800.0, Content = control)
          w.Show()
          w)

      let! rendered =
        waitForAsync(
          5000,
          (fun () -> window),
          fun root ->
            visibleNamed(root, "ExplorerNewGuild")
            && visibleNamed(root, "ExplorerGuild-rust")
            && visibleNamed(root, "ExplorerGuild-fsharp")
            && visibleNamed(root, "ExplorerGuild-nix")
        )

      Expect.isTrue rendered "explorer guild tree did not render"

      let! rustText, rustMissed, rustAccent, fsharpMuted, nixMissedVisible =
        probeUiAsync(fun () ->
          let rustMissedBlock =
            controlByName(window, "ExplorerGuildMissed-rust")
            |> Option.map(fun c -> c :?> TextBlock)

          let fsharpMissedBlock =
            controlByName(window, "ExplorerGuildMissed-fsharp")
            |> Option.map(fun c -> c :?> TextBlock)

          namedText(window, "ExplorerGuild-rust"),
          rustMissedBlock |> Option.bind(fun b -> Option.ofObj b.Text),
          rustMissedBlock
          |> Option.exists(fun b ->
            b.Classes.Contains(Theme.name Theme.FgAccent)),
          fsharpMissedBlock
          |> Option.exists(fun b ->
            b.Classes.Contains(Theme.name Theme.FgMuted)),
          visibleNamed(window, "ExplorerGuildMissed-nix"))

      Expect.equal
        rustText
        (Some "#rust.guild")
        "guild row label format drifted"

      Expect.equal rustMissed (Some "5") "missed count text drifted"
      Expect.isTrue rustAccent "unmuted missed count did not use accent class"
      Expect.isTrue fsharpMuted "muted missed count did not use muted class"
      Expect.isFalse nixMissedVisible "zero missed count stayed visible"

      do! clickNamed(window, "ExplorerGuild-rust")
      do! clickNamed(window, "ExplorerNewGuild")
      do! settleAsync()

      Expect.equal
        (Seq.toList opened)
        [ "rust" ]
        "clicking guild row did not open it"

      Expect.equal
        created.Count
        1
        "clicking + new did not trigger OnCreateGuild"

      do! onUiAsync(fun () -> window.Close())
    }

    testCaseAsync "the directory and board tabs mount and dispose once"
    <| async {
      let! outcome =
        probeUiAsync(fun () ->
          let env = TestEnv(signedInStore(), (boardApi() :> IHttp))

          let directoryBase = GuildsTab.Live.current()
          let boardBase = GuildTab.Live.current()

          let dirEnv =
            TestEnv(signedInStore(), (directoryApi Map.empty :> IHttp))

          let _, directoryHandle =
            GuildsTab.mount(
              (dirEnv :> IProvideDispatcher).Dispatcher,
              guildsProps dirEnv
            )

          let _, boardHandle =
            GuildTab.mount(
              (env :> IProvideDispatcher).Dispatcher,
              guildProps env
            )

          let mounted =
            GuildsTab.Live.current() = directoryBase + 1
            && GuildTab.Live.current() = boardBase + 1

          directoryHandle.Dispose()
          boardHandle.Dispose()
          directoryHandle.Dispose()

          let disposed =
            GuildsTab.Live.current() = directoryBase
            && GuildTab.Live.current() = boardBase

          mounted, disposed)

      let mounted, disposed = outcome

      Expect.isTrue mounted "the tabs did not mount"
      Expect.isTrue disposed "the tabs did not dispose exactly once"
    }

    testCaseAsync
      "EditorRoot loads joined guilds, marks board read, renders unseen divider, and updates StatusBar"
      (async {
        let api = joinedGuildsApi()
        let! window, mounted = mountEditor api

        let! explorerReady =
          waitForAsync(
            8000,
            (fun () -> window),
            fun root ->
              visibleNamed(root, "ExplorerGuild-rust")
              && visibleNamed(root, "ExplorerGuildMissed-rust")
          )

        Expect.isTrue explorerReady "joined guilds never appeared in Explorer"

        do! clickNamed(window, "ExplorerGuild-rust")

        let! boardLoaded =
          waitForAsync(
            8000,
            (fun () -> window),
            fun root ->
              visibleNamed(root, "EditorGuildTab-rust")
              && visibleNamed(root, "GuildTabUnseenDivider")
              && hasText(root, "// NEW SINCE LAST VISIT")
          )

        Expect.isTrue boardLoaded "guild board or unseen divider never rendered"

        let! markReadSent =
          waitForAsync(
            5000,
            (fun () -> api.Requests),
            fun requests ->
              requests
              |> List.exists(fun req ->
                req.Method = "PUT" && req.Target = "/api/v1/guilds/rust/read")
          )

        Expect.isTrue markReadSent "PUT /api/v1/guilds/rust/read was never sent"

        let! missedCleared =
          waitForAsync(
            5000,
            (fun () -> window),
            fun root -> not(visibleNamed(root, "ExplorerGuildMissed-rust"))
          )

        Expect.isTrue
          missedCleared
          "Explorer missed count never cleared after read"

        let! status = probeUiAsync(fun () -> statusBarText window)

        Expect.isTrue
          (status |> Option.exists(fun text -> text.Contains "#rust"))
          "StatusBar never reflected active #rust guild"

        // Non-moderator board offers REPORT and opens GuildReportDialog; Escape closes it.
        let! reportVisible =
          waitForAsync(
            5000,
            (fun () -> window),
            fun root -> visibleNamed(root, "GuildTabReport")
          )

        Expect.isTrue
          reportVisible
          "REPORT button never appeared for non-moderator"

        do! clickNamed(window, "GuildTabReport")

        let! reportOpened =
          waitForAsync(
            5000,
            (fun () -> window),
            fun root ->
              visibleNamed(root, "GuildReportDialogCard")
              && mounted.OverlayOpen()
          )

        Expect.isTrue reportOpened "GuildReportDialog never opened"

        do! onUiAsync(fun () -> mounted.Send EditorRoot.Escape)

        let! reportClosed =
          waitForAsync(
            5000,
            (fun () -> window),
            fun root ->
              not(visibleNamed(root, "GuildReportDialogCard"))
              && not(mounted.OverlayOpen())
          )

        Expect.isTrue reportClosed "Escape did not close GuildReportDialog"

        do! closeEditor(window, mounted)
      })

    testCaseAsync
      "GuildTab inline members panel, moderator pins, and status bar mod/muted tags"
      (async {
        let api = guildMembershipApi()
        let! window, mounted = mountEditor api

        let! explorerReady =
          waitForAsync(
            8000,
            (fun () -> window),
            fun root -> visibleNamed(root, "ExplorerGuild-rust")
          )

        Expect.isTrue explorerReady "Explorer never listed #rust.guild"

        do! clickNamed(window, "ExplorerGuild-rust")

        let! boardReady =
          waitForAsync(
            8000,
            (fun () -> window),
            fun root ->
              visibleNamed(root, "GuildTabEdit")
              && visibleNamed(root, "GuildTabMembers")
              && visibleNamed(root, "GuildTabMute")
              && not(visibleNamed(root, "GuildTabReport"))
          )

        Expect.isTrue boardReady "moderated guild action bar was incomplete"

        let! status = probeUiAsync(fun () -> statusBarText window)

        Expect.isTrue
          (status
           |> Option.exists(fun text ->
             text.Contains "#rust"
             && text.Contains "muted"
             && text.Contains "mod"))
          "StatusBar missed #rust, muted, or mod tags"

        // Open inline collapsible members panel and load page 2.
        do! clickNamed(window, "GuildTabMembers")

        let! membersReady =
          waitForAsync(
            8000,
            (fun () -> window),
            fun root ->
              visibleNamed(root, "GuildTabMembersSection")
              && visibleNamed(root, "GuildMemberMod-kai-kou")
              && visibleNamed(root, "GuildTabMembersMore")
              && not(visibleNamed(root, "GuildMemberFollow-octocat"))
          )

        Expect.isTrue
          membersReady
          "inline members panel never rendered MOD and pager"

        do! clickNamed(window, "GuildTabMembersMore")

        let! page2Ready =
          waitForAsync(
            8000,
            (fun () -> window),
            fun root -> visibleNamed(root, "GuildMember-grace")
          )

        Expect.isTrue page2Ready "LOAD MORE did not load page 2 members"

        do! clickNamed(window, "GuildTabMembersClose")

        let! membersClosed =
          waitForAsync(
            5000,
            (fun () -> window),
            fun root -> not(visibleNamed(root, "GuildTabMembersSection"))
          )

        Expect.isTrue
          membersClosed
          "close button did not collapse members panel"

        // Moderator pin on an unpinned top-level commit sends PUT /commits/{id}/pin.
        let unpinnedId = "018f4c1e-8002-7c3a-9b2d-5e6f7a8b9c0d"
        let pinButton = $"GuildTabPin-{unpinnedId}"

        let! pinShown =
          waitForAsync(
            5000,
            (fun () -> window),
            fun root -> visibleNamed(root, pinButton)
          )

        Expect.isTrue pinShown "PIN button never appeared on top-level commit"

        do! clickNamed(window, pinButton)

        let! pinSent =
          waitForAsync(
            5000,
            (fun () -> api.Requests),
            fun requests ->
              requests
              |> List.exists(fun req ->
                req.Method = "PUT"
                && req.Target = $"/api/v1/guilds/rust/commits/{unpinnedId}/pin")
          )

        Expect.isTrue
          pinSent
          "PUT /api/v1/guilds/rust/commits/{id}/pin was never sent"

        // Moderator EDIT opens GuildFormDialog prefilled with the guild name.
        do! clickNamed(window, "GuildTabEdit")

        let! editOpened =
          waitForAsync(
            5000,
            (fun () -> window),
            fun root ->
              visibleNamed(root, "GuildFormDialogCard")
              && mounted.OverlayOpen()
              && boxTextNamed(root, "GuildFormName") = Some "Rustaceans"
          )

        Expect.isTrue editOpened "EDIT never opened prefilled GuildFormDialog"

        do! onUiAsync(fun () -> mounted.Send EditorRoot.Escape)

        let! editClosed =
          waitForAsync(
            5000,
            (fun () -> window),
            fun root ->
              not(visibleNamed(root, "GuildFormDialogCard"))
              && not(mounted.OverlayOpen())
          )

        Expect.isTrue editClosed "Escape did not close Edit GuildFormDialog"

        do! closeEditor(window, mounted)
      })

    testCaseAsync
      "GuildTab renders reply parent context, deleted parent fallback, and hides pin on replies"
      (async {
        let api = guildRepliesApi()
        let! window, mounted = mountEditor api

        let! explorerReady =
          waitForAsync(
            8000,
            (fun () -> window),
            fun root -> visibleNamed(root, "ExplorerGuild-rust")
          )

        Expect.isTrue explorerReady "Explorer never listed #rust.guild"

        do! clickNamed(window, "ExplorerGuild-rust")

        let liveReplyId = "018f4c1e-6f8a-7c3a-9b2d-5e6f7a8b9c0d"
        let deletedReplyId = "018f4c1e-8005-7c3a-9b2d-5e6f7a8b9c0d"

        let! repliesRendered =
          waitForAsync(
            8000,
            (fun () -> window),
            fun root ->
              visibleNamed(root, $"GuildTabReplyParent-{liveReplyId}")
              && visibleNamed(root, $"GuildTabOpenThread-{liveReplyId}")
              && visibleNamed(root, $"GuildTabReplyDeleted-{deletedReplyId}")
              && hasText(
                root,
                "// reply to @ada: Clippy pedantic caught a subtle bug."
              )
              && hasText(root, "// reply to [deleted commit]")
              && not(visibleNamed(root, $"GuildTabPin-{liveReplyId}"))
              && not(visibleNamed(root, $"GuildTabPin-{deletedReplyId}"))
          )

        Expect.isTrue
          repliesRendered
          "reply context lines, OPEN THREAD, or reply pin guard failed"

        do! clickNamed(window, $"GuildTabOpenThread-{liveReplyId}")

        let! threadOpened =
          waitForAsync(
            8000,
            (fun () -> window),
            fun root -> visibleNamed(root, $"EditorTab-{liveReplyId}")
          )

        Expect.isTrue
          threadOpened
          "OPEN THREAD did not open the reply thread tab"

        do! closeEditor(window, mounted)
      })

    testCaseAsync
      "ListTab queue renders guild mention chips that open the guild tab"
      (async {
        let api = guildMentionScheduledApi()
        let! window, mounted = mountEditor api

        let! queueReady =
          waitForAsync(
            8000,
            (fun () -> window),
            fun root -> visibleNamed(root, "ExplorerOpen-QUEUE")
          )

        Expect.isTrue queueReady "Explorer queue row never appeared"

        do! clickNamed(window, "ExplorerOpen-QUEUE")

        let! chipVisible =
          waitForAsync(
            8000,
            (fun () -> window),
            fun root ->
              visibleNamed(root, "EditorListTab-QUEUE")
              && (controlByName(root, "GuildMention")
                  |> Option.exists(fun button ->
                    button :? Button
                    && button.IsEffectivelyVisible
                    && hasText(button, "Rustaceans")))
          )

        Expect.isTrue
          chipVisible
          "scheduled queue did not render Rustaceans guild mention chip"

        do! clickNamed(window, "GuildMention")

        let! guildOpened =
          waitForAsync(
            8000,
            (fun () -> window),
            fun root -> visibleNamed(root, "EditorGuildTab-rust")
          )

        Expect.isTrue
          guildOpened
          "clicking #rust mention in scheduled queue did not open guild:rust tab"

        do! closeEditor(window, mounted)
      })

    testSequenced(
      testCaseAsync
        "EditorRoot create and pending guild modals, Palette commands, and Claim modal"
        (async {
          let pendingMode = ref false

          let api =
            FakeApi(fun request ->
              if
                request.Method = "POST" && request.Target = "/api/v1/guilds"
              then
                if pendingMode.Value then
                  {
                    Status = 202
                    Headers = []
                    Body = pendingGuildJson
                  }
                else
                  {
                    Status = 201
                    Headers = []
                    Body = createdGuildJson
                  }
              elif
                request.Method = "GET" && request.Target = "/api/v1/me/guilds"
              then
                ok joinedGuildsJson
              elif
                request.Method = "GET"
                && request.Target.StartsWith "/api/v1/guilds/rust"
              then
                ok pausedBoardJson
              elif
                request.Method = "GET"
                && request.Target.StartsWith "/api/v1/guilds/zig"
              then
                ok rustGuildBoardJson
              elif
                request.Method = "GET"
                && request.Target.StartsWith "/api/v1/guilds"
              then
                ok(guildsPageOf([ opsGuild ], 1, 1))
              elif
                request.Method = "PUT"
                && request.Target.StartsWith "/api/v1/guilds/"
              then
                ok "{}"
              elif request.Target.StartsWith "/api/v1/log/" then
                ok logPageJson
              else
                (match accountAnswer request with
                 | ValueSome answer -> answer
                 | ValueNone -> ok "{}"))

          let! window, mounted = mountEditor api

          let! explorerReady =
            waitForAsync(
              8000,
              (fun () -> window),
              fun root -> visibleNamed(root, "ExplorerNewGuild")
            )

          Expect.isTrue explorerReady "Explorer + new button never appeared"

          // 1. Explorer + new opens GuildFormDialog, Escape closes it.
          do! clickNamed(window, "ExplorerNewGuild")

          let! formOpened =
            waitForAsync(
              5000,
              (fun () -> window),
              fun root ->
                visibleNamed(root, "GuildFormDialogCard")
                && mounted.OverlayOpen()
            )

          Expect.isTrue formOpened "Explorer + new never opened GuildFormDialog"

          do! onUiAsync(fun () -> mounted.Send EditorRoot.Escape)

          let! formClosed =
            waitForAsync(
              5000,
              (fun () -> window),
              fun root ->
                not(visibleNamed(root, "GuildFormDialogCard"))
                && not(mounted.OverlayOpen())
            )

          Expect.isTrue formClosed "Escape did not close GuildFormDialog"

          // 2. Palette command "open buffer: GUILDS" opens GuildsTab with + NEW GUILD.
          do! onUiAsync(fun () -> mounted.Send EditorRoot.OpenPalette)

          let! paletteReady =
            waitForAsync(
              5000,
              (fun () -> window),
              fun root -> hasText(root, "open buffer: GUILDS")
            )

          Expect.isTrue
            paletteReady
            "Palette did not render open buffer: GUILDS"

          do!
            onUiAsync(fun () ->
              buttonWithText(window, "open buffer: GUILDS")
              |> Option.iter click)

          let! directoryOpened =
            waitForAsync(
              8000,
              (fun () -> window),
              fun root ->
                visibleNamed(root, "EditorGuildsTab")
                && visibleNamed(root, "GuildsTabNewGuild")
            )

          Expect.isTrue
            directoryOpened
            "Palette command did not open GUILDS buffer"

          // 3. + NEW GUILD creates a guild (201) -> opens guild:zig tab and refreshes joined guilds.
          let joinedBefore =
            api.Requests
            |> List.filter(fun r ->
              r.Method = "GET" && r.Target = "/api/v1/me/guilds")
            |> List.length

          do! clickNamed(window, "GuildsTabNewGuild")

          let! createReady =
            waitForAsync(
              5000,
              (fun () -> window),
              fun root -> visibleNamed(root, "GuildFormName")
            )

          Expect.isTrue createReady "+ NEW GUILD did not open GuildFormDialog"

          do! typeInto(window, "GuildFormName", "Zig")
          do! typeInto(window, "GuildFormDescription", "Systems language.")
          do! pickFirstEmojiFrom(window, "GuildFormEmoji")
          do! clickNamed(window, "GuildFormSubmit")

          let! zigTabOpened =
            waitForAsync(
              8000,
              (fun () -> window),
              fun root ->
                visibleNamed(root, "EditorGuildTab-zig")
                && not(visibleNamed(root, "GuildFormDialogCard"))
            )

          Expect.isTrue zigTabOpened "Create save did not open guild:zig tab"

          let! joinedRefreshed =
            waitForAsync(
              5000,
              (fun () -> api.Requests),
              fun requests ->
                let count =
                  requests
                  |> List.filter(fun r ->
                    r.Method = "GET" && r.Target = "/api/v1/me/guilds")
                  |> List.length

                count > joinedBefore
            )

          Expect.isTrue
            joinedRefreshed
            "Create save did not refresh joined guilds"

          // 4. Palette command "new guild" with 202 pending review shows EditorGuildNotice.
          pendingMode.Value <- true
          do! onUiAsync(fun () -> mounted.Send EditorRoot.OpenPalette)

          let! newGuildCmd =
            waitForAsync(
              5000,
              (fun () -> window),
              fun root -> hasText(root, "new guild")
            )

          Expect.isTrue newGuildCmd "Palette did not render new guild command"

          do!
            onUiAsync(fun () ->
              buttonWithText(window, "new guild") |> Option.iter click)

          let! formReopened =
            waitForAsync(
              5000,
              (fun () -> window),
              fun root -> visibleNamed(root, "GuildFormName")
            )

          Expect.isTrue
            formReopened
            "Palette new guild did not open GuildFormDialog"

          do! typeInto(window, "GuildFormName", "Pending")
          do! typeInto(window, "GuildFormDescription", "Pending description.")
          do! pickFirstEmojiFrom(window, "GuildFormEmoji")
          do! clickNamed(window, "GuildFormSubmit")

          let! noticeShown =
            waitForAsync(
              8000,
              (fun () -> window),
              fun root ->
                visibleNamed(root, "EditorGuildNotice")
                && hasText(
                  root,
                  "Your guild request is waiting for moderator review."
                )
            )

          Expect.isTrue noticeShown "Pending guild review notice never appeared"

          // 5. Paused guild offers CLAIM and opens GuildFormDialog.
          do! clickNamed(window, "ExplorerGuild-rust")

          let! claimVisible =
            waitForAsync(
              8000,
              (fun () -> window),
              fun root -> visibleNamed(root, "GuildTabClaim")
            )

          Expect.isTrue
            claimVisible
            "CLAIM button never appeared on paused guild"

          do! clickNamed(window, "GuildTabClaim")

          let! claimModalOpened =
            waitForAsync(
              5000,
              (fun () -> window),
              fun root ->
                visibleNamed(root, "GuildFormDialogCard")
                && mounted.OverlayOpen()
            )

          Expect.isTrue claimModalOpened "CLAIM never opened GuildFormDialog"

          do! onUiAsync(fun () -> mounted.Send EditorRoot.Escape)
          do! closeEditor(window, mounted)
        })
    )
  ]
