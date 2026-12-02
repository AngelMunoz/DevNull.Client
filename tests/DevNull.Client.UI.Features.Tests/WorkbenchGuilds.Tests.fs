module DevNull.Client.UI.Tests.WorkbenchGuilds

// The guilds feature in the workbench: the refs the rail adds, the
// center children they mount, the staging aim the composer opens with,
// and the shared board order both layouts read.

open System
open System.Collections.Generic
open Avalonia.Controls
open Avalonia.VisualTree
open Expecto
open FSharp.Control.Reactive
open MVUish.Avalonia

open DevNull.Client
open DevNull.Client.Components
open DevNull.Client.Core.Api
open DevNull.Client.Core.ApiTypes
open DevNull.Client.Core.Http
open DevNull.Client.GuildBoard
open DevNull.Client.ImageCache
open DevNull.Client.Workbench
open DevNull.Client.Stores
open DevNull.Client.UI.Tests.App
open DevNull.Client.UI.Tests.Fixtures
open DevNull.Client.UI.Tests.Guilds
open DevNull.Client.UI.Tests.Harness

let private now = DateTimeOffset(2026, 11, 12, 12, 0, 0, TimeSpan.Zero)

let private images = {
  new ImageCacheService with
    member _.Get(_url: string) = async { return None }
}

let private hostProps
  (env: TestEnv, initial: WorkbenchState)
  : WorkbenchHost.Props<TestEnv> = {
  Env = env
  Initial = initial
  Images = images
  Now = Observable.single now
  Zone = {
    Info = TimeZoneInfo.Utc
    Label = "UTC"
  }
  OnOpenAuthor = ignore
  OnOpenExternal = ignore
  OnStateChanged = ignore
  OnUseDefaultLayout = ignore
}

let private following =
  WorkbenchSettings.parse "following" |> WorkbenchState.refOf

let private emptyQueueJson =
  """{"data":[],"links":{"first":null,"last":null,"prev":null,"next":null},"meta":{"current_page":1,"from":0,"last_page":1,"path":"","per_page":20,"to":0,"total":0}}"""

let private clickButton(window: Window, name: string) =
  controlByName(window, name)
  |> Option.iter(function
    | :? Button as button -> click button
    | _ -> ())

let private textOf(window: Window, name: string) : string option =
  controlByName(window, name)
  |> Option.bind(function
    | :? TextBlock as block -> Option.ofObj block.Text
    | :? ContentControl as host ->
      host.GetVisualDescendants()
      |> Seq.tryPick(function
        | :? TextBlock as block -> Option.ofObj block.Text
        | _ -> None)
    | _ -> None)

let private visibleByName(window: Window, name: string) : bool =
  controlByName(window, name)
  |> Option.map effectiveVisible
  |> Option.defaultValue false

let private pausedBoardJson =
  let paused = {
    soloGuild with
        Handle = "paused"
        Name = "Paused Guild"
        IsPaused = true
        IsJoined = false
        IsMuted = false
  }

  sprintf
    """{"data":[%s],"links":{"next":null},"meta":{"current_page":1,"per_page":30},"guild":%s,"pinned_commit":null,"can_moderate":false}"""
    commitJson
    (rowJson paused)

let private replyLiveParentId = "018f4c1e-8101-7c3a-9b2d-5e6f7a8b9c0d"
let private replyDeletedParentId = "018f4c1e-8102-7c3a-9b2d-5e6f7a8b9c0d"

let private boardWithRepliesJson =
  let parentCommit =
    """{"id":"018f4c1e-8000-7c3a-9b2d-5e6f7a8b9c0d","short_hash":"100a000","body":"Root cause was a stale lease.","body_segments":[],"preview_segments":null,"mentions":[],"parent_id":null,"quoted_commit_id":null,"html_url":"https://dev-null.sh/@ada/018f4c1e-8000-7c3a-9b2d-5e6f7a8b9c0d","created_at":"2026-10-20T04:00:00Z","stars_count":4,"replies_count":1,"status":"approved","is_pinned":false,"pasteis_count":0,"starred":false,"author":{"id":"01a151db-7fee-727b-a7ce-c911a7550003","handle":"ada","name":"Ada","avatar_url":null,"lane":4},"images":[],"guild":{"handle":"rust","name":"Rustaceans","emoji":"🦀","icon_url":null}}"""

  let replyLive =
    sprintf
      """{"id":"%s","short_hash":"100a101","body":"Fixed the lease TTL.","body_segments":[],"preview_segments":null,"mentions":[],"parent_id":"018f4c1e-8000-7c3a-9b2d-5e6f7a8b9c0d","parent":%s,"quoted_commit_id":null,"html_url":"https://dev-null.sh/@kai-kou/%s","created_at":"2026-10-20T04:18:00Z","stars_count":1,"replies_count":0,"status":"approved","is_pinned":false,"pasteis_count":0,"starred":false,"author":{"id":"01a151db-7fee-727b-a7ce-c911a7550002","handle":"kai-kou","name":"Kai","avatar_url":null,"lane":2},"images":[],"guild":{"handle":"rust","name":"Rustaceans","emoji":"🦀","icon_url":null}}"""
      replyLiveParentId
      parentCommit
      replyLiveParentId

  let replyDeleted =
    sprintf
      """{"id":"%s","short_hash":"100a102","body":"Following up on the deleted parent.","body_segments":[],"preview_segments":null,"mentions":[],"parent_id":"018f4c1e-8009-7c3a-9b2d-5e6f7a8b9c0d","parent":null,"quoted_commit_id":null,"html_url":"https://dev-null.sh/@ada/%s","created_at":"2026-10-20T04:19:00Z","stars_count":0,"replies_count":0,"status":"approved","is_pinned":false,"pasteis_count":0,"starred":false,"author":{"id":"01a151db-7fee-727b-a7ce-c911a7550003","handle":"ada","name":"Ada","avatar_url":null,"lane":4},"images":[],"guild":{"handle":"rust","name":"Rustaceans","emoji":"🦀","icon_url":null}}"""
      replyDeletedParentId
      replyDeletedParentId

  let rootCommit =
    """{"id":"018f4c1e-8002-7c3a-9b2d-5e6f7a8b9c0d","short_hash":"100a002","body":"Top-level board commit.","body_segments":[],"preview_segments":null,"mentions":[],"parent_id":null,"quoted_commit_id":null,"html_url":"https://dev-null.sh/@ada/018f4c1e-8002-7c3a-9b2d-5e6f7a8b9c0d","created_at":"2026-10-20T04:20:00Z","stars_count":3,"replies_count":0,"status":"approved","is_pinned":false,"pasteis_count":0,"starred":false,"author":{"id":"01a151db-7fee-727b-a7ce-c911a7550003","handle":"ada","name":"Ada","avatar_url":null,"lane":4},"images":[],"guild":{"handle":"rust","name":"Rustaceans","emoji":"🦀","icon_url":null}}"""

  let pinnedCommit =
    """{"id":"018f4c1e-8001-7c3a-9b2d-5e6f7a8b9c0d","short_hash":"100a001","body":"Borrow checker saved my weekend.","body_segments":[],"preview_segments":null,"mentions":[],"parent_id":null,"quoted_commit_id":null,"html_url":"https://dev-null.sh/@kai-kou/018f4c1e-8001-7c3a-9b2d-5e6f7a8b9c0d","created_at":"2026-10-20T04:25:00Z","stars_count":5,"replies_count":1,"status":"approved","is_pinned":true,"pasteis_count":0,"starred":false,"author":{"id":"01a151db-7fee-727b-a7ce-c911a7550002","handle":"kai-kou","name":"Kai","avatar_url":null,"lane":2},"images":[],"guild":{"handle":"rust","name":"Rustaceans","emoji":"🦀","icon_url":null}}"""

  sprintf
    """{"data":[%s,%s,%s],"links":{"next":null},"meta":{"current_page":1,"per_page":30},"guild":{"handle":"rust","name":"Rustaceans","emoji":"🦀","icon_url":null,"description":"Systems programming without the footguns.","member_count":412,"is_joined":true,"is_muted":false,"is_paused":false,"html_url":"https://dev-null.sh/guilds/rust"},"pinned_commit":%s,"can_moderate":true}"""
    rootCommit
    replyLive
    replyDeleted
    pinnedCommit

/// The api the workbench walk reads: the log, the queue, the guild
/// directory, and the dev and rust boards.
let private guildsWorkbenchApi =
  FakeApi(fun request ->
    if request.Target.StartsWith "/api/v1/scheduled-commits" then
      ok emptyQueueJson
    elif request.Target = "/api/v1/me/guilds" then
      ok """{"data":[]}"""
    elif request.Target.StartsWith "/api/v1/guilds/dev" then
      ok(boardJsonOf(devGuild, [ commitJson ], 1, None))
    elif request.Target.StartsWith "/api/v1/guilds/rust" then
      ok(boardPageJson([ commitJson ], 1, None))
    elif request.Target.StartsWith "/api/v1/guilds" then
      ok(guildsPageOf([ devGuild ], 1, 1))
    elif request.Target.StartsWith "/api/v1/log/" then
      ok logPageJson
    elif request.Target.Contains "/replies" then
      ok repliesPageJson
    elif request.Target.StartsWith "/api/v1/commits/" then
      ok threadPageJson
    else
      ok "{}")

let private runEngine
  (
    props: WorkbenchHost.Props<TestEnv>,
    model: WorkbenchHost.Model,
    cmd: Cmd<WorkbenchHost.Msg>
  ) =
  let queue = Queue<WorkbenchHost.Msg>()

  let dispatch(msg: WorkbenchHost.Msg) = queue.Enqueue msg

  let fail(_: string, ex: exn) = failwith ex.Message

  cmd dispatch fail

  let rec loop(model: WorkbenchHost.Model) =
    if queue.Count = 0 then
      model
    else
      let msg = queue.Dequeue()
      let next, nextCmd = WorkbenchHost.update(props, msg, model)
      nextCmd dispatch fail
      loop next

  loop model

let private release(model: WorkbenchHost.Model) =
  model.History |> Option.iter(fun child -> child.Handle.Dispose())
  model.Inspector |> Option.iter(fun child -> child.Handle.Dispose())
  model.Guild |> Option.iter(fun child -> child.Handle.Dispose())

  model.GuildRegistry |> Option.iter(fun child -> child.Handle.Dispose())

let private boardNodes =
  match LogPage.decode logPageJson with
  | Ok page -> page.Page.Items
  | Error failure -> failwith $"the canned log never decoded: {failure.Message}"

let tests =
  testList "workbench guilds" [
    testCase "the board order leads with the pinned commit once"
    <| fun () ->
      let head = boardNodes |> List.head

      let board = {
        GuildBoard.empty with
            Commits = boardNodes
            Pinned = Some head
      }

      let ordered = GuildBoard.ordered board

      Expect.equal (ordered |> List.head) (head, true) "the pinned row leads"

      Expect.equal
        (ordered |> List.filter snd |> List.length)
        1
        "the pinned commit stands once"

      Expect.equal ordered.Length boardNodes.Length "the pin added no row"

    testCase "a board without a pin keeps its rows plain"
    <| fun () ->
      let board = {
        GuildBoard.empty with
            Commits = boardNodes
      }

      Expect.equal
        (GuildBoard.ordered board)
        (boardNodes |> List.map(fun node -> node, false))
        "the plain order"

    testCaseAsync
      "the guild refs mount one center child at a time"
      (async {
        let! (registry, board, backToHistory) =
          probeUiAsync(fun () ->
            let env = TestEnv(signedInStore(), guildsWorkbenchApi :> IHttp)

            let props = hostProps(env, WorkbenchSettings.initial)
            let model, cmd = WorkbenchHost.init props
            let model = runEngine(props, model, cmd)

            let model, cmd =
              WorkbenchHost.update(
                props,
                WorkbenchHost.RefSelected Build.guilds,
                model
              )

            let model = runEngine(props, model, cmd)

            let registry =
              model.GuildRegistry.IsSome
              && model.LiveGuildRegistry = 1
              && model.LiveHistory = 0

            let model, cmd =
              WorkbenchHost.update(
                props,
                WorkbenchHost.RefSelected(Build.guild "rust"),
                model
              )

            let model = runEngine(props, model, cmd)

            let board =
              model.Guild
              |> Option.map _.GuildHandle
              |> Option.defaultValue ""
              |> (=) "rust"
              && model.LiveGuild = 1
              && model.LiveGuildRegistry = 0

            let model, cmd =
              WorkbenchHost.update(
                props,
                WorkbenchHost.RefSelected following,
                model
              )

            let model = runEngine(props, model, cmd)

            let backToHistory =
              model.History.IsSome
              && model.LiveHistory = 1
              && model.LiveGuild = 0

            release model
            registry, board, backToHistory)

        Expect.isTrue registry "the registry did not take the center"
        Expect.isTrue board "the guild board did not take the center"
        Expect.isTrue backToHistory "the history did not return"
      })

    testCaseAsync
      "a stored guild ref restores its board at start"
      (async {
        let! restored =
          probeUiAsync(fun () ->
            let initial = WorkbenchSettings.parse "guild:rust"

            let env = TestEnv(signedInStore(), guildsWorkbenchApi :> IHttp)
            let props = hostProps(env, initial)
            let model, cmd = WorkbenchHost.init props
            let model = runEngine(props, model, cmd)
            release model

            model.Guild |> Option.map _.GuildHandle |> Option.defaultValue "",
            model.LiveGuild)

        let handle, live = restored

        Expect.equal handle "rust" "the stored board"
        Expect.equal live 1 "the board program count"
      })

    testCase "the staging aim follows the open and the stage button"
    <| fun () ->
      let env = TestEnv(signedInStore(), guildsWorkbenchApi :> IHttp)
      let props = hostProps(env, WorkbenchSettings.initial)
      let model, _ = WorkbenchHost.init props

      // A plain ref opens staging without an aim.
      let plain, _ =
        WorkbenchHost.update(props, WorkbenchHost.StagingToggled, model)

      Expect.isTrue plain.StagingOpen "the staging area did not open"

      Expect.isNone plain.Staging.Aim "a plain ref aimed the composer"

      // A guild ref with its reported row aims the composer.
      let guilded = {
        model with
            Selected = Build.guild "rust"
            GuildRow = Some boardGuild
      }

      let aimed, _ =
        WorkbenchHost.update(props, WorkbenchHost.StagingToggled, guilded)

      Expect.equal aimed.Staging.Aim (Some "rust") "the aim did not land"

      // A paused board never aims: the post would be refused.
      let paused = {
        guilded with
            GuildRow = Some { boardGuild with IsPaused = true }
      }

      let calm, _ =
        WorkbenchHost.update(props, WorkbenchHost.StagingToggled, paused)

      Expect.isNone calm.Staging.Aim "a paused board aimed the composer"

      // The stage button re-aims while staging stands open.
      let staged, _ =
        WorkbenchHost.update(props, WorkbenchHost.StageToGuild "rust", plain)

      Expect.isTrue staged.StagingOpen "the stage button did not open staging"

      Expect.equal
        staged.Staging.Aim
        (Some "rust")
        "the stage button did not aim"

    testCaseAsync
      "the rail reaches the registry and a board with staging aimed"
      (async {
        let api = guildsWorkbenchApi

        let! view, mounted =
          probeUiAsync(fun () ->
            let env = TestEnv(signedInStore(), api :> IHttp)

            let props = hostProps(env, WorkbenchSettings.initial)
            let view, handle = WorkbenchHost.mount(Harness.ui, props)
            view, handle :?> WorkbenchHost.MountedHost)

        let! window = mountAsync view

        // The rail's Guilds row opens the registry index.
        let! railReady =
          waitForAsync(
            8000,
            (fun () -> buttonWithText(window, "Guilds")),
            Option.isSome
          )

        Expect.isTrue railReady "the Guilds row never rendered"

        do!
          onUiAsync(fun () ->
            buttonWithText(window, "Guilds") |> Option.iter click)

        let! listed =
          waitForAsync(
            8000,
            (fun () -> window),
            fun root ->
              hasText(root, "GUILD REGISTRY · 74 guilds · page 1/1")
              && hasText(root, "Dev Guild")
              && hasText(root, "#dev")
          )

        Expect.isTrue listed "the registry never listed the directory"

        // A registry row opens the guild's board as the center log.
        do!
          onUiAsync(fun () ->
            buttonWithText(window, "Dev Guild") |> Option.iter click)

        let! boarded =
          waitForAsync(
            8000,
            (fun () -> window),
            fun root ->
              hasText(root, "pinned to board")
              && hasText(root, "It was DNS.")
              && hasText(root, "STAGE → #dev")
          )

        Expect.isTrue boarded "the board never landed"

        // The stage button opens the composer aimed at the board.
        do! onUiAsync(fun () -> clickButton(window, "GuildBoardStage"))

        let! staged =
          waitForAsync(
            8000,
            (fun () -> window),
            fun root ->
              hasText(root, "STAGING → #dev: no draft · 0 scheduled")
              && hasText(root, "Posting to #dev")
          )

        Expect.isTrue staged "the aimed composer never opened"

        do! onUiAsync(fun () -> (mounted :> IDisposable).Dispose())
      })

    testCaseAsync
      "tracked guilds show missed badges, mark read on open, and render the unseen divider"
      (async {
        let api =
          FakeApi(fun request ->
            if
              request.Method = "GET" && request.Target = "/api/v1/me/guilds"
            then
              ok joinedGuildsJson
            elif request.Target.StartsWith "/api/v1/scheduled-commits" then
              ok emptyQueueJson
            elif
              request.Method = "PUT"
              && request.Target = "/api/v1/guilds/rust/read"
            then
              ok "{}"
            elif
              request.Method = "GET"
              && request.Target.StartsWith "/api/v1/guilds/rust"
            then
              ok rustGuildBoardJson
            elif request.Target.StartsWith "/api/v1/log/" then
              ok logPageJson
            else
              ok "{}")

        let! view, mounted =
          probeUiAsync(fun () ->
            let env = TestEnv(signedInStore(), api :> IHttp)
            let props = hostProps(env, WorkbenchSettings.initial)
            let view, handle = WorkbenchHost.mount(Harness.ui, props)
            view, handle :?> WorkbenchHost.MountedHost)

        let! window = mountAsync view

        // Joined guilds appear under TRACKED GUILDS with total missed (142 + 4 = 146) on Guilds.
        let! trackedReady =
          waitForAsync(
            8000,
            (fun () -> window),
            fun root ->
              hasText(root, "TRACKED GUILDS")
              && hasText(root, "#rust")
              && hasText(root, "+142")
              && hasText(root, "#fsharp")
              && hasText(root, "+4")
              && hasText(root, "#nix")
              && (buttonWithText(root, "Guilds")
                  |> Option.exists(fun button -> hasText(button, "146")))
          )

        Expect.isTrue
          trackedReady
          "tracked guilds and missed badges never appeared"

        // Opening #rust marks it read, clears +142 locally, drops Guilds total to 4, and shows the unseen divider.
        do! onUiAsync(fun () -> clickButton(window, "TrackedGuild_rust"))

        let! readMarked =
          waitForAsync(
            8000,
            (fun () -> api.Requests),
            List.exists(fun req ->
              req.Method = "PUT" && req.Target = "/api/v1/guilds/rust/read")
          )

        Expect.isTrue readMarked "PUT /api/v1/guilds/rust/read was never sent"

        let! dividerAndCleared =
          waitForAsync(
            8000,
            (fun () -> window),
            fun root ->
              visibleByName(root, "GuildBoardUnseenDivider")
              && hasText(root, "──── NEW SINCE LAST FETCH ────")
              && hasText(root, "First read commit from yesterday.")
              && textOf(root, "TrackedGuildMissed_rust") = Some ""
              && (controlByName(root, "TrackedGuild_rust")
                  |> Option.exists(fun button -> hasText(button, "HEAD")))
              && (buttonWithText(root, "Guilds")
                  |> Option.exists(fun button -> hasText(button, "4")))
          )

        Expect.isTrue
          dividerAndCleared
          "the unseen divider, HEAD marker, or cleared missed badge never settled"

        do! onUiAsync(fun () -> (mounted :> IDisposable).Dispose())
      })

    testCaseAsync
      "registry supports inline join, leave, mute, and opening the new guild modal"
      (async {
        let api =
          FakeApi(fun request ->
            if
              request.Method = "GET" && request.Target = "/api/v1/me/guilds"
            then
              ok """{"data":[]}"""
            elif request.Target.StartsWith "/api/v1/scheduled-commits" then
              ok emptyQueueJson
            elif
              request.Method = "GET"
              && request.Target.StartsWith "/api/v1/guilds"
            then
              ok(guildsPageOf([ soloGuild ], 1, 1))
            elif
              (request.Method = "POST" || request.Method = "DELETE")
              && request.Target.StartsWith "/api/v1/guilds/solo/"
            then
              ok "{}"
            elif request.Target.StartsWith "/api/v1/log/" then
              ok logPageJson
            else
              ok "{}")

        let! view, mounted =
          probeUiAsync(fun () ->
            let env = TestEnv(signedInStore(), api :> IHttp)
            let props = hostProps(env, WorkbenchSettings.parse "guilds")
            let view, handle = WorkbenchHost.mount(Harness.ui, props)
            view, handle :?> WorkbenchHost.MountedHost)

        let! window = mountAsync view

        let! loaded =
          waitForAsync(
            8000,
            (fun () -> window),
            fun root ->
              visibleByName(root, "RegistryNewGuild")
              && textOf(root, "RegistryJoin_solo") = Some "JOIN"
              && textOf(root, "RegistryMute_solo") = Some "MUTE"
          )

        Expect.isTrue loaded "registry controls never appeared"

        // Mute flips MUTE -> UNMUTE and refreshes joined guilds.
        do! onUiAsync(fun () -> clickButton(window, "RegistryMute_solo"))

        let! muted =
          waitForAsync(
            8000,
            (fun () -> window),
            fun root -> textOf(root, "RegistryMute_solo") = Some "UNMUTE"
          )

        Expect.isTrue muted "mute toggle never flipped to UNMUTE"

        // Join clears mute, flips JOIN -> LEAVE, and hides the mute button.
        do! onUiAsync(fun () -> clickButton(window, "RegistryJoin_solo"))

        let! joined =
          waitForAsync(
            8000,
            (fun () -> window),
            fun root ->
              textOf(root, "RegistryJoin_solo") = Some "LEAVE"
              && controlByName(root, "RegistryMute_solo").IsNone
          )

        Expect.isTrue joined "join never flipped to LEAVE and cleared mute"

        // Leave flips LEAVE -> JOIN and reveals MUTE again.
        do! onUiAsync(fun () -> clickButton(window, "RegistryJoin_solo"))

        let! left =
          waitForAsync(
            8000,
            (fun () -> window),
            fun root ->
              textOf(root, "RegistryJoin_solo") = Some "JOIN"
              && textOf(root, "RegistryMute_solo") = Some "MUTE"
          )

        Expect.isTrue left "leave never flipped back to JOIN with MUTE"

        let joinedFetches =
          api.Requests
          |> List.filter(fun req ->
            req.Method = "GET" && req.Target = "/api/v1/me/guilds")
          |> List.length

        Expect.isGreaterThanOrEqual
          joinedFetches
          4
          "directory writes should refresh joined guilds"

        // + NEW GUILD opens GuildFormDialogLayer and Escape dismisses it.
        do! onUiAsync(fun () -> clickButton(window, "RegistryNewGuild"))

        let! formOpen =
          waitForAsync(
            8000,
            (fun () -> window),
            fun root ->
              visibleByName(root, "GuildFormDialogLayer")
              && visibleByName(root, "GuildFormDialogCard")
          )

        Expect.isTrue formOpen "new guild modal never opened"

        do! onUiAsync(fun () -> mounted.Send WorkbenchHost.EscapeRequested)

        let! formClosed =
          waitForAsync(
            8000,
            (fun () -> window),
            fun root -> not(visibleByName(root, "GuildFormDialogLayer"))
          )

        Expect.isTrue
          formClosed
          "EscapeRequested never closed the guild form modal"

        do! onUiAsync(fun () -> (mounted :> IDisposable).Dispose())
      })

    testCaseAsync
      "moderated board shows pin toggles on top-level commits only, reply context, and thread open"
      (async {
        let api =
          FakeApi(fun request ->
            if
              request.Method = "GET" && request.Target = "/api/v1/me/guilds"
            then
              ok joinedGuildsJson
            elif request.Target.StartsWith "/api/v1/scheduled-commits" then
              ok emptyQueueJson
            elif
              request.Method = "GET"
              && request.Target.StartsWith "/api/v1/guilds/rust"
            then
              ok boardWithRepliesJson
            elif
              (request.Method = "PUT" || request.Method = "DELETE")
              && request.Target.StartsWith "/api/v1/guilds/rust/"
            then
              ok "{}"
            elif request.Target.Contains "/replies" then
              ok repliesPageJson
            elif request.Target.StartsWith "/api/v1/commits/" then
              ok threadPageJson
            else
              ok "{}")

        let! view, mounted =
          probeUiAsync(fun () ->
            let env = TestEnv(signedInStore(), api :> IHttp)
            let props = hostProps(env, WorkbenchSettings.parse "guild:rust")
            let view, handle = WorkbenchHost.mount(Harness.ui, props)
            view, handle :?> WorkbenchHost.MountedHost)

        let! window = mountAsync view

        let pinnedId = "018f4c1e-8001-7c3a-9b2d-5e6f7a8b9c0d"
        let rootId = "018f4c1e-8002-7c3a-9b2d-5e6f7a8b9c0d"

        let! loaded =
          waitForAsync(
            8000,
            (fun () -> window),
            fun root ->
              visibleByName(root, "GuildBoardEdit")
              && not(visibleByName(root, "GuildBoardReport"))
              && not(visibleByName(root, "GuildBoardClaim"))
              && textOf(root, $"GuildBoardPin_{pinnedId}") = Some "UNPIN"
              && textOf(root, $"GuildBoardPin_{rootId}") = Some "PIN TO BOARD"
              && controlByName(root, $"GuildBoardPin_{replyLiveParentId}")
                  .IsNone
              && controlByName(root, $"GuildBoardPin_{replyDeletedParentId}")
                  .IsNone
              && (controlByName(root, $"GuildReplyParent_{replyLiveParentId}")
                  |> Option.exists(fun button ->
                    hasText(
                      button,
                      "↳ parent @ada: Root cause was a stale lease."
                    )))
              && textOf(root, $"GuildReplyParentDeleted_{replyDeletedParentId}") =
                Some "↳ parent commit deleted"
          )

        Expect.isTrue
          loaded
          "moderated board commands, top-level pin buttons, or reply parent bars did not render"

        // Unpin removes the pinned marker.
        do!
          onUiAsync(fun () -> clickButton(window, $"GuildBoardPin_{pinnedId}"))

        let! unpinned =
          waitForAsync(
            8000,
            (fun () -> api.Requests),
            List.exists(fun req ->
              req.Method = "DELETE"
              && req.Target = $"/api/v1/guilds/rust/commits/{pinnedId}/pin")
          )

        Expect.isTrue unpinned "DELETE pin was never sent"

        // Pin on the second top-level commit pins it to the board.
        do! onUiAsync(fun () -> clickButton(window, $"GuildBoardPin_{rootId}"))

        let! pinned =
          waitForAsync(
            8000,
            (fun () -> window),
            fun root ->
              textOf(root, $"GuildBoardPin_{rootId}") = Some "UNPIN"
              && hasText(root, "pinned to board")
          )

        Expect.isTrue pinned "PIN TO BOARD never pinned the top-level commit"

        // EDIT opens GuildFormDialogLayer in edit mode.
        do! onUiAsync(fun () -> clickButton(window, "GuildBoardEdit"))

        let! editOpen =
          waitForAsync(
            8000,
            (fun () -> window),
            fun root -> visibleByName(root, "GuildFormDialogLayer")
          )

        Expect.isTrue editOpen "EDIT button never opened the guild form dialog"

        do! onUiAsync(fun () -> mounted.Send WorkbenchHost.EscapeRequested)

        // OPEN THREAD on a reply opens ThreadRegion.
        do!
          onUiAsync(fun () ->
            clickButton(window, $"GuildOpenThread_{replyLiveParentId}"))

        let! threadOpened =
          waitForAsync(
            8000,
            (fun () -> window),
            fun root -> visibleByName(root, "ThreadRegion")
          )

        Expect.isTrue threadOpened "OPEN THREAD never opened ThreadRegion"

        do! onUiAsync(fun () -> (mounted :> IDisposable).Dispose())
      })

    testCaseAsync
      "members drawer mounts in the inspector region with pagination, MOD badge, follow toggle, and repository open"
      (async {
        let api =
          FakeApi(fun request ->
            if
              request.Method = "GET" && request.Target = "/api/v1/me/guilds"
            then
              ok joinedGuildsJson
            elif request.Target.StartsWith "/api/v1/scheduled-commits" then
              ok emptyQueueJson
            elif
              request.Method = "GET"
              && request.Target.StartsWith "/api/v1/guilds/rust/members"
            then
              if request.Target.Contains "page=2" then
                ok guildMembersNextPageJson
              else
                ok guildMembersPageJson
            elif
              request.Method = "GET"
              && request.Target.StartsWith "/api/v1/guilds/rust"
            then
              ok rustGuildBoardJson
            elif
              request.Method = "PUT"
              && request.Target = "/api/v1/guilds/rust/read"
            then
              ok "{}"
            elif
              (request.Method = "POST" || request.Method = "DELETE")
              && request.Target.StartsWith "/api/v1/users/"
            then
              ok "{}"
            elif request.Target = "/api/v1/users/kai-kou" then
              ok profileWithStatsJson
            elif request.Target.StartsWith "/api/v1/users/kai-kou/commits" then
              ok(commitsPageOf commitJson)
            else
              ok "{}")

        let! view, mounted =
          probeUiAsync(fun () ->
            let env = TestEnv(signedInStore(), api :> IHttp)
            let props = hostProps(env, WorkbenchSettings.parse "guild:rust")
            let view, handle = WorkbenchHost.mount(Harness.ui, props)
            view, handle :?> WorkbenchHost.MountedHost)

        let! window = mountAsync view

        let! boardReady =
          waitForAsync(
            8000,
            (fun () -> window),
            fun root ->
              visibleByName(root, "GuildBoardMembers")
              && not(visibleByName(root, "InspectorRegion"))
          )

        Expect.isTrue
          boardReady
          "board never rendered or inspector region started open"

        // Opening members reveals InspectorRegion and GuildMembersRegion.
        do! onUiAsync(fun () -> clickButton(window, "GuildBoardMembers"))

        let! pageOneReady =
          waitForAsync(
            8000,
            (fun () -> window),
            fun root ->
              visibleByName(root, "InspectorRegion")
              && visibleByName(root, "GuildMembersRegion")
              && hasText(root, "MEMBERS · #rust")
              && visibleByName(root, "GuildMemberMod_kai-kou")
              && textOf(root, "GuildMemberFollow_kai-kou") = Some "FOLLOW"
              && controlByName(root, "GuildMemberFollow_octocat").IsNone
              && visibleByName(root, "GuildMembersLoadMore")
          )

        Expect.isTrue
          pageOneReady
          "members drawer page 1, MOD badge, follow toggle, or viewer omission failed"

        // Follow toggle sends POST /follow and flips to FOLLOWING.
        do!
          onUiAsync(fun () -> clickButton(window, "GuildMemberFollow_kai-kou"))

        let! followed =
          waitForAsync(
            8000,
            (fun () -> window),
            fun root ->
              textOf(root, "GuildMemberFollow_kai-kou") = Some "FOLLOWING"
          )

        Expect.isTrue followed "member follow toggle never flipped to FOLLOWING"

        // LOAD MORE appends page 2 and hides LOAD MORE.
        do! onUiAsync(fun () -> clickButton(window, "GuildMembersLoadMore"))

        let! pageTwoReady =
          waitForAsync(
            8000,
            (fun () -> window),
            fun root ->
              visibleByName(root, "GuildMember_grace")
              && not(visibleByName(root, "GuildMembersLoadMore"))
          )

        Expect.isTrue pageTwoReady "LOAD MORE never appended page 2"

        // Closing the members drawer collapses InspectorRegion when no checkout stands.
        do! onUiAsync(fun () -> clickButton(window, "GuildMembersClose"))

        let! drawerClosed =
          waitForAsync(
            8000,
            (fun () -> window),
            fun root -> not(visibleByName(root, "InspectorRegion"))
          )

        Expect.isTrue drawerClosed "closing members never hid InspectorRegion"

        // Reopen and click @kai-kou to open RepositoryRef.
        do! onUiAsync(fun () -> clickButton(window, "GuildBoardMembers"))

        let! reopened =
          waitForAsync(
            8000,
            (fun () -> window),
            fun root -> visibleByName(root, "GuildMember_kai-kou")
          )

        Expect.isTrue reopened "members drawer never reopened"

        do! onUiAsync(fun () -> clickButton(window, "GuildMember_kai-kou"))

        let! repoOpened =
          waitForAsync(
            8000,
            (fun () -> window),
            fun root -> visibleByName(root, "RepositoryRegion")
          )

        Expect.isTrue
          repoOpened
          "clicking a member never opened RepositoryRegion"

        do! onUiAsync(fun () -> (mounted :> IDisposable).Dispose())
      })

    testCaseAsync
      "paused board hides stage, offers CLAIM and REPORT, and opens both modals"
      (async {
        let api =
          FakeApi(fun request ->
            if
              request.Method = "GET" && request.Target = "/api/v1/me/guilds"
            then
              ok """{"data":[]}"""
            elif request.Target.StartsWith "/api/v1/scheduled-commits" then
              ok emptyQueueJson
            elif
              request.Method = "GET"
              && request.Target.StartsWith "/api/v1/guilds/paused"
            then
              ok pausedBoardJson
            else
              ok "{}")

        let! view, mounted =
          probeUiAsync(fun () ->
            let env = TestEnv(signedInStore(), api :> IHttp)
            let props = hostProps(env, WorkbenchSettings.parse "guild:paused")
            let view, handle = WorkbenchHost.mount(Harness.ui, props)
            view, handle :?> WorkbenchHost.MountedHost)

        let! window = mountAsync view

        let! pausedReady =
          waitForAsync(
            8000,
            (fun () -> window),
            fun root ->
              visibleByName(root, "GuildBoardPaused")
              && not(visibleByName(root, "GuildBoardStage"))
              && not(visibleByName(root, "GuildBoardEdit"))
              && visibleByName(root, "GuildBoardClaim")
              && visibleByName(root, "GuildBoardReport")
          )

        Expect.isTrue pausedReady "paused board command strip did not match"

        // CLAIM opens GuildFormDialogLayer; Escape closes it.
        do! onUiAsync(fun () -> clickButton(window, "GuildBoardClaim"))

        let! claimOpen =
          waitForAsync(
            8000,
            (fun () -> window),
            fun root -> visibleByName(root, "GuildFormDialogLayer")
          )

        Expect.isTrue claimOpen "CLAIM never opened GuildFormDialogLayer"

        do! onUiAsync(fun () -> mounted.Send WorkbenchHost.EscapeRequested)

        // REPORT opens GuildReportDialogLayer; Escape closes it.
        do! onUiAsync(fun () -> clickButton(window, "GuildBoardReport"))

        let! reportOpen =
          waitForAsync(
            8000,
            (fun () -> window),
            fun root ->
              visibleByName(root, "GuildReportDialogLayer")
              && visibleByName(root, "GuildReportDialogCard")
          )

        Expect.isTrue reportOpen "REPORT never opened GuildReportDialogLayer"

        do! onUiAsync(fun () -> mounted.Send WorkbenchHost.EscapeRequested)

        let! reportClosed =
          waitForAsync(
            8000,
            (fun () -> window),
            fun root -> not(visibleByName(root, "GuildReportDialogLayer"))
          )

        Expect.isTrue
          reportClosed
          "EscapeRequested never closed GuildReportDialogLayer"

        do! onUiAsync(fun () -> (mounted :> IDisposable).Dispose())
      })

    testCaseAsync
      "scheduled commit guild mentions and Following attribution chips open GuildRef"
      (async {
        let api =
          FakeApi(fun request ->
            if request.Target.StartsWith "/api/v1/scheduled-commits" then
              ok guildMentionScheduledListJson
            elif request.Target = "/api/v1/me/guilds" then
              ok joinedGuildsJson
            elif
              request.Method = "PUT"
              && request.Target = "/api/v1/guilds/rust/read"
            then
              ok "{}"
            elif
              request.Method = "GET"
              && request.Target.StartsWith "/api/v1/guilds/rust"
            then
              ok rustGuildBoardJson
            elif
              request.Method = "GET"
              && request.Target.StartsWith "/api/v1/log/following"
            then
              ok followingJoinedLogJson
            elif request.Target.StartsWith "/api/v1/log/" then
              ok logPageJson
            else
              ok "{}")

        let! view, mounted =
          probeUiAsync(fun () ->
            let env = TestEnv(signedInStore(), api :> IHttp)
            let props = hostProps(env, WorkbenchSettings.initial)
            let view, handle = WorkbenchHost.mount(Harness.ui, props)
            view, handle :?> WorkbenchHost.MountedHost)

        let! window = mountAsync view

        // Open staging and click the #rust GuildMention chip inside the scheduled commit body.
        do! onUiAsync(fun () -> clickButton(window, "StagingToggle"))

        let! mentionReady =
          waitForAsync(
            8000,
            (fun () -> window),
            fun root -> visibleByName(root, "GuildMention")
          )

        Expect.isTrue
          mentionReady
          "scheduled commit body never rendered the #rust GuildMention chip"

        do! onUiAsync(fun () -> clickButton(window, "GuildMention"))

        let! openedRust =
          waitForAsync(
            8000,
            (fun () -> window),
            fun root ->
              visibleByName(root, "GuildRegion") && hasText(root, "Rustaceans")
          )

        Expect.isTrue
          openedRust
          "clicking the scheduled commit GuildMention chip never opened GuildRef"

        // Return to Following and click the joined-guild attribution chip.
        do!
          onUiAsync(fun () -> mounted.Send(WorkbenchHost.RefSelected following))

        let! attributionReady =
          waitForAsync(
            8000,
            (fun () -> window),
            fun root -> visibleByName(root, "JoinedGuildLine")
          )

        Expect.isTrue
          attributionReady
          "Following commit never rendered its JoinedGuildLine attribution"

        do! onUiAsync(fun () -> clickButton(window, "GuildTag"))

        let! openedFromFollowing =
          waitForAsync(
            8000,
            (fun () -> window),
            fun root ->
              visibleByName(root, "GuildRegion") && hasText(root, "Rustaceans")
          )

        Expect.isTrue
          openedFromFollowing
          "clicking Following attribution never opened GuildRef"

        do! onUiAsync(fun () -> (mounted :> IDisposable).Dispose())
      })

    testCaseAsync
      "HistoryColumn preserves Flyout OnOpenGuild even when Session is None"
      (async {
        let opened = ResizeArray<string>()

        let api =
          FakeApi(fun request ->
            if request.Target.StartsWith "/api/v1/log/" then
              ok followingJoinedLogJson
            else
              ok "{}")

        let! view, handle =
          probeUiAsync(fun () ->
            let env = TestEnv(signedInStore(), api :> IHttp)

            let flyout: UserFlyout.Source = {
              Fetch = fun _ -> async { return None }
              OnOpen = ignore
              OnOpenOrg = ignore
              OnOpenTag = ignore
              OnOpenGuild = fun handle -> opened.Add handle
              Cache = images
            }

            let props: HistoryColumn.Props<TestEnv> = {
              Env = env
              Session = None
              Source = LogSource Following
              KeyFile = ""
              ViewerId = ""
              Pasteis = false
              Images = images
              Flyout = ValueSome flyout
              Now = Observable.single now
              Refresh = Observable.empty
              Zone = {
                Info = TimeZoneInfo.Utc
                Label = "UTC"
              }
              LastVisit = None
              OnOpenExternal = ignore
              OnOpened = ignore
              OnReply = ignore
              OnQuote = ignore
              Restore = None
              OnReport = ignore
              OnDialog = ignore
            }

            Programs.runPage(Harness.ui, HistoryColumn.program props))

        let! window = mountAsync view

        let! chipShown =
          waitForAsync(
            8000,
            (fun () -> window),
            fun root -> visibleByName(root, "JoinedGuildLine")
          )

        Expect.isTrue chipShown "JoinedGuildLine never rendered without Session"

        do! onUiAsync(fun () -> clickButton(window, "GuildTag"))

        Expect.equal
          (opened |> Seq.toList)
          [ "rust" ]
          "OnOpenGuild did not fire when Session was None"

        do! onUiAsync(fun () -> handle.Dispose())
      })

    testCaseAsync
      "GuildFormSaved navigates on create, refreshes on edit, and GuildFormPending sets notice"
      (async {
        let! (navigatedToCreated, refreshedOnEdit, pendingNotice) =
          probeUiAsync(fun () ->
            let env = TestEnv(signedInStore(), guildsWorkbenchApi :> IHttp)
            let props = hostProps(env, WorkbenchSettings.parse "guilds")
            let model, cmd = WorkbenchHost.init props
            let model = runEngine(props, model, cmd)

            // Create saved from registry checks out the new guild ref.
            let opened, _ =
              WorkbenchHost.update(
                props,
                WorkbenchHost.GuildFormOpened GuildFormDialog.Create,
                model
              )

            let savedCreate, cmdCreate =
              WorkbenchHost.update(
                props,
                WorkbenchHost.GuildFormSaved boardGuild,
                opened
              )

            let afterCreate = runEngine(props, savedCreate, cmdCreate)

            let navigatedToCreated =
              afterCreate.GuildFormOpen.IsNone
              && afterCreate.Selected = Build.guild "rust"
              && (afterCreate.Guild |> Option.map _.GuildHandle) = Some "rust"

            // Edit saved while already on guild:rust keeps the board mounted and calls Refresh.
            let refreshed = ref false

            let withSpy = {
              afterCreate with
                  GuildFormOpen = Some(GuildFormDialog.Edit boardGuild)
                  Guild =
                    afterCreate.Guild
                    |> Option.map(fun child -> {
                      child with
                          Refresh = fun () -> refreshed.Value <- true
                    })
            }

            let savedEdit, cmdEdit =
              WorkbenchHost.update(
                props,
                WorkbenchHost.GuildFormSaved boardGuild,
                withSpy
              )

            let afterEdit = runEngine(props, savedEdit, cmdEdit)

            let refreshedOnEdit =
              afterEdit.GuildFormOpen.IsNone && refreshed.Value

            // Pending closes the modal and records the notice.
            let pending, _ =
              WorkbenchHost.update(
                props,
                WorkbenchHost.GuildFormPending "Awaiting moderation.",
                {
                  afterEdit with
                      GuildFormOpen = Some GuildFormDialog.Create
                }
              )

            let pendingNotice =
              pending.GuildFormOpen.IsNone
              && pending.Notice = Some "Awaiting moderation."

            release afterEdit
            navigatedToCreated, refreshedOnEdit, pendingNotice)

        Expect.isTrue
          navigatedToCreated
          "GuildFormSaved on create did not check out the created guild"

        Expect.isTrue
          refreshedOnEdit
          "GuildFormSaved on edit did not refresh the open board"

        Expect.isTrue
          pendingNotice
          "GuildFormPending did not close the modal and set Notice"
      })
  ]
