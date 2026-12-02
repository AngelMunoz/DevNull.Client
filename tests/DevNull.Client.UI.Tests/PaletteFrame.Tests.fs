module DevNull.Client.UI.Tests.PaletteFrame

open System
open Avalonia.Controls
open Avalonia.Input
open Avalonia.Interactivity
open Avalonia.VisualTree
open Expecto
open DevNull.Client.Core.Http
open DevNull.Client.Editor
open DevNull.Client.Stores
open DevNull.Client.UI.Tests.EditorFrame
open DevNull.Client.UI.Tests.Fixtures
open DevNull.Client.UI.Tests.Harness

let controlByName(root: Control, name: string) =
  root.GetVisualDescendants()
  |> Seq.tryFind(fun visual -> visual.Name = name)
  |> Option.map(fun visual -> visual :?> Control)

let visible(root: Control, name: string) =
  controlByName(root, name)
  |> Option.exists(fun control -> control.IsEffectivelyVisible)

let rowHasText(root: Control, name: string, text: string) =
  controlByName(root, name)
  |> Option.exists(fun row ->
    row.GetVisualDescendants()
    |> Seq.choose(fun visual ->
      match visual with
      | :? TextBlock as block -> block.Text |> Option.ofObj
      | _ -> None)
    |> Seq.exists(fun value -> value.Contains text))

let clickName(root: Control, name: string) : Async<unit> =
  onUiAsync(fun () ->
    controlByName(root, name)
    |> Option.iter(fun control ->
      match control with
      | :? Button as button -> click button
      | _ -> ()))

let typeQuery(window: Window, text: string) : Async<unit> =
  onUiAsync(fun () ->
    controlByName(window, "SearchInput")
    |> Option.iter(fun control ->
      match control with
      | :? TextBox as box -> box.Text <- text
      | _ -> ()))

let pressEnter(window: Window) : Async<unit> =
  onUiAsync(fun () ->
    controlByName(window, "SearchInput")
    |> Option.iter(fun control ->
      control.RaiseEvent(
        KeyEventArgs(RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter)
      )))



let mountAt1600(api: FakeApi) : Async<Window * IDisposable> = async {
  let env = TestEnv(signedInStore(), api :> IHttp)
  let props = EditorFrame.props env

  return!
    probeUiAsync(fun () ->
      let control, handle = EditorRoot.mount(ui, props)

      let window = Window(Width = 1600.0, Height = 900.0, Content = control)

      window.Show()
      window, handle)
}

let close(window: Window, handle: IDisposable) : Async<unit> =
  onUiAsync(fun () ->
    window.Close()
    handle.Dispose())

let tests =
  testList "editor palette headless" [
    testCaseAsync
      "E4: the dialog renders and maps enter to a repo or thread"
      (async {
        let api = searchApi(false, false)
        let! window, handle = mountAt1600(api)

        let! shown =
          waitForAsync(
            8000,
            (fun () -> window),
            fun root -> hasText(root, "It was DNS.")
          )

        Expect.isTrue shown "the history never rendered"

        do! clickName(window, "EditorSearch")

        let! opened =
          waitForAsync(
            5000,
            (fun () -> window),
            fun root -> visible(root, "SearchInput")
          )

        Expect.isTrue opened "the header search never opened the web dialog"

        let! commands =
          waitForAsync(
            5000,
            (fun () -> window),
            fun root -> visible(root, "PaletteCommand-0")
          )

        Expect.isTrue commands "the command strip never rendered"

        do! typeQuery(window, "kai")

        let! peopleSearched =
          waitForAsync(
            5000,
            (fun () -> api.Requests),
            fun requests ->
              requests
              |> List.exists(fun request ->
                request.Target.StartsWith "/api/v1/search/profiles")
          )

        Expect.isTrue peopleSearched "the people search never ran"

        let! person =
          waitForAsync(
            5000,
            (fun () -> window),
            fun root -> visible(root, "SearchRow0")
          )

        Expect.isTrue person "the people result never landed"

        do! pressEnter(window)

        let! repo =
          waitForAsync(
            8000,
            (fun () -> window),
            fun root -> visible(root, "RepoTab")
          )

        Expect.isTrue repo "enter on a person never opened the repository tab"

        do! clickName(window, "EditorSearch")

        let! reopened =
          waitForAsync(
            5000,
            (fun () -> window),
            fun root -> visible(root, "SearchInput")
          )

        Expect.isTrue reopened "the search dialog never reopened"

        do! typeQuery(window, "kai kou")

        let! commitsSearched =
          waitForAsync(
            5000,
            (fun () -> api.Requests),
            fun requests ->
              requests
              |> List.exists(fun request ->
                request.Target.StartsWith "/api/v1/search/commits")
          )

        Expect.isTrue commitsSearched "the commit search never ran"

        Expect.isTrue
          (api.Requests
           |> List.exists(fun request ->
             request.Target.StartsWith "/api/v1/search/commits"
             && request.Target.Contains "limit=5"))
          "the hosted dialog did not use its web limit"

        let! commit =
          waitForAsync(
            5000,
            (fun () -> window),
            fun root -> rowHasText(root, "SearchRow0", "It was DNS.")
          )

        Expect.isTrue commit "the commit result never landed"

        do! pressEnter(window)

        let! thread =
          waitForAsync(
            8000,
            (fun () -> window),
            fun root -> hasText(root, "REPLIES 3")
          )

        Expect.isTrue thread "enter on a commit never opened the thread tab"

        do! close(window, handle)
      })

    testCaseAsync
      "see all opens a search results tab and closes the dialog"
      (async {
        let api = searchApi(false, false)
        let! window, handle = mountAt1600(api)

        let! shown =
          waitForAsync(
            8000,
            (fun () -> window),
            fun root -> hasText(root, "It was DNS.")
          )

        Expect.isTrue shown "the history never rendered"

        do! clickName(window, "EditorSearch")

        let! opened =
          waitForAsync(
            5000,
            (fun () -> window),
            fun root -> visible(root, "SearchInput")
          )

        Expect.isTrue opened "the header search never opened the dialog"

        do! typeQuery(window, "kai kou")

        let! seeAll =
          waitForAsync(
            8000,
            (fun () -> window),
            fun root -> visible(root, "SearchRow0")
          )

        Expect.isTrue seeAll "the search rows never rendered"

        do! pressEnter(window)

        let! tab =
          waitForAsync(
            8000,
            (fun () -> window),
            fun root ->
              visible(root, "EditorTab-search:kai kou")
              && visible(root, "EditorSearchTab-kai kou")
              && rowHasText(root, "EditorTab-search:kai kou", "search: kai kou")
          )

        Expect.isTrue tab "see all never opened the search results tab"

        let! dialogClosed =
          waitForAsync(
            5000,
            (fun () -> window),
            fun root -> not(visible(root, "SearchInput"))
          )

        Expect.isTrue dialogClosed "the dialog stayed over the search tab"

        let! person =
          waitForAsync(
            8000,
            (fun () -> window),
            fun root -> visible(root, "SearchPerson-kai-kou")
          )

        Expect.isTrue person "the people result never reached the search tab"

        let! commit =
          waitForAsync(
            8000,
            (fun () -> window),
            fun root -> hasText(root, "It was DNS.")
          )

        Expect.isTrue commit "the commit result never reached the search tab"

        Expect.isTrue
          (api.Requests
           |> List.exists(fun request ->
             request.Target.StartsWith "/api/v1/search/commits"
             && request.Target.Contains "limit=20"))
          "the search tab did not ask for its own page"

        do! clickName(window, "EditorTabClose-search:kai kou")

        let! closed =
          waitForAsync(
            5000,
            (fun () -> window),
            fun root -> not(visible(root, "EditorSearchTab-kai kou"))
          )

        Expect.isTrue closed "the search results tab did not close"

        do! close(window, handle)
      })

    testCaseAsync
      "opening an organization from the palette opens an OrgRepo tab and disposes it on close"
      (async {
        let orgProfileJson =
          sprintf
            """{"data":{"handle":"acme","name":"Acme","avatar_url":null,"bio":"The org.","location":"Berlin","website":"https://acme.example","github_url":"https://github.com/acme","html_url":"https://dev-null.sh/org/acme","is_followed":false,"can_claim":false,"settings_url":null,"lane":null,"followers_count":7,"admins":[%s]}}"""
            apiUserJson

        let orgCommitsJson =
          sprintf
            """{"data":[%s],"links":{},"meta":{"per_page":20,"next_cursor":null,"prev_cursor":null}}"""
            (commitJson.Replace("It was DNS.", "Org release commit."))

        let orgMentionsJson =
          sprintf
            """{"data":[%s],"links":{},"meta":{"per_page":20,"next_cursor":null,"prev_cursor":null}}"""
            (secondCommitJson.Replace(
              "Second commit.",
              "Mentioning @acme here."
            ))

        let api =
          FakeApi(fun request ->
            if request.Target.StartsWith "/api/v1/search/profiles" then
              ok
                """{"users":[],"organizations":[{"handle":"acme","name":"Acme","avatar_url":null,"bio":"The org.","website":"https://acme.example","github_url":"https://github.com/acme","html_url":"https://dev-null.sh/org/acme","lane":null,"followers_count":7,"is_followed":false}]}"""
            elif request.Target.StartsWith "/api/v1/search/commits" then
              ok """{"data":[]}"""
            elif request.Target = "/api/v1/organizations/acme" then
              ok orgProfileJson
            elif
              request.Target.StartsWith "/api/v1/organizations/acme/commits"
            then
              ok orgCommitsJson
            elif
              request.Target.StartsWith "/api/v1/organizations/acme/mentions"
            then
              ok orgMentionsJson
            elif request.Target = "/api/v1/organizations/acme/follow" then
              ok "{}"
            elif request.Target.StartsWith "/api/v1/log/" then
              ok logPageJson
            elif request.Target.StartsWith "/api/v1/scheduled-commits" then
              ok "{}"
            else
              (match accountAnswer request with
               | ValueSome answer -> answer
               | ValueNone -> ok "{}"))

        let! window, handle = mountAt1600 api

        let! shown =
          waitForAsync(
            8000,
            (fun () -> window),
            fun root -> hasText(root, "It was DNS.")
          )

        Expect.isTrue shown "the history never rendered"

        do! clickName(window, "EditorSearch")

        let! opened =
          waitForAsync(
            5000,
            (fun () -> window),
            fun root -> visible(root, "SearchInput")
          )

        Expect.isTrue opened "the search dialog never opened"

        do! typeQuery(window, "@acme")

        let! profilesSearched =
          waitForAsync(
            5000,
            (fun () -> api.Requests),
            fun requests ->
              requests
              |> List.exists(fun request ->
                request.Target.StartsWith "/api/v1/search/profiles")
          )

        Expect.isTrue profilesSearched "the profile search never ran"

        let! orgRow =
          waitForAsync(
            5000,
            (fun () -> window),
            fun root -> visible(root, "SearchRow0")
          )

        Expect.isTrue orgRow "the organization result never rendered"

        do! pressEnter window

        let! orgTab =
          waitForAsync(
            8000,
            (fun () -> window),
            fun root ->
              visible(root, "EditorTab-org:acme")
              && rowHasText(root, "EditorTab-org:acme", "@acme (org)")
              && visible(root, "RepoOrgTag")
              && hasText(root, "Org release commit.")
          )

        Expect.isTrue orgTab "enter on an organization never opened OrgRepo"

        Expect.isFalse
          (api.Requests
           |> List.exists(fun req -> req.Target = "/api/v1/users/acme"))
          "OrgRepo fetched /users/acme instead of /organizations/acme"

        let! liveAfterOpen = probeUiAsync(fun () -> RepoTab.Live.current())
        Expect.equal liveAfterOpen 1 "OrgRepo did not mount one RepoTab program"

        let! followBefore =
          waitForAsync(
            5000,
            (fun () -> window),
            fun root -> rowHasText(root, "RepoFollow", "FOLLOW")
          )

        Expect.isTrue followBefore "FOLLOW button never rendered"

        do! clickName(window, "RepoFollow")

        let! followed =
          waitForAsync(
            5000,
            (fun () -> window),
            fun root -> rowHasText(root, "RepoFollow", "FOLLOWING")
          )

        Expect.isTrue followed "FOLLOW button did not toggle to FOLLOWING"

        Expect.isTrue
          (api.Requests
           |> List.exists(fun req ->
             req.Method = "POST"
             && req.Target = "/api/v1/organizations/acme/follow"))
          "POST /organizations/acme/follow did not run"

        do! clickName(window, "RepoAdmins")

        let! adminsOpen =
          waitForAsync(
            5000,
            (fun () -> window),
            fun root ->
              visible(root, "RepoListClose")
              && visible(root, "RepoList-octocat")
          )

        Expect.isTrue adminsOpen "ADMINS inline list never opened"

        do! clickName(window, "RepoListClose")

        let! adminsClosed =
          waitForAsync(
            3000,
            (fun () -> window),
            fun root -> not(visible(root, "RepoListClose"))
          )

        Expect.isTrue adminsClosed "ADMINS inline list never closed"

        do! clickName(window, "RepoOrgMentions")

        let! mentionsShown =
          waitForAsync(
            8000,
            (fun () -> window),
            fun root -> hasText(root, "Mentioning @acme here.")
          )

        Expect.isTrue mentionsShown "MENTIONS switch never loaded mentions"

        do! clickName(window, "EditorTabClose-org:acme")

        let! tabClosed =
          waitForAsync(
            5000,
            (fun () -> window),
            fun root -> not(visible(root, "EditorTab-org:acme"))
          )

        Expect.isTrue tabClosed "organization tab did not close"

        let! liveAfterClose = probeUiAsync(fun () -> RepoTab.Live.current())

        Expect.equal
          liveAfterClose
          0
          "organization RepoTab program outlived its tab"

        do! close(window, handle)
      })
  ]
