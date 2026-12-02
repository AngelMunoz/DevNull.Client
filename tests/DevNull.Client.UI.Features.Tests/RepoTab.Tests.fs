module DevNull.Client.UI.Tests.RepoTab

open Expecto
open DevNull.Client.Core.ApiTypes
open DevNull.Client.Errors
open DevNull.Client.Editor
open DevNull.Client.Stores
open DevNull.Client.UI.Tests.Fixtures
open DevNull.Client.UI.Tests.ThreadTab

let session: SignedInSession = {
  Session = sessionOf "octocat"
  KeyFile = "/tmp/devnull-test-key"
}

let pinnedStatsJson =
  profileWithStatsJson.Replace(
    "\"pinned_commit\":null",
    sprintf "\"pinned_commit\":%s" commitJson
  )

let details =
  match ProfileDetails.decode pinnedStatsJson with
  | Ok details -> details
  | Error failure ->
    failwith $"the canned profile never decoded: {failure.Message}"

let firstPage =
  match CommitNode.decodePage logPageJson with
  | Ok page -> page
  | Error failure ->
    failwith $"the canned commits never decoded: {failure.Message}"

let secondPage =
  match CommitNode.decodePage secondLogPageJson with
  | Ok page -> page
  | Error failure ->
    failwith $"the canned commits never decoded: {failure.Message}"

let usersPage =
  match
    User.decodePage(
      sprintf
        "{\"data\":[%s],\"links\":{},\"meta\":{\"per_page\":20,\"next_cursor\":null,\"prev_cursor\":null}}"
        apiUserJson
    )
  with
  | Ok page -> page
  | Error failure ->
    failwith $"the canned users never decoded: {failure.Message}"

let orgJson =
  sprintf
    """{"data":{"handle":"acme","name":"Acme","avatar_url":null,"bio":"The org.","location":"Berlin","website":"https://acme.example","github_url":"https://github.com/acme","html_url":"https://dev-null.sh/org/acme","is_followed":false,"can_claim":false,"settings_url":null,"lane":null,"followers_count":7,"admins":[%s]}}"""
    apiUserJson

let orgDetails =
  match OrganizationProfile.decode orgJson with
  | Ok details -> details
  | Error failure ->
    failwith $"the canned organization never decoded: {failure.Message}"

let props: RepoTab.Props<FakeEnv> = {
  Env = FakeEnv(unusedHttp)
  Session = session
  Handle = "octocat"
  Kind = RepoTab.UserRepo
  Zone = {
    Info = System.TimeZoneInfo.Utc
    Label = "UTC"
  }
  Now =
    fun () ->
      System.DateTimeOffset(2026, 11, 12, 12, 0, 0, System.TimeSpan.Zero)
  OnOpenCommit = ignore
  OnReply = ignore
  OnQuote = ignore
  OnOpenRepo = ignore
  OnOpenOrg = ignore
  OnOpenGuild = ignore
  OnShared = ignore
}

let orgPropsOf(http: DevNull.Client.Core.Http.IHttp) : RepoTab.Props<FakeEnv> = {
  props with
      Env = FakeEnv(http)
      Handle = "acme"
      Kind = RepoTab.OrgRepo
}

let update(msg: RepoTab.Msg, model: RepoTab.Model) =
  RepoTab.update(props, msg, model)

let runCmd
  (expectedCount: int, cmd: MVUish.Avalonia.Cmd<RepoTab.Msg>)
  : RepoTab.Msg list =
  let received = ResizeArray<RepoTab.Msg>()
  use doneEvent = new System.Threading.ManualResetEventSlim(false)

  cmd
    (fun msg ->
      let count =
        lock received (fun () ->
          received.Add msg
          received.Count)

      if count >= expectedCount then
        doneEvent.Set())
    (fun (_, ex) ->
      doneEvent.Set()
      failwith ex.Message)

  if expectedCount > 0 then
    doneEvent.Wait(2000) |> ignore

  lock received (fun () -> List.ofSeq received)

let tests =
  testList "editor repo tab" [
    testCase
      "the profile read lands with contributions, shields, and the pinned card"
      (fun () ->
        let next, _ =
          update(RepoTab.ProfileFetched(Ok details), RepoTab.initial)

        Expect.isFalse next.Loading "the loading flag"
        Expect.isSome next.Details "the profile"
        Expect.equal next.Details.Value.Activity.Value.Scale "week" "the scale"

        Expect.equal
          next.Details.Value.Activity.Value.Buckets.Length
          3
          "the buckets"

        Expect.equal next.Details.Value.Achievements.Value.Level 3 "the level"

        Expect.equal
          next.Details.Value.Achievements.Value.Rank
          "Wizard"
          "the rank"

        Expect.equal
          next.Details.Value.Achievements.Value.Badges.Length
          1
          "the shields"

        Expect.equal
          next.Details.Value.Streaks.Value.Current
          3
          "the current streak"

        Expect.isSome next.Details.Value.PinnedCommit "the pinned card")

    testCase "the commits page and its cursor append" (fun () ->
      let first, _ =
        update(RepoTab.CommitsFetched(Ok firstPage), RepoTab.initial)

      Expect.equal first.Commits.Length 1 "the first commits"
      Expect.equal first.CommitsCursor (Some "next") "the first cursor"

      let second, _ = update(RepoTab.CommitsAppended(Ok secondPage), first)

      Expect.equal second.Commits.Length 2 "the appended commits"
      Expect.equal second.CommitsCursor None "the last cursor")

    testCase
      "the follow state flips at once and rolls back on failure"
      (fun () ->
        let baseline = { details with IsFollowing = false }

        let started, _ =
          update(RepoTab.ProfileFetched(Ok baseline), RepoTab.initial)

        let following, _ = update(RepoTab.FollowToggled, started)

        Expect.isTrue
          following.Details.Value.IsFollowing
          "the follow did not land at once"

        Expect.equal
          following.Details.Value.Profile.FollowersCount
          (Some 12)
          "the follower count did not move"

        let failed, _ =
          update(
            RepoTab.FollowDone(
              baseline,
              Error(AppError.TransportFailed "offline")
            ),
            following
          )

        Expect.isFalse
          failed.Details.Value.IsFollowing
          "the failed follow stayed"

        Expect.equal
          failed.Details.Value.Profile.FollowersCount
          (Some 11)
          "the count stayed"

        let landed, _ = update(RepoTab.FollowDone(baseline, Ok()), following)

        let unfollowed, _ = update(RepoTab.FollowToggled, landed)

        Expect.isFalse
          unfollowed.Details.Value.IsFollowing
          "the unfollow did not land"

        Expect.equal
          unfollowed.Details.Value.Profile.FollowersCount
          (Some 11)
          "the unfollow count")

    testCase "the following count opens its own list" (fun () ->
      let opened, _ =
        update(RepoTab.ListToggled RepoTab.Following, RepoTab.initial)

      Expect.equal
        opened.List.Kind
        (Some RepoTab.Following)
        "the following list did not open"

      let loaded, _ =
        update(RepoTab.ListFetched(RepoTab.Following, Ok usersPage), opened)

      Expect.equal loaded.List.Items.Length 1 "the following rows"
      Expect.isFalse loaded.List.Loading "the list's loading flag")

    testCase
      "a repository tab is ordinary and one handle opens one tab"
      (fun () ->
        let tab = EditorTab.repo(TabId.repo "ana", "ana")

        let once =
          EditorState.openTab(tab, EditorState.initial LogKind.Following)

        let twice = EditorState.openTab(tab, once)

        Expect.isFalse
          (EditorTab.isPinned tab)
          "the repository tab stayed pinned"

        Expect.equal (EditorTab.title tab) "@ana (repo)" "the repository title"

        Expect.isTrue
          (TabId.isRepo(EditorTab.id tab))
          "the repository identity"

        Expect.equal
          (EditorState.tabs twice |> List.length)
          2
          "the handle made two tabs")

    testCase
      "OrgRepo init calls Organizations.get and Organizations.commits, never Users"
      (fun () ->
        let api =
          FakeApi(fun request ->
            if request.Target = "/api/v1/organizations/acme" then
              ok orgJson
            elif
              request.Target.StartsWith "/api/v1/organizations/acme/commits"
            then
              ok logPageJson
            else
              failwith
                $"unexpected request: {request.Method} {request.Target}")

        let orgProps = orgPropsOf api
        let _, cmd = RepoTab.init orgProps
        let msgs = runCmd(2, cmd)

        Expect.isTrue
          (api.Requests
           |> List.exists(fun req -> req.Target = "/api/v1/organizations/acme"))
          "Organizations.get never ran"

        Expect.isTrue
          (api.Requests
           |> List.exists(fun req ->
             req.Target.StartsWith "/api/v1/organizations/acme/commits"))
          "Organizations.commits never ran"

        Expect.isFalse
          (api.Requests
           |> List.exists(fun req -> req.Target.StartsWith "/api/v1/users/"))
          "OrgRepo called a Users endpoint"

        Expect.isTrue
          (msgs
           |> List.exists(function
             | RepoTab.OrgFetched(Ok org) -> org.Handle = "acme"
             | _ -> false))
          "OrgFetched did not land"

        Expect.isTrue
          (msgs
           |> List.exists(function
             | RepoTab.CommitsFetched(Ok page) -> page.Items.Length = 1
             | _ -> false))
          "CommitsFetched did not land")

    testCase
      "OrgRepo switches to mentions, fetches once, and paginates with cursor"
      (fun () ->
        let api =
          FakeApi(fun request ->
            if request.Target = "/api/v1/organizations/acme/mentions" then
              ok logPageJson
            elif
              request.Target =
                "/api/v1/organizations/acme/mentions?cursor=next"
            then
              ok secondLogPageJson
            else
              failwith
                $"unexpected request: {request.Method} {request.Target}")

        let orgProps = orgPropsOf api

        let loaded, _ =
          RepoTab.update(
            orgProps,
            RepoTab.OrgFetched(Ok orgDetails),
            RepoTab.initial
          )

        let onMentions, fetchCmd =
          RepoTab.update(
            orgProps,
            RepoTab.OrgFeedSelected RepoTab.Mentions,
            loaded
          )

        Expect.equal onMentions.OrgFeed RepoTab.Mentions "feed did not switch"
        Expect.isTrue onMentions.MentionsLoading "mentions should load"

        let firstMsgs = runCmd(1, fetchCmd)

        Expect.equal
          (api.Requests |> List.length)
          1
          "mentions should fetch once"

        let mentionsLanded =
          firstMsgs
          |> List.fold
            (fun acc msg -> RepoTab.update(orgProps, msg, acc) |> fst)
            onMentions

        Expect.equal mentionsLanded.Mentions.Length 1 "first mentions page"

        Expect.equal
          mentionsLanded.MentionsCursor
          (Some "next")
          "mentions cursor"

        Expect.isTrue mentionsLanded.MentionsLoaded "mentions marked loaded"

        let backToCommits, _ =
          RepoTab.update(
            orgProps,
            RepoTab.OrgFeedSelected RepoTab.Commits,
            mentionsLanded
          )

        let backToMentions, cachedCmd =
          RepoTab.update(
            orgProps,
            RepoTab.OrgFeedSelected RepoTab.Mentions,
            backToCommits
          )

        Expect.equal backToMentions.OrgFeed RepoTab.Mentions "re-selected"
        cachedCmd (fun _ -> ()) (fun (_, ex) -> failwith ex.Message)

        Expect.equal
          (api.Requests |> List.length)
          1
          "re-selecting mentions should not re-fetch"

        let moreStarted, moreCmd =
          RepoTab.update(orgProps, RepoTab.MoreCommits, backToMentions)

        let moreMsgs = runCmd(1, moreCmd)

        let moreLanded =
          moreMsgs
          |> List.fold
            (fun acc msg -> RepoTab.update(orgProps, msg, acc) |> fst)
            moreStarted

        Expect.equal moreLanded.Mentions.Length 2 "appended mentions"
        Expect.equal moreLanded.MentionsCursor None "exhausted mentions cursor"

        Expect.isTrue
          (api.Requests
           |> List.exists(fun req ->
             req.Target = "/api/v1/organizations/acme/mentions?cursor=next"))
          "mentions cursor request never ran")

    testCase
      "OrgRepo follow toggles optimistically via Organizations.follow and rolls back on failure"
      (fun () ->
        let api =
          FakeApi(fun request ->
            if request.Target = "/api/v1/organizations/acme/follow" then
              ok "{}"
            else
              failwith
                $"unexpected request: {request.Method} {request.Target}")

        let orgProps = orgPropsOf api

        let started, _ =
          RepoTab.update(
            orgProps,
            RepoTab.OrgFetched(Ok orgDetails),
            RepoTab.initial
          )

        let following, followCmd =
          RepoTab.update(orgProps, RepoTab.FollowToggled, started)

        Expect.isTrue
          following.OrgDetails.Value.IsFollowing
          "org follow did not flip optimistically"

        Expect.equal
          following.OrgDetails.Value.FollowersCount
          (Some 8)
          "org follower count did not increment"

        let followMsgs = runCmd(1, followCmd)

        Expect.isTrue
          (api.Requests
           |> List.exists(fun req ->
             req.Method = "POST"
             && req.Target = "/api/v1/organizations/acme/follow"))
          "POST org follow did not run"

        let failed, _ =
          RepoTab.update(
            orgProps,
            RepoTab.OrgFollowDone(
              orgDetails,
              Error(AppError.TransportFailed "offline")
            ),
            following
          )

        Expect.isFalse
          failed.OrgDetails.Value.IsFollowing
          "failed org follow did not roll back"

        Expect.equal
          failed.OrgDetails.Value.FollowersCount
          (Some 7)
          "failed org follower count did not roll back"

        let landed =
          followMsgs
          |> List.fold
            (fun acc msg -> RepoTab.update(orgProps, msg, acc) |> fst)
            following

        let unfollowed, unfollowCmd =
          RepoTab.update(orgProps, RepoTab.FollowToggled, landed)

        Expect.isFalse
          unfollowed.OrgDetails.Value.IsFollowing
          "org unfollow did not flip optimistically"

        Expect.equal
          unfollowed.OrgDetails.Value.FollowersCount
          (Some 7)
          "org follower count did not decrement"

        let _ = runCmd(1, unfollowCmd)

        Expect.isTrue
          (api.Requests
           |> List.exists(fun req ->
             req.Method = "DELETE"
             && req.Target = "/api/v1/organizations/acme/follow"))
          "DELETE org unfollow did not run")

    testCase
      "OrgRepo admins list toggles inline from OrgDetails without HTTP"
      (fun () ->
        let orgProps = orgPropsOf unusedHttp

        let loaded, _ =
          RepoTab.update(
            orgProps,
            RepoTab.OrgFetched(Ok orgDetails),
            RepoTab.initial
          )

        let opened, openCmd =
          RepoTab.update(orgProps, RepoTab.ListToggled RepoTab.Admins, loaded)

        openCmd (fun _ -> ()) (fun (_, ex) -> failwith ex.Message)

        Expect.equal
          opened.List.Kind
          (Some RepoTab.Admins)
          "admins list did not open"

        Expect.isFalse opened.List.Loading "admins list should not load"
        Expect.equal opened.List.Items.Length 1 "admins count"

        Expect.equal
          opened.List.Items.Head.Handle
          "octocat"
          "admin handle mismatch"

        let closed, _ =
          RepoTab.update(orgProps, RepoTab.ListToggled RepoTab.Admins, opened)

        Expect.equal closed.List.Kind None "admins list did not close"
        Expect.equal closed.List.Items [] "admins items did not clear")
  ]
