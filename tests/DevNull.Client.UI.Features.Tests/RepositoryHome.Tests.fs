module DevNull.Client.UI.Tests.RepositoryHomeTests

open System
open System.Reactive.Subjects
open Avalonia.Controls
open Avalonia.VisualTree
open Expecto
open FSharp.Control.Reactive
open MVUish.Avalonia
open DevNull.Client.Core.ApiTypes
open DevNull.Client.Core.Http
open DevNull.Client.Errors
open DevNull.Client.Formatting
open DevNull.Client.ImageCache
open DevNull.Client.Stores
open DevNull.Client.Workbench
open DevNull.Client.UI.Tests.Fixtures
open DevNull.Client.UI.Tests.Harness

type Sinks = {
  Thread: Commit -> unit
  Quote: Commit -> unit
  External: string -> unit
  Repository: string -> unit
  Lists: bool -> unit
}

let noSinks: Sinks = {
  Thread = ignore
  Quote = ignore
  External = ignore
  Repository = ignore
  Lists = ignore
}

let images = {
  new ImageCacheService with
    member _.Get(_url: string) = async { return None }
}

let sessionOf(env: TestEnv) =
  match (env :> IProvideSession).Session.Current with
  | SignedIn session -> session
  | SignedOut -> failwith "the repository test needs a signed-in session"

let props(env: TestEnv, sinks: Sinks) : RepositoryHome.Props<TestEnv> = {
  Env = env
  Session = Some(sessionOf env)
  Kind = RepositoryHome.UserRepo
  Handle = "octocat"
  KeyFile = "/tmp/devnull-test-id_ed25519"
  ViewerId = viewerId
  Pasteis = true
  Images = images
  Flyout = ValueNone
  Now = Observable.single(DateTimeOffset(2026, 11, 12, 12, 0, 0, TimeSpan.Zero))
  Zone = {
    Info = TimeZoneInfo.Utc
    Label = "UTC"
  }
  OnOpened = sinks.Thread
  OnReply = ignore
  OnQuote = sinks.Quote
  OnOpenExternal = sinks.External
  OnOpenRepository = sinks.Repository
  OnListChanged = sinks.Lists
  OnDialog = ignore
}

let orgProps(env: TestEnv, sinks: Sinks) : RepositoryHome.Props<TestEnv> = {
  props(env, sinks) with
      Kind = RepositoryHome.OrgRepo
      Handle = "devnull"
}

let profileDetails =
  let json =
    profileWithStatsJson.Replace(
      "\"pinned_commit\":null",
      "\"pinned_commit\":" + pinnedOwnCommitJson
    )

  match ProfileDetails.decode json with
  | Ok details -> details
  | Error failure ->
    failwith $"the canned profile never decoded: {failure.Message}"

let orgProfile =
  match OrganizationProfile.decode organizationProfileJson with
  | Ok org -> org
  | Error failure ->
    failwith $"the canned organization profile never decoded: {failure.Message}"

let orgProfileWithAdmins =
  let json =
    organizationProfileJson.Replace(
      "\"admins\":[]",
      "\"admins\":[{\"id\":\"018f4c1e-6f8a-7c3a-9b2d-5e6f7a8b9c0d\",\"handle\":\"octocat\",\"name\":\"The Octocat\",\"avatar_url\":null}]"
    )

  match OrganizationProfile.decode json with
  | Ok org -> org
  | Error failure ->
    failwith $"the canned organization admins never decoded: {failure.Message}"

let orgCommitsPage =
  match CommitNode.decodePage organizationCommitsPageJson with
  | Ok page -> page
  | Error failure ->
    failwith $"the canned org commits never decoded: {failure.Message}"

let orgMentionsPage =
  match CommitNode.decodePage organizationMentionsPageJson with
  | Ok page -> page
  | Error failure ->
    failwith $"the canned org mentions never decoded: {failure.Message}"

let orgMentionsNextPage =
  match CommitNode.decodePage organizationMentionsNextPageJson with
  | Ok page -> page
  | Error failure ->
    failwith $"the canned org next mentions never decoded: {failure.Message}"

let commitsPage =
  match CommitNode.decodePage logPageJson with
  | Ok page -> page
  | Error failure ->
    failwith $"the canned commits never decoded: {failure.Message}"

let followersPage =
  match User.decodePage followersPageJson with
  | Ok page -> page
  | Error failure ->
    failwith $"the canned followers never decoded: {failure.Message}"

let headCommit =
  match commitsPage.Items with
  | LiveCommit commit :: _ -> commit
  | _ -> failwith "the canned commits carry no live commit"

let followingPage =
  match User.decodePage followingPageJson with
  | Ok page -> page
  | Error failure ->
    failwith $"the canned following never decoded: {failure.Message}"

let initialModel(sinks: Sinks) =
  let env = TestEnv(signedInStore(), FakeApi("{}") :> IHttp)
  let p = props(env, sinks)
  let model, _ = RepositoryHome.init p
  p, model

let shownModel(sinks: Sinks) =
  let p, initial = initialModel sinks

  let model, _ =
    RepositoryHome.update(p, RepositoryHome.Shown(Ok profileDetails), initial)

  p, model

let readyModel(sinks: Sinks) =
  let p, model = shownModel sinks

  let model, _ =
    RepositoryHome.update(
      p,
      RepositoryHome.CommitsFetched(Ok commitsPage),
      model
    )

  p, model

let run(cmd: Cmd<RepositoryHome.Msg>) =
  cmd (fun _ -> ()) (fun (_, ex) -> failwith ex.Message)

let tests =
  testList "workbench repository home" [
    testCase "the profile read lands the header, activity, streaks, and README"
    <| fun () ->
      let p, initial = initialModel noSinks

      Expect.isTrue initial.Loading "the profile starts reading"
      Expect.isTrue initial.CommitsLoading "the commits start reading"

      let model, _ =
        RepositoryHome.update(
          p,
          RepositoryHome.Shown(Ok profileDetails),
          initial
        )

      let details = Option.get model.Details

      Expect.isFalse model.Loading "the profile read settled"
      Expect.isNone model.Error "no profile error"
      Expect.equal details.Profile.User.Handle "octocat" "the handle"

      Expect.equal
        details.Profile.Location
        (Some "San Francisco")
        "the location"

      Expect.equal details.Profile.FollowersCount (Some 11) "the followers"

      Expect.equal
        (details.Activity |> Option.map _.Scale)
        (Some "week")
        "the activity scale"

      Expect.equal
        (details.Activity |> Option.map(fun activity -> activity.Buckets.Length))
        (Some 3)
        "the bucket count"

      Expect.equal
        (details.Streaks |> Option.map(fun streaks -> streaks.Current))
        (Some 3)
        "the current streak"

      Expect.equal
        (details.Achievements
         |> Option.map(fun achievements -> achievements.Rank))
        (Some "Wizard")
        "the rank"

      Expect.isTrue
        details.PinnedCommit.IsSome
        "the README has no pinned commit"

      let model, _ =
        RepositoryHome.update(
          p,
          RepositoryHome.CommitsFetched(Ok commitsPage),
          model
        )

      Expect.equal model.Commits commitsPage.Items "the commits rows"

      Expect.equal
        model.CommitsCursor
        commitsPage.NextCursor
        "the commits cursor"

    testCase "the commits cursor lands and appends"
    <| fun () ->
      let p, model = shownModel noSinks

      let firstPage = {
        commitsPage with
            NextCursor = Some "next"
      }

      let model, _ =
        RepositoryHome.update(
          p,
          RepositoryHome.CommitsFetched(Ok firstPage),
          model
        )

      Expect.equal model.Commits firstPage.Items "the first page"
      Expect.equal model.CommitsCursor (Some "next") "the cursor"

      let model, _ =
        RepositoryHome.update(p, RepositoryHome.MoreCommitsRequested, model)

      Expect.isTrue model.CommitsLoading "the next page started"

      let spent = { commitsPage with NextCursor = None }

      let model, _ =
        RepositoryHome.update(
          p,
          RepositoryHome.CommitsAppended(Ok spent),
          model
        )

      Expect.equal
        model.Commits.Length
        (firstPage.Items.Length + spent.Items.Length)
        "the appended rows"

      Expect.isNone model.CommitsCursor "the cursor is spent"

    testCase "follow lands at once and rolls back on refusal"
    <| fun () ->
      let p, model = readyModel noSinks
      let p = { p with ViewerId = "another-viewer" }
      let before = (Option.get model.Details).Profile.FollowersCount

      let model, _ =
        RepositoryHome.update(p, RepositoryHome.FollowToggled, model)

      let followed = Option.get model.Details

      Expect.isTrue followed.IsFollowing "the follow did not land"
      Expect.isTrue model.FollowBusy "the follow did not start"

      Expect.equal
        followed.Profile.FollowersCount
        (before |> Option.map((+) 1))
        "the follower count did not rise"

      let model, _ =
        RepositoryHome.update(
          p,
          RepositoryHome.FollowDone(true, Error(TransportFailed "offline")),
          model
        )

      let rolled = Option.get model.Details

      Expect.isFalse rolled.IsFollowing "the refusal did not roll back"

      Expect.equal
        rolled.Profile.FollowersCount
        before
        "the follower count did not roll back"

      Expect.isFalse model.FollowBusy "the follow stayed busy"
      Expect.isSome model.FollowError "the refusal is quiet"

      Expect.isFalse
        (RepositoryHome.canFollow(viewerId, profileDetails))
        "the self profile can follow itself"

      Expect.isTrue
        (RepositoryHome.canFollow("another-viewer", profileDetails))
        "another viewer cannot follow the profile"

      let followedDetails = {
        (Option.get model.Details) with
            IsFollowing = true
      }

      let model, _ =
        RepositoryHome.update(
          p,
          RepositoryHome.FollowToggled,
          {
            model with
                Details = Some followedDetails
                FollowBusy = false
                FollowError = None
          }
        )

      let unfollowed = Option.get model.Details

      Expect.isFalse unfollowed.IsFollowing "the unfollow did not land"

      Expect.equal
        unfollowed.Profile.FollowersCount
        (before |> Option.map(fun count -> count - 1))
        "the follower count did not fall"

    testCase "the follower and following lists open with their own cursor"
    <| fun () ->
      let changes = ResizeArray<bool>()

      let p, model = readyModel { noSinks with Lists = changes.Add }

      let model, cmd =
        RepositoryHome.update(p, RepositoryHome.FollowersRequested, model)

      run cmd

      let followers = Option.get model.People

      Expect.equal followers.Kind RepositoryHome.Followers "the followers kind"
      Expect.isTrue followers.Loading "the follower read did not start"
      Expect.equal (changes |> Seq.toList) [ true ] "the list did not open"

      let firstPage = {
        followersPage with
            NextCursor = Some "next"
      }

      let model, _ =
        RepositoryHome.update(
          p,
          RepositoryHome.PeopleFetched(RepositoryHome.Followers, Ok firstPage),
          model
        )

      Expect.equal
        (Option.get model.People).Items
        firstPage.Items
        "the follower rows"

      Expect.equal
        (Option.get model.People).Cursor
        (Some "next")
        "the follower cursor"

      let model, _ =
        RepositoryHome.update(p, RepositoryHome.MorePeopleRequested, model)

      Expect.isTrue
        (Option.get model.People).Loading
        "the follower append started"

      let model, _ =
        RepositoryHome.update(
          p,
          RepositoryHome.PeopleAppended(
            RepositoryHome.Followers,
            Ok followersPage
          ),
          model
        )

      Expect.equal
        (Option.get model.People).Items.Length
        (firstPage.Items.Length + followersPage.Items.Length)
        "the appended followers"

      Expect.isNone
        (Option.get model.People).Cursor
        "the follower cursor is spent"

      let model, cmd =
        RepositoryHome.update(p, RepositoryHome.FollowingRequested, model)

      run cmd

      let following = Option.get model.People

      Expect.equal following.Kind RepositoryHome.Following "the following kind"
      Expect.isTrue following.Items.IsEmpty "the old followers stayed"

      let model, _ =
        RepositoryHome.update(
          p,
          RepositoryHome.PeopleFetched(
            RepositoryHome.Followers,
            Ok followersPage
          ),
          model
        )

      Expect.isTrue
        (Option.get model.People).Items.IsEmpty
        "the stale follower page landed"

      let model, _ =
        RepositoryHome.update(
          p,
          RepositoryHome.PeopleFetched(
            RepositoryHome.Following,
            Ok followingPage
          ),
          model
        )

      Expect.equal
        (Option.get model.People).Items
        followingPage.Items
        "the following rows"

      let model, cmd =
        RepositoryHome.update(p, RepositoryHome.PeopleClosed, model)

      run cmd

      Expect.isNone model.People "the list stayed open"

      Expect.equal
        (changes |> Seq.toList)
        [ true; true; false ]
        "the close was quiet"

    testCaseAsync
      "a self profile carries no follow control"
      (async {
        let! visible =
          probeUiAsync(fun () ->
            let env = TestEnv(signedInStore(), FakeApi("{}") :> IHttp)

            let p = {
              props(env, noSinks) with
                  ViewerId = viewerId
            }

            let model, _ = RepositoryHome.init p

            let model, _ =
              RepositoryHome.update(
                p,
                RepositoryHome.Shown(Ok profileDetails),
                model
              )

            let subject = new BehaviorSubject<RepositoryHome.Model>(model)

            let view =
              RepositoryHome.view
                p
                (subject :> IObservable<RepositoryHome.Model>)
                (fun (_: RepositoryHome.Msg) -> ())

            let window = Window(Content = view.Center)
            window.Show()

            let follow =
              window.GetVisualDescendants()
              |> Seq.choose(function
                | :? Button as button when button.Name = "RepositoryFollow" ->
                  Some button
                | _ -> None)
              |> Seq.tryHead

            let visible =
              follow |> Option.map _.IsVisible |> Option.defaultValue false

            window.Close()
            visible)

        Expect.isFalse
          visible
          "the self profile still offered the follow control"
      })

    testCase
      "the thread, quote, external, and repository intents leave through their sinks"
    <| fun () ->
      let threads = ResizeArray<Commit>()
      let quoted = ResizeArray<Commit>()
      let external = ResizeArray<string>()
      let repositories = ResizeArray<string>()

      let sinks = {
        Thread = threads.Add
        Quote = quoted.Add
        External = external.Add
        Repository = repositories.Add
        Lists = ignore
      }

      let p, model = readyModel sinks

      let model, threadCmd =
        RepositoryHome.update(p, RepositoryHome.Opened headCommit, model)

      run threadCmd
      Expect.equal (threads |> Seq.toList) [ headCommit ] "the thread sink"

      let model, quoteCmd =
        RepositoryHome.update(
          p,
          RepositoryHome.QuoteRequested headCommit,
          model
        )

      run quoteCmd
      Expect.equal (quoted |> Seq.toList) [ headCommit ] "the quote sink"

      let model, externalCmd =
        RepositoryHome.update(
          p,
          RepositoryHome.ExternalOpened "https://github.com/octocat",
          model
        )

      run externalCmd

      Expect.equal
        (external |> Seq.toList)
        [ "https://github.com/octocat" ]
        "the external sink"

      let model, repositoryCmd =
        RepositoryHome.update(p, RepositoryHome.OpenRepository "dora", model)

      run repositoryCmd
      Expect.equal (repositories |> Seq.toList) [ "dora" ] "the repository sink"

    testCase
      "an organization follow toggles optimistically and rolls back on refusal"
    <| fun () ->
      let env = TestEnv(signedInStore(), FakeApi("{}") :> IHttp)
      let p = orgProps(env, noSinks)
      let initial, _ = RepositoryHome.init p

      let model, _ =
        RepositoryHome.update(
          p,
          RepositoryHome.OrganizationShown(Ok orgProfile),
          initial
        )

      let before = (Option.get model.Organization).FollowersCount

      let model, _ =
        RepositoryHome.update(p, RepositoryHome.FollowToggled, model)

      let followed = Option.get model.Organization
      Expect.isTrue followed.IsFollowing "org follow landed"
      Expect.isTrue model.FollowBusy "org follow busy"

      Expect.equal
        followed.FollowersCount
        (before |> Option.map((+) 1))
        "org count rose"

      let model, _ =
        RepositoryHome.update(
          p,
          RepositoryHome.FollowDone(true, Error(TransportFailed "offline")),
          model
        )

      let rolled = Option.get model.Organization
      Expect.isFalse rolled.IsFollowing "org follow rolled back"
      Expect.equal rolled.FollowersCount before "org count rolled back"
      Expect.isFalse model.FollowBusy "org follow settled"
      Expect.isSome model.FollowError "org refusal kept"

      let model, _ =
        RepositoryHome.update(
          p,
          RepositoryHome.FollowToggled,
          {
            model with
                Organization = Some { rolled with IsFollowing = true }
                FollowBusy = false
                FollowError = None
          }
        )

      let unfollowed = Option.get model.Organization
      Expect.isFalse unfollowed.IsFollowing "org unfollow landed"

      Expect.equal
        unfollowed.FollowersCount
        (before |> Option.map(fun count -> count - 1))
        "org count fell"

    testCase
      "an organization switches between commits and mentions tabs with cursor pagination"
    <| fun () ->
      let env = TestEnv(signedInStore(), FakeApi("{}") :> IHttp)
      let p = orgProps(env, noSinks)
      let initial, _ = RepositoryHome.init p

      Expect.equal initial.Kind RepositoryHome.OrgRepo "org kind"
      Expect.equal initial.OrgTab RepositoryHome.Commits "starts on commits"
      Expect.isTrue initial.Loading "org profile reading"
      Expect.isTrue initial.CommitsLoading "org commits reading"
      Expect.isFalse initial.MentionsLoaded "mentions deferred until tab switch"

      let model, _ =
        RepositoryHome.update(
          p,
          RepositoryHome.OrganizationShown(Ok orgProfile),
          initial
        )

      let firstCommits = {
        orgCommitsPage with
            NextCursor = Some "c-next"
      }

      let model, _ =
        RepositoryHome.update(
          p,
          RepositoryHome.CommitsFetched(Ok firstCommits),
          model
        )

      let model, _ =
        RepositoryHome.update(p, RepositoryHome.MoreRequested, model)

      Expect.isTrue model.CommitsLoading "commits cursor started"

      let model, _ =
        RepositoryHome.update(
          p,
          RepositoryHome.CommitsAppended(Ok orgCommitsPage),
          model
        )

      Expect.equal
        model.Commits.Length
        (firstCommits.Items.Length + orgCommitsPage.Items.Length)
        "commits appended"

      Expect.isNone model.CommitsCursor "commits cursor spent"

      let model, _ =
        RepositoryHome.update(
          p,
          RepositoryHome.OrgFeedSelected RepositoryHome.Mentions,
          model
        )

      Expect.equal model.OrgTab RepositoryHome.Mentions "switched to mentions"
      Expect.isTrue model.MentionsLoading "mentions read started"

      let model, _ =
        RepositoryHome.update(
          p,
          RepositoryHome.MentionsFetched(Ok orgMentionsPage),
          model
        )

      Expect.isTrue model.MentionsLoaded "mentions marked loaded"
      Expect.equal model.Mentions orgMentionsPage.Items "mentions landed"
      Expect.equal model.MentionsCursor (Some "next") "mentions cursor"

      let model, _ =
        RepositoryHome.update(p, RepositoryHome.MoreRequested, model)

      Expect.isTrue model.MentionsLoading "mentions cursor started"

      let model, _ =
        RepositoryHome.update(
          p,
          RepositoryHome.MentionsAppended(Ok orgMentionsNextPage),
          model
        )

      Expect.equal
        model.Mentions.Length
        (orgMentionsPage.Items.Length + orgMentionsNextPage.Items.Length)
        "mentions appended"

      Expect.isNone model.MentionsCursor "mentions cursor spent"

      let model, _ =
        RepositoryHome.update(
          p,
          RepositoryHome.OrgFeedSelected RepositoryHome.Commits,
          model
        )

      let model, _ =
        RepositoryHome.update(
          p,
          RepositoryHome.OrgFeedSelected RepositoryHome.Mentions,
          model
        )

      Expect.isFalse model.MentionsLoading "loaded mentions not re-fetched"

    testCase
      "an organization admins drawer opens when admins exist and stays closed when empty"
    <| fun () ->
      let changes = ResizeArray<bool>()
      let env = TestEnv(signedInStore(), FakeApi("{}") :> IHttp)
      let p = orgProps(env, { noSinks with Lists = changes.Add })
      let initial, _ = RepositoryHome.init p

      let emptyModel, _ =
        RepositoryHome.update(
          p,
          RepositoryHome.OrganizationShown(Ok orgProfile),
          initial
        )

      let emptyModel, emptyCmd =
        RepositoryHome.update(p, RepositoryHome.AdminsRequested, emptyModel)

      run emptyCmd
      Expect.isNone emptyModel.People "empty admins stays closed"
      Expect.isEmpty (changes |> Seq.toList) "no list change on empty admins"

      let withAdmins, _ =
        RepositoryHome.update(
          p,
          RepositoryHome.OrganizationShown(Ok orgProfileWithAdmins),
          initial
        )

      let opened, openCmd =
        RepositoryHome.update(p, RepositoryHome.AdminsRequested, withAdmins)

      run openCmd
      let people = Option.get opened.People
      Expect.equal people.Kind RepositoryHome.Admins "admins list kind"
      Expect.equal people.Items.Length 1 "one admin listed"
      Expect.equal people.Items.Head.Handle "octocat" "admin handle"
      Expect.equal (changes |> Seq.toList) [ true ] "drawer opened"

      let closed, closeCmd =
        RepositoryHome.update(p, RepositoryHome.PeopleClosed, opened)

      run closeCmd
      Expect.isNone closed.People "admins drawer closed"
      Expect.equal (changes |> Seq.toList) [ true; false ] "drawer closed"

    testCaseAsync
      "an organization home calls organization endpoints, switches tabs, toggles follow, and opens admins"
      (async {
        let profileWithAdminsJson =
          organizationProfileJson.Replace(
            "\"admins\":[]",
            "\"admins\":[{\"id\":\"018f4c1e-6f8a-7c3a-9b2d-5e6f7a8b9c0d\",\"handle\":\"octocat\",\"name\":\"The Octocat\",\"avatar_url\":null}]"
          )

        let api =
          FakeApi(fun request ->
            if request.Target = "/api/v1/organizations/devnull" then
              ok profileWithAdminsJson
            else
              match
                organizationAnswer(organizationMentionsPageJson, request)
              with
              | ValueSome answer -> answer
              | ValueNone -> ok "{}")

        let external = ResizeArray<string>()
        let repositories = ResizeArray<string>()
        let listChanges = ResizeArray<bool>()

        let! window, listsView, handle =
          probeUiAsync(fun () ->
            let env = TestEnv(signedInStore(), api :> IHttp)

            let p =
              orgProps(
                env,
                {
                  noSinks with
                      External = external.Add
                      Repository = repositories.Add
                      Lists = listChanges.Add
                }
              )

            let view, handle =
              DevNull.Client.Programs.runPage(
                (env :> DevNull.Client.Env.IProvideDispatcher).Dispatcher,
                RepositoryHome.program p
              )

            let root = Grid(ColumnDefinitions = ColumnDefinitions "*,380")

            Grid.SetColumn(view.Center, 0)
            Grid.SetColumn(view.Lists, 1)
            root.Children.Add view.Center
            root.Children.Add view.Lists

            let window = Window(Width = 1200.0, Height = 800.0, Content = root)
            window.Show()
            window, view.Lists, handle)

        let findButton(name: string) =
          window.GetVisualDescendants()
          |> Seq.tryPick(function
            | :? Button as b when b.Name = name -> Some b
            | _ -> None)

        let findAdminButton() =
          listsView.GetVisualDescendants()
          |> Seq.tryPick(function
            | :? Button as b ->
              let hasOctocat =
                b.GetVisualDescendants()
                |> Seq.exists(function
                  | :? TextBlock as tb -> tb.Text = "The Octocat"
                  | _ -> false)

              if hasOctocat then Some b else None
            | _ -> None)

        let buttonText(b: Button) =
          match b.Content with
          | :? string as text -> text
          | :? TextBlock as tb -> tb.Text
          | _ -> ""

        let! headerReady =
          waitForAsync(
            3000,
            (fun () ->
              window.GetVisualDescendants()
              |> Seq.tryPick(function
                | :? Border as b when b.Name = "OrgBadge" ->
                  match b.Child with
                  | :? TextBlock as tb -> Option.ofObj tb.Text
                  | _ -> None
                | _ -> None)),
            (=)(Some "ORG")
          )

        Expect.isTrue headerReady "org header and badge rendered"

        let! () =
          onUiAsync(fun () ->
            findButton "OrgWebsite" |> Option.iter click
            findButton "OrgGithub" |> Option.iter click)

        Expect.equal
          (external |> Seq.toList)
          [ "https://devnull.example"; "https://github.com/devnull" ]
          "org external links opened"

        let! () =
          onUiAsync(fun () ->
            findButton "RepositoryFollow" |> Option.iter click)

        let! followed =
          waitForAsync(
            3000,
            (fun () ->
              findButton "RepositoryFollow"
              |> Option.exists(fun b ->
                b.IsEnabled && buttonText b = "FOLLOWING")),
            id
          )

        Expect.isTrue followed "org follow settled"

        let! () =
          onUiAsync(fun () ->
            findButton "RepositoryFollow" |> Option.iter click)

        let! unfollowed =
          waitForAsync(
            3000,
            (fun () ->
              findButton "RepositoryFollow"
              |> Option.exists(fun b -> b.IsEnabled && buttonText b = "FOLLOW")),
            id
          )

        Expect.isTrue unfollowed "org unfollow settled"

        let! () =
          onUiAsync(fun () -> findButton "OrgTabMentions" |> Option.iter click)

        let! mentionsFetched =
          waitForAsync(
            3000,
            (fun () ->
              api.Requests
              |> List.exists(fun r ->
                r.Target.StartsWith "/api/v1/organizations/devnull/mentions")),
            id
          )

        Expect.isTrue mentionsFetched "org mentions fetched"

        let! () =
          onUiAsync(fun () ->
            findButton "RepositoryAdmins" |> Option.iter click)

        let! adminShown =
          waitForAsync(3000, (fun () -> (findAdminButton()).IsSome), id)

        Expect.isTrue adminShown "admin row rendered"

        let! () = onUiAsync(fun () -> findAdminButton() |> Option.iter click)

        let! () =
          onUiAsync(fun () ->
            findButton "RepositoryPeopleClose" |> Option.iter click)

        let! drawerClosed =
          waitForAsync(
            3000,
            (fun () -> (listChanges |> Seq.toList) = [ true; false ]),
            id
          )

        Expect.isTrue drawerClosed "admins drawer closed"

        let! () =
          onUiAsync(fun () ->
            handle.Dispose()
            window.Close())

        let targets = api.Requests |> List.map _.Target

        Expect.isTrue
          (targets |> List.exists(fun t -> t = "/api/v1/organizations/devnull"))
          "fetched organization profile"

        Expect.isTrue
          (targets
           |> List.exists(fun t ->
             t.StartsWith "/api/v1/organizations/devnull/commits"))
          "fetched organization commits"

        Expect.isTrue
          (targets
           |> List.exists(fun t ->
             t.StartsWith "/api/v1/organizations/devnull/mentions"))
          "fetched organization mentions"

        Expect.isFalse
          (targets |> List.exists(fun t -> t.Contains "/api/v1/users/"))
          "never called user endpoints for organization"

        Expect.equal
          (repositories |> Seq.toList)
          [ "octocat" ]
          "clicking admin opened user repository"

        Expect.equal
          (listChanges |> Seq.toList)
          [ true; false ]
          "admins drawer opened and closed"
      })
  ]
