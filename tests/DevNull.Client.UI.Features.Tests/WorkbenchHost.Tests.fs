module DevNull.Client.UI.Tests.WorkbenchHostTests

open System
open System.Collections.Generic
open Avalonia.Controls
open Avalonia.VisualTree
open Expecto
open FSharp.Control.Reactive
open MVUish.Avalonia

open DevNull.Client.Core.ApiTypes
open DevNull.Client.Core.Http
open DevNull.Client.Formatting
open DevNull.Client.ImageCache
open DevNull.Client.Workbench
open DevNull.Client.Stores
open DevNull.Client.UI.Tests.Fixtures
open DevNull.Client.UI.Tests.Harness

let private now = DateTimeOffset(2026, 11, 12, 12, 0, 0, TimeSpan.Zero)

let private checkoutA = "018f4c1e-6f8a-7c3a-9b2d-5e6f7a8b9c0d"
let private checkoutB = "018f4c1e-9999-7c3a-9b2d-5e6f7a8b9c0d"

let private api =
  FakeApi(fun request ->
    if request.Target.StartsWith "/api/v1/log/" then
      ok logPageJson
    elif request.Target.Contains "/replies" then
      ok repliesPageJson
    elif request.Target.StartsWith "/api/v1/commits/" then
      ok threadPageJson
    else
      ok "{}")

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

let private latest = WorkbenchSettings.parse "latest" |> WorkbenchState.refOf

let private trending =
  WorkbenchSettings.parse "trending" |> WorkbenchState.refOf

let private repository =
  WorkbenchSettings.parse "repository:octocat" |> WorkbenchState.refOf

let private notifications =
  WorkbenchSettings.parse "notifications" |> WorkbenchState.refOf

let private followingCommit =
  match LogPage.decode logPageJson with
  | Ok page ->
    match page.Page.Items with
    | LiveCommit commit :: _ -> commit
    | _ -> failwith "the canned log carries no live commit"
  | Error failure -> failwith $"the canned log never decoded: {failure.Message}"

let private emptyQueueJson =
  """{"data":[],"links":{"first":null,"last":null,"prev":null,"next":null},"meta":{"current_page":1,"from":0,"last_page":1,"path":"","per_page":20,"to":0,"total":0}}"""

let private countingApi() =
  FakeApi(fun request ->
    if request.Target.StartsWith "/api/v1/scheduled-commits" then
      ok emptyQueueJson
    elif request.Target.StartsWith "/api/v1/log/" then
      ok logPageJson
    elif request.Target.Contains "/replies" then
      ok repliesPageJson
    elif request.Target.StartsWith "/api/v1/commits/" then
      ok threadPageJson
    else
      ok "{}")

let private repositoryApi =
  FakeApi(fun request ->
    if request.Target = "/api/v1/users/octocat" then
      ok profileWithStatsJson
    elif request.Target.StartsWith "/api/v1/users/octocat/commits" then
      ok(commitsPageOf commitJson)
    elif request.Target.Contains "/followers" then
      ok followersPageJson
    elif request.Target.Contains "/following" then
      ok followingPageJson
    elif
      (request.Method = "POST" || request.Method = "DELETE")
      && request.Target.EndsWith "/follow"
    then
      ok ""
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

let tests =
  testList "workbench host" [
    testCaseAsync
      "the host keeps one history program and restores each place"
      (async {
        let! observations, finalLive =
          probeUiAsync(fun () ->
            let env = TestEnv(signedInStore(), api :> IHttp)
            let props = hostProps(env, WorkbenchSettings.initial)
            let model, cmd = WorkbenchHost.init props
            let model = runEngine(props, model, cmd)

            Expect.equal model.LiveHistory 1 "the first history program"

            let place: HistoryColumn.Place = {
              Anchor =
                ValueSome {
                  Key = "head-a"
                  Offset = 120.0
                  Entry = ValueNone
                }
              Head = Some "head-a"
            }

            let model, _ =
              WorkbenchHost.update(
                props,
                WorkbenchHost.HistoryReported(
                  following,
                  { Place = place; FetchedAt = Some now }
                ),
                model
              )

            let switches = [
              latest
              following
              trending
              latest
              following
              trending
              latest
              following
              trending
              following
            ]

            let observations, finalModel =
              switches
              |> List.fold
                (fun (seen, model) entry ->
                  let next, cmd =
                    WorkbenchHost.update(
                      props,
                      WorkbenchHost.RefSelected entry,
                      model
                    )

                  let next = runEngine(props, next, cmd)

                  let restore = next.History |> Option.bind _.Restore

                  let live = next.LiveHistory
                  let checkout = next.CheckoutId
                  (entry, live, restore, checkout) :: seen, next)
                ([], model)
              |> fun (seen, finalModel) -> List.rev seen, finalModel

            finalModel.History
            |> Option.iter(fun child -> child.Handle.Dispose())

            finalModel.Inspector
            |> Option.iter(fun child -> child.Handle.Dispose())

            observations, finalModel.LiveHistory)

        Expect.isTrue
          (observations |> List.forall(fun (_, live, _, _) -> live <= 1))
          "a second history program stayed live"

        Expect.equal finalLive 1 "the last history program"

        Expect.isTrue
          (observations
           |> List.exists(fun (entry, _, restore, _) ->
             entry = following
             && restore =
               Some {
                 Anchor =
                   ValueSome {
                     Key = "head-a"
                     Offset = 120.0
                     Entry = ValueNone
                   }
                 Head = Some "head-a"
               }))
          "the saved place never came back"

        Expect.isTrue
          (observations
           |> List.forall(fun (_, _, _, checkout) -> checkout.IsNone))
          "a ref switch changed the checkout"
      })

    testCaseAsync
      "the host disposes and restarts the inspector on a checkout change"
      (async {
        let! state =
          probeUiAsync(fun () ->
            let initial = WorkbenchSettings.parse("following|" + checkoutA)

            let env = TestEnv(signedInStore(), api :> IHttp)
            let props = hostProps(env, initial)
            let model, cmd = WorkbenchHost.init props
            let model = runEngine(props, model, cmd)

            let first = model.Inspector

            let model, cmd =
              WorkbenchHost.update(
                props,
                WorkbenchHost.CheckoutSet(Some checkoutB),
                model
              )

            let model = runEngine(props, model, cmd)
            let second = model.Inspector

            let changed =
              match first, second with
              | Some left, Some right ->
                left.CommitId = checkoutA
                && right.CommitId = checkoutB
                && not(obj.ReferenceEquals(left.View, right.View))
              | _ -> false

            let model, cmd =
              WorkbenchHost.update(
                props,
                WorkbenchHost.CheckoutSet None,
                model
              )

            let model = runEngine(props, model, cmd)
            let cleared = model.Inspector.IsNone && model.LiveInspector = 0

            let model, cmd =
              WorkbenchHost.update(
                props,
                WorkbenchHost.CheckoutSet(Some checkoutA),
                model
              )

            let model = runEngine(props, model, cmd)

            model.Inspector |> Option.iter(fun child -> child.Handle.Dispose())

            changed,
            cleared,
            model.Inspector |> Option.map _.CommitId,
            model.LiveInspector)

        let changed, cleared, finalCheckout, finalLive = state

        Expect.isTrue changed "the inspector did not restart on the new id"
        Expect.isTrue cleared "the inspector did not stop on no id"
        Expect.equal finalCheckout (Some checkoutA) "the last checkout"
        Expect.equal finalLive 1 "the last inspector program"
      })

    testCase
      "a second click on the active ref clears its saved place"
      (fun () ->
        let env = TestEnv(signedInStore(), api :> IHttp)
        let props = hostProps(env, WorkbenchSettings.initial)
        let model, _ = WorkbenchHost.init props

        let place: HistoryColumn.Place = {
          Anchor =
            ValueSome {
              Key = "head-a"
              Offset = 120.0
              Entry = ValueNone
            }
          Head = Some "head-a"
        }

        let model = {
          model with
              Places = model.Places |> Map.add following place
        }

        let next, _ =
          WorkbenchHost.update(
            props,
            WorkbenchHost.RefSelected following,
            model
          )

        Expect.isFalse
          (next.Places |> Map.containsKey following)
          "the active ref kept its saved place"

        Expect.isNone next.History "the active history stayed live")

    testCaseAsync
      "the host emits ref and checkout changes as plain state"
      (async {
        let! states =
          probeUiAsync(fun () ->
            let env = TestEnv(signedInStore(), api :> IHttp)
            let states = ResizeArray<WorkbenchState>()

            let props = {
              hostProps(env, WorkbenchSettings.initial) with
                  OnStateChanged = states.Add
            }

            let model, cmd = WorkbenchHost.init props
            let model = runEngine(props, model, cmd)

            let model, cmd =
              WorkbenchHost.update(
                props,
                WorkbenchHost.RefSelected latest,
                model
              )

            let model = runEngine(props, model, cmd)

            let model, cmd =
              WorkbenchHost.update(
                props,
                WorkbenchHost.CheckoutSet(Some checkoutA),
                model
              )

            let model = runEngine(props, model, cmd)

            model.History |> Option.iter(fun child -> child.Handle.Dispose())

            model.Inspector |> Option.iter(fun child -> child.Handle.Dispose())

            states |> Seq.map WorkbenchSettings.store |> Seq.toList)

        Expect.equal
          states
          [ "latest"; "latest|" + checkoutA ]
          "the state changes did not ride the sink"
      })

    testCaseAsync
      "the mount handle ends every child it recorded"
      (async {
        let! _view, mounted =
          probeUiAsync(fun () ->
            let env = TestEnv(signedInStore(), api :> IHttp)
            let props = hostProps(env, WorkbenchSettings.initial)
            let view, handle = WorkbenchHost.mount(Harness.ui, props)
            view, handle :?> WorkbenchHost.MountedHost)

        let! first =
          waitForAsync(
            5000,
            (fun () -> mounted.LiveHistory),
            fun live -> live = 1
          )

        Expect.isTrue first "the first history program never landed"

        Expect.isTrue
          (mounted.Created.Length >= 1)
          "no child handle was recorded"

        let sendAsync(msg: WorkbenchHost.Msg, expectedCreated: int) = async {
          do! onUiAsync(fun () -> mounted.Send msg)

          let! grown =
            waitForAsync(
              5000,
              (fun () -> mounted.Created.Length),
              fun count -> count >= expectedCreated
            )

          Expect.isTrue
            grown
            $"the child handle count stopped at {mounted.Created.Length}"
        }

        do! sendAsync(WorkbenchHost.RefSelected latest, 2)

        let! historyOne =
          waitForAsync(
            5000,
            (fun () -> mounted.LiveHistory),
            fun live -> live = 1
          )

        Expect.isTrue
          historyOne
          "the second history program did not stay single"

        do! sendAsync(WorkbenchHost.CheckoutSet(Some checkoutA), 3)

        let! inspectorOne =
          waitForAsync(
            5000,
            (fun () -> mounted.LiveInspector),
            fun live -> live = 1
          )

        Expect.isTrue inspectorOne "the first inspector program never landed"

        do! sendAsync(WorkbenchHost.RefSelected trending, 4)

        do! sendAsync(WorkbenchHost.CheckoutSet(Some checkoutB), 5)
        do! sendAsync(WorkbenchHost.RefSelected following, 6)

        do! onUiAsync(fun () -> mounted.Send(WorkbenchHost.CheckoutSet None))

        let! inspectorGone =
          waitForAsync(
            5000,
            (fun () -> mounted.LiveInspector),
            fun live -> live = 0
          )

        Expect.isTrue inspectorGone "the inspector did not stop on no id"

        do! sendAsync(WorkbenchHost.CheckoutSet(Some checkoutA), 7)

        let created = mounted.Created

        do!
          onUiAsync(fun () ->
            (mounted :> IDisposable).Dispose()
            (mounted :> IDisposable).Dispose())

        Expect.isTrue
          (created |> List.forall(fun handle -> handle.Disposed))
          "a child handle the mount saw stayed live"

        Expect.equal mounted.LiveHistory 0 "the history count stayed up"
        Expect.equal mounted.LiveInspector 0 "the inspector count stayed up"
        Expect.isTrue mounted.HostDisposed "the host handle stayed live"
      })

    testCase "the staging strip opens and closes"
    <| fun () ->
      let env = TestEnv(signedInStore(), api :> IHttp)
      let props = hostProps(env, WorkbenchSettings.initial)
      let model, _ = WorkbenchHost.init props

      Expect.isFalse model.StagingOpen "the staging area starts closed"

      let opened, _ =
        WorkbenchHost.update(props, WorkbenchHost.StagingToggled, model)

      Expect.isTrue opened.StagingOpen "the staging area did not open"

      let closed, _ =
        WorkbenchHost.update(props, WorkbenchHost.StagingToggled, opened)

      Expect.isFalse closed.StagingOpen "the staging area did not close"

    testCase "a quote opens the staging area with its target"
    <| fun () ->
      let env = TestEnv(signedInStore(), api :> IHttp)
      let props = hostProps(env, WorkbenchSettings.initial)
      let model, _ = WorkbenchHost.init props

      let quoted, _ =
        WorkbenchHost.update(props, WorkbenchHost.Quote followingCommit, model)

      Expect.isTrue quoted.StagingOpen "the quote did not open staging"

      Expect.equal
        quoted.Staging.Quote
        (Some followingCommit)
        "the quote target did not reach staging"

    testCase "the queue count feeds the refs tree row"
    <| fun () ->
      let env = TestEnv(signedInStore(), api :> IHttp)
      let props = hostProps(env, WorkbenchSettings.initial)
      let model, _ = WorkbenchHost.init props

      let page: ScheduledPage = {
        Items = []
        CurrentPage = 1
        LastPage = 1
        Total = 2
      }

      let loaded, _ =
        WorkbenchHost.update(props, WorkbenchHost.QueueFetched(Ok page), model)

      Expect.equal loaded.Staging.Queue.Total 2 "the queue total did not land"

      let scheduled =
        WorkbenchSettings.parse "scheduled" |> WorkbenchState.refOf

      let row =
        WorkbenchChrome.rows {
          Saved = 0
          Scheduled = loaded.Staging.Queue.Total
          Unread = 0
          Remotes = None
          GuildMissed = 0
        }
        |> List.find(fun entry -> entry.Ref = scheduled)

      Expect.equal
        row.Count
        (Some 2)
        "the scheduled row did not carry the count"

    testCaseAsync
      "a posted commit refreshes the shown history once"
      (async {
        let api = countingApi()

        let! _view, mounted =
          probeUiAsync(fun () ->
            let env = TestEnv(signedInStore(), api :> IHttp)
            let props = hostProps(env, WorkbenchSettings.initial)
            let view, handle = WorkbenchHost.mount(Harness.ui, props)
            view, handle :?> WorkbenchHost.MountedHost)

        let logCount() =
          api.Requests
          |> List.filter(fun request ->
            request.Target.StartsWith "/api/v1/log/")
          |> List.length

        let! first = waitForAsync(5000, logCount, fun count -> count >= 1)

        Expect.isTrue first "the first history read never landed"

        do!
          onUiAsync(fun () ->
            mounted.Send(WorkbenchHost.StagingPosted followingCommit))

        let! second = waitForAsync(5000, logCount, fun count -> count >= 2)

        Expect.isTrue second "the post did not refresh the history"

        do! settleAsync()

        Expect.equal
          (logCount())
          2
          "the post refreshed the history more than once"

        do! onUiAsync(fun () -> (mounted :> IDisposable).Dispose())
      })

    testCaseAsync
      "the thread back keeps the history program and its place"
      (async {
        let! (sameDuring,
              sameAfter,
              opened,
              placeKept,
              liveHistory,
              liveThread,
              threadId) =
          probeUiAsync(fun () ->
            let env = TestEnv(signedInStore(), api :> IHttp)
            let props = hostProps(env, WorkbenchSettings.initial)
            let model, cmd = WorkbenchHost.init props
            let model = runEngine(props, model, cmd)

            let historyHandle = model.History |> Option.map _.Handle

            let sameHandle(candidate: IDisposable option) =
              match historyHandle, candidate with
              | Some left, Some right -> obj.ReferenceEquals(left, right)
              | None, None -> true
              | _ -> false

            let place: HistoryColumn.Place = {
              Anchor =
                ValueSome {
                  Key = "head-a"
                  Offset = 222.0
                  Entry = ValueNone
                }
              Head = Some "head-a"
            }

            let model, _ =
              WorkbenchHost.update(
                props,
                WorkbenchHost.HistoryReported(
                  following,
                  { Place = place; FetchedAt = Some now }
                ),
                model
              )

            let model, cmd =
              WorkbenchHost.update(
                props,
                WorkbenchHost.OpenThread checkoutA,
                model
              )

            let model = runEngine(props, model, cmd)

            let during = model.History |> Option.map _.Handle

            let opened =
              model.ThreadId = Some checkoutA
              && model.CheckoutId = Some checkoutA
              && model.LiveThread = 1

            let model, cmd =
              WorkbenchHost.update(props, WorkbenchHost.ThreadClosed, model)

            let model = runEngine(props, model, cmd)

            let after = model.History |> Option.map _.Handle

            let placeKept =
              model.Places
              |> Map.tryFind following
              |> Option.exists(fun kept -> kept.Anchor = place.Anchor)

            model.History |> Option.iter(fun child -> child.Handle.Dispose())

            model.Inspector |> Option.iter(fun child -> child.Handle.Dispose())

            model.Thread |> Option.iter(fun child -> child.Handle.Dispose())

            sameHandle during,
            sameHandle after,
            opened,
            placeKept,
            model.LiveHistory,
            model.LiveThread,
            model.ThreadId)

        Expect.isTrue sameDuring "the thread open replaced the history program"

        Expect.isTrue sameAfter "the thread back replaced the history program"
        Expect.isTrue opened "the thread did not open its checkout"
        Expect.isTrue placeKept "the thread back dropped the history place"
        Expect.equal liveHistory 1 "the history program count changed"
        Expect.equal liveThread 0 "the thread program stayed live"
        Expect.isNone threadId "the thread id stayed"
      })

    testCaseAsync
      "a repository ref keeps the history place on the way back"
      (async {
        let! (opened,
              listOpen,
              restored,
              placeKept,
              liveHistory,
              liveRepository,
              repositoryGone) =
          probeUiAsync(fun () ->
            let env = TestEnv(signedInStore(), repositoryApi :> IHttp)
            let props = hostProps(env, WorkbenchSettings.initial)
            let model, cmd = WorkbenchHost.init props
            let model = runEngine(props, model, cmd)

            let place: HistoryColumn.Place = {
              Anchor =
                ValueSome {
                  Key = "head-r"
                  Offset = 333.0
                  Entry = ValueNone
                }
              Head = Some "head-r"
            }

            let model, _ =
              WorkbenchHost.update(
                props,
                WorkbenchHost.HistoryReported(
                  following,
                  { Place = place; FetchedAt = Some now }
                ),
                model
              )

            let model, cmd =
              WorkbenchHost.update(
                props,
                WorkbenchHost.RefSelected repository,
                model
              )

            let model = runEngine(props, model, cmd)

            let opened =
              model.Repository
              |> Option.map _.RepositoryHandle
              |> Option.defaultValue ""
              |> (=) "octocat"
              && model.History.IsNone
              && model.LiveHistory = 0
              && model.LiveRepository = 1

            let model, _ =
              WorkbenchHost.update(
                props,
                WorkbenchHost.RepositoryListChanged true,
                model
              )

            let listOpen = model.RepositoryListOpen

            let model, cmd =
              WorkbenchHost.update(
                props,
                WorkbenchHost.RefSelected following,
                model
              )

            let model = runEngine(props, model, cmd)

            let restored = model.History |> Option.bind _.Restore

            let placeKept =
              model.Places
              |> Map.tryFind following
              |> Option.exists(fun kept -> kept.Anchor = place.Anchor)

            let repositoryGone =
              model.Repository.IsNone && model.LiveRepository = 0

            model.History |> Option.iter(fun child -> child.Handle.Dispose())

            model.Inspector |> Option.iter(fun child -> child.Handle.Dispose())

            model.Repository
            |> Option.iter(fun child -> child.Handle.Dispose())

            opened,
            listOpen,
            restored,
            placeKept,
            model.LiveHistory,
            model.LiveRepository,
            repositoryGone)

        Expect.isTrue opened "the repository home did not replace the history"
        Expect.isTrue listOpen "the people list did not open"

        Expect.equal
          restored
          (Some {
            Anchor =
              ValueSome {
                Key = "head-r"
                Offset = 333.0
                Entry = ValueNone
              }
            Head = Some "head-r"
          })
          "the history place did not come back"

        Expect.isTrue placeKept "the stored history place was dropped"
        Expect.equal liveHistory 1 "the history program did not return"
        Expect.equal liveRepository 0 "the repository program stayed live"
        Expect.isTrue repositoryGone "the repository home stayed selected"
      })

    testCaseAsync
      "a notifications ref opens the inbox and leaves it"
      (async {
        let! opened, left, liveNotifications, liveHistory =
          probeUiAsync(fun () ->
            let env = TestEnv(signedInStore(), groupedInboxApi() :> IHttp)
            let props = hostProps(env, WorkbenchSettings.initial)
            let model, cmd = WorkbenchHost.init props
            let model = runEngine(props, model, cmd)

            let model, cmd =
              WorkbenchHost.update(
                props,
                WorkbenchHost.RefSelected notifications,
                model
              )

            let model = runEngine(props, model, cmd)

            let opened =
              model.Notifications.IsSome
              && model.History.IsNone
              && model.LiveNotifications = 1
              && model.LiveHistory = 0

            let model, cmd =
              WorkbenchHost.update(
                props,
                WorkbenchHost.RefSelected following,
                model
              )

            let model = runEngine(props, model, cmd)

            let left = model.Notifications.IsNone

            model.History |> Option.iter(fun child -> child.Handle.Dispose())

            model.Inspector |> Option.iter(fun child -> child.Handle.Dispose())

            model.Notifications
            |> Option.iter(fun child -> child.Handle.Dispose())

            opened, left, model.LiveNotifications, model.LiveHistory)

        Expect.isTrue opened "the inbox did not replace the history"
        Expect.isTrue left "the inbox stayed after the ref left"
        Expect.equal liveNotifications 0 "the inbox program stayed live"
        Expect.equal liveHistory 1 "the history program did not return"
      })

    testCaseAsync
      "the search palette and center are one program each"
      (async {
        let! (paletteOpened,
              paletteLive,
              searchOpened,
              historyStopped,
              searchLive,
              closed,
              historyBack) =
          probeUiAsync(fun () ->
            let env =
              TestEnv(signedInStore(), searchApi(false, false) :> IHttp)

            let props = hostProps(env, WorkbenchSettings.initial)
            let model, cmd = WorkbenchHost.init props
            let model = runEngine(props, model, cmd)

            let model, cmd =
              WorkbenchHost.update(
                props,
                WorkbenchHost.SearchPaletteToggled,
                model
              )

            let model = runEngine(props, model, cmd)

            let paletteOpened = model.SearchPalette.IsSome
            let paletteLive = model.LiveSearchPalette

            let model, cmd =
              WorkbenchHost.update(
                props,
                WorkbenchHost.SearchCommitted "dns",
                model
              )

            let model = runEngine(props, model, cmd)

            let searchOpened =
              model.Search |> Option.map _.Term = Some "dns"
              && model.SearchPalette.IsNone
              && model.LiveSearchPalette = 0
              && model.LiveSearch = 1

            let historyStopped = model.History.IsNone
            let searchLive = model.LiveSearch

            let model, cmd =
              WorkbenchHost.update(props, WorkbenchHost.SearchClosed, model)

            let model = runEngine(props, model, cmd)

            let closed = model.Search.IsNone && model.LiveSearch = 0
            let historyBack = model.History.IsSome && model.LiveHistory = 1

            model.History |> Option.iter(fun child -> child.Handle.Dispose())

            model.Inspector |> Option.iter(fun child -> child.Handle.Dispose())

            model.Search |> Option.iter(fun child -> child.Handle.Dispose())

            model.SearchPalette
            |> Option.iter(fun child -> child.Handle.Dispose())

            paletteOpened,
            paletteLive,
            searchOpened,
            historyStopped,
            searchLive,
            closed,
            historyBack)

        Expect.isTrue paletteOpened "the search palette did not open"
        Expect.equal paletteLive 1 "the search palette program count"
        Expect.isTrue searchOpened "the search center did not open"

        Expect.isTrue historyStopped "the history stayed live behind the search"
        Expect.equal searchLive 1 "the search program count"
        Expect.isTrue closed "the search center stayed after close"
        Expect.isTrue historyBack "the history did not return after close"
      })

    testCase "the fold and counts are model data"
    <| fun () ->
      let env = TestEnv(signedInStore(), api :> IHttp)
      let props = hostProps(env, WorkbenchSettings.initial)
      let model, _ = WorkbenchHost.init props

      Expect.equal model.SavedCount 0 "the saved count is zero"

      let expectedUnread =
        match (env :> IProvideSession).Session.Current with
        | SignedIn session -> session.Session.UnreadNotificationsCount
        | SignedOut -> 0

      Expect.equal
        model.UnreadCount
        expectedUnread
        "the unread count comes from the session"

      let wide, _ =
        WorkbenchHost.update(props, WorkbenchHost.WidthChanged 1600.0, model)

      Expect.isFalse wide.Folded "the wide host folded"

      let narrow, _ =
        WorkbenchHost.update(props, WorkbenchHost.WidthChanged 1000.0, wide)

      Expect.isTrue narrow.Folded "the narrow host did not fold"

      let edge, _ =
        WorkbenchHost.update(props, WorkbenchHost.WidthChanged 1100.0, narrow)

      Expect.isFalse edge.Folded "the 1100-px host folded"

      let changed =
        match (env :> IProvideSession).Session.Current with
        | SignedIn session ->
          SignedIn {
            session with
                Session = {
                  session.Session with
                      UnreadNotificationsCount = 7
                }
          }
        | SignedOut -> SignedOut

      let model, _ =
        WorkbenchHost.update(props, WorkbenchHost.SessionChanged changed, model)

      Expect.equal model.UnreadCount 7 "the session count did not land"

    testCaseAsync
      "an organization ref mounts OrgRepo and switches cleanly with a same-handle user ref"
      (async {
        let orgAndUserApi =
          FakeApi(fun request ->
            if request.Target = "/api/v1/users/devnull" then
              ok profileWithStatsJson
            elif request.Target.StartsWith "/api/v1/users/devnull/commits" then
              ok(commitsPageOf commitJson)
            else
              match
                organizationAnswer(organizationMentionsPageJson, request)
              with
              | ValueSome answer -> answer
              | ValueNone when request.Target.StartsWith "/api/v1/log/" ->
                ok logPageJson
              | ValueNone -> ok "{}")

        let! (orgKind,
              orgHandle,
              orgLive,
              userKind,
              userHandle,
              userLive,
              remounted,
              staleDisposed) =
          probeUiAsync(fun () ->
            let env = TestEnv(signedInStore(), orgAndUserApi :> IHttp)
            let props = hostProps(env, WorkbenchSettings.initial)
            let model, cmd = WorkbenchHost.init props
            let model = runEngine(props, model, cmd)

            let model, cmd =
              WorkbenchHost.update(
                props,
                WorkbenchHost.RefSelected(Build.organization "devnull"),
                model
              )

            let model = runEngine(props, model, cmd)
            let orgChild = Option.get model.Repository

            let staleFlag = ref false

            let staleHandle =
              System.Reactive.Disposables.Disposable.Create(fun () ->
                staleFlag.Value <- true)

            let model, _ =
              WorkbenchHost.update(
                props,
                WorkbenchHost.RepositoryReady(
                  RepositoryHome.UserRepo,
                  "devnull",
                  orgChild.View,
                  staleHandle
                ),
                model
              )

            let model, cmd =
              WorkbenchHost.update(
                props,
                WorkbenchHost.RefSelected(Build.repository "devnull"),
                model
              )

            let model = runEngine(props, model, cmd)
            let userChild = Option.get model.Repository

            let remounted =
              not(obj.ReferenceEquals(orgChild.Handle, userChild.Handle))

            model.History |> Option.iter(fun child -> child.Handle.Dispose())
            model.Inspector |> Option.iter(fun child -> child.Handle.Dispose())

            model.Repository
            |> Option.iter(fun child -> child.Handle.Dispose())

            orgChild.Kind,
            orgChild.RepositoryHandle,
            1,
            userChild.Kind,
            userChild.RepositoryHandle,
            model.LiveRepository,
            remounted,
            staleFlag.Value)

        Expect.equal orgKind RepositoryHome.OrgRepo "org ref mounted OrgRepo"
        Expect.equal orgHandle "devnull" "org handle"
        Expect.equal orgLive 1 "one live repository program"
        Expect.isTrue staleDisposed "stale UserRepo ready was disposed"

        Expect.equal
          userKind
          RepositoryHome.UserRepo
          "user ref mounted UserRepo"

        Expect.equal userHandle "devnull" "same handle string as user"
        Expect.equal userLive 1 "still one live repository program"
        Expect.isTrue remounted "switching kind replaced the child handle"
      })

    testCaseAsync
      "flyout OnOpenOrg, search /org/ navigation, and inspector OnOpenOrg mount OrgRepo"
      (async {
        let orgThreadJson =
          sprintf
            "{\"data\":%s,\"ancestors\":[],\"reply_participants\":[]}"
            orgAuthorCommitJson

        let orgHostApi() =
          FakeApi(fun request ->
            if request.Target.StartsWith "/api/v1/search/profiles" then
              ok searchProfilesJson
            elif request.Target.StartsWith "/api/v1/search/commits" then
              ok """{"data":[]}"""
            elif request.Target = "/api/v1/organizations/acme" then
              ok searchOrgJson
            elif
              request.Target.StartsWith "/api/v1/organizations/acme/commits"
            then
              ok organizationCommitsPageJson
            elif
              request.Target.StartsWith "/api/v1/organizations/acme/mentions"
            then
              ok organizationMentionsEmptyPageJson
            elif request.Target.StartsWith "/api/v1/commits/" then
              if request.Target.Contains "/replies" then
                ok repliesPageJson
              else
                ok orgThreadJson
            else
              match
                organizationAnswer(organizationMentionsPageJson, request)
              with
              | ValueSome answer -> answer
              | ValueNone when request.Target.StartsWith "/api/v1/log/" ->
                ok orgAuthorLogPageJson
              | ValueNone when
                request.Target.StartsWith "/api/v1/scheduled-commits"
                ->
                ok emptyQueueJson
              | ValueNone when request.Target.StartsWith "/api/v1/guilds" ->
                ok """{"data":[]}"""
              | ValueNone -> ok "{}")

        let dispatcherOf(env: TestEnv) =
          (env :> DevNull.Client.Env.IProvideDispatcher).Dispatcher

        let textBlockHas(tb: TextBlock, label: string) =
          tb.Text = label
          || (Option.ofObj tb.Inlines
              |> Option.exists(
                Seq.exists(function
                  | :? Avalonia.Controls.Documents.Run as run ->
                    run.Text = label
                  | _ -> false)
              ))

        let findButtonWithText(window: Window, label: string) =
          window.GetVisualDescendants()
          |> Seq.choose(function
            | :? Button as b ->
              let hasText =
                b.GetVisualDescendants()
                |> Seq.exists(function
                  | :? TextBlock as tb -> textBlockHas(tb, label)
                  | _ -> false)

              if hasText then Some b else None
            | _ -> None)
          |> Seq.tryLast

        let findButtonByName(window: Window, name: string) =
          window.GetVisualDescendants()
          |> Seq.tryPick(function
            | :? Button as b when b.Name = name -> Some b
            | _ -> None)

        let hasOrgBadge(window: Window) =
          window.GetVisualDescendants()
          |> Seq.exists(function
            | :? Border as b when b.Name = "OrgBadge" ->
              match b.Child with
              | :? TextBlock as tb -> tb.Text = "ORG"
              | _ -> false
            | _ -> false)

        // 1. Flyout OnOpenOrg from a commit authored by an organization.
        let flyoutApi = orgHostApi()
        let flyoutStates = ResizeArray<string>()

        let! window1, handle1 =
          probeUiAsync(fun () ->
            let env = TestEnv(signedInStore(), flyoutApi :> IHttp)

            let props = {
              hostProps(env, WorkbenchSettings.initial) with
                  OnStateChanged = WorkbenchSettings.store >> flyoutStates.Add
            }

            let view, handle = WorkbenchHost.mount(dispatcherOf env, props)
            let window = Window(Width = 1400.0, Height = 900.0, Content = view)
            window.Show()
            window, handle)

        let! authorShown =
          waitForAsync(
            3000,
            (fun () -> (findButtonWithText(window1, "DevNull")).IsSome),
            id
          )

        Expect.isTrue authorShown "org author button rendered in history"

        let! () =
          onUiAsync(fun () ->
            findButtonWithText(window1, "DevNull") |> Option.iter click)

        let! flyoutMounted =
          waitForAsync(3000, (fun () -> hasOrgBadge window1), id)

        Expect.isTrue flyoutMounted "OrgRepo mounted from flyout"

        let! repoVisible1 =
          probeUiAsync(fun () ->
            let visible =
              window1.GetVisualDescendants()
              |> Seq.tryPick(function
                | :? ContentControl as c when c.Name = "RepositoryRegion" ->
                  Some c.IsVisible
                | _ -> None)
              |> Option.defaultValue false

            handle1.Dispose()
            window1.Close()
            visible)

        Expect.isTrue repoVisible1 "RepositoryRegion visible for OrgRepo"

        Expect.isTrue
          (flyoutStates |> Seq.exists((=) "organization:devnull"))
          "flyout persisted organization ref"

        Expect.isTrue
          (flyoutApi.Requests
           |> List.exists(fun r -> r.Target = "/api/v1/organizations/devnull"))
          "flyout fetched organization profile"

        Expect.isFalse
          (flyoutApi.Requests
           |> List.exists(fun r -> r.Target.Contains "/api/v1/users/devnull"))
          "flyout never fetched user profile for org"

        // 2. Search palette /org/ navigation.
        let searchNavApi = orgHostApi()
        let searchStates = ResizeArray<string>()

        let! window2, handle2 =
          probeUiAsync(fun () ->
            let env = TestEnv(signedInStore(), searchNavApi :> IHttp)

            let props = {
              hostProps(env, WorkbenchSettings.initial) with
                  OnStateChanged = WorkbenchSettings.store >> searchStates.Add
            }

            let view, handle = WorkbenchHost.mount(dispatcherOf env, props)
            let window = Window(Width = 1400.0, Height = 900.0, Content = view)
            window.Show()
            window, handle)

        let! searchReady =
          waitForAsync(
            3000,
            (fun () -> (findButtonByName(window2, "SearchEntry")).IsSome),
            id
          )

        Expect.isTrue searchReady "search entry button rendered"

        let! () =
          onUiAsync(fun () ->
            findButtonByName(window2, "SearchEntry") |> Option.iter click)

        let findSearchBox() =
          window2.GetVisualDescendants()
          |> Seq.tryPick(function
            | :? TextBox as tb when tb.Name = "SearchInput" -> Some tb
            | _ -> None)

        let! boxReady =
          waitForAsync(3000, (fun () -> (findSearchBox()).IsSome), id)

        Expect.isTrue boxReady "search palette input rendered"

        let! () =
          onUiAsync(fun () ->
            findSearchBox() |> Option.iter(fun tb -> tb.Text <- "acme"))

        let! acmeReady =
          waitForAsync(
            3000,
            (fun () -> (findButtonWithText(window2, "Acme")).IsSome),
            id
          )

        Expect.isTrue acmeReady "acme organization search result rendered"

        let! () =
          onUiAsync(fun () ->
            findButtonWithText(window2, "Acme") |> Option.iter click)

        let! orgRequested =
          waitForAsync(
            3000,
            (fun () ->
              searchNavApi.Requests
              |> List.exists(fun r -> r.Target = "/api/v1/organizations/acme")),
            id
          )

        Expect.isTrue orgRequested "OrgRepo mounted from /org/ search route"

        let! () =
          onUiAsync(fun () ->
            handle2.Dispose()
            window2.Close())

        Expect.isTrue
          (searchStates |> Seq.exists((=) "organization:acme"))
          "search /org/ selected organization ref"

        Expect.isFalse
          (searchNavApi.Requests
           |> List.exists(fun r -> r.Target.Contains "/api/v1/users/acme"))
          "search /org/ never fetched user profile"

        // 3. Inspector OnOpenOrg from a checked-out organization commit.
        let inspectorApi = orgHostApi()
        let openedAuthors = ResizeArray<string>()
        let inspectorStates = ResizeArray<string>()

        let! window3, handle3 =
          probeUiAsync(fun () ->
            let env = TestEnv(signedInStore(), inspectorApi :> IHttp)

            let props = {
              hostProps(env, WorkbenchSettings.parse("following|" + checkoutA)) with
                  OnOpenAuthor = openedAuthors.Add
                  OnStateChanged =
                    WorkbenchSettings.store >> inspectorStates.Add
            }

            let view, handle = WorkbenchHost.mount(dispatcherOf env, props)
            let window = Window(Width = 1400.0, Height = 900.0, Content = view)
            window.Show()
            window, handle)

        let! inspectorReady =
          waitForAsync(
            3000,
            (fun () -> (findButtonByName(window3, "InspectorAuthor")).IsSome),
            id
          )

        Expect.isTrue inspectorReady "inspector org author button rendered"

        let! () =
          onUiAsync(fun () ->
            findButtonByName(window3, "InspectorAuthor") |> Option.iter click)

        let! inspectorMounted =
          waitForAsync(3000, (fun () -> hasOrgBadge window3), id)

        Expect.isTrue inspectorMounted "OrgRepo mounted from inspector"

        let! () =
          onUiAsync(fun () ->
            handle3.Dispose()
            window3.Close())

        Expect.isEmpty
          (openedAuthors |> Seq.toList)
          "inspector did not call OnOpenAuthor"

        Expect.isTrue
          (inspectorStates
           |> Seq.exists(fun s -> s.StartsWith "organization:devnull"))
          "inspector navigated to organization ref"
      })
  ]
