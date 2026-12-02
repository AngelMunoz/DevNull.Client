module DevNull.Client.UI.Tests.EditorTypes

open Expecto
open DevNull.Client.Core.ApiTypes
open DevNull.Client.Editor

let private state =
  let tabs = [
    EditorTab.pinned Following
    EditorTab.ordinary(TabId.ordinary "a1b2", "a1b2 @ana")
    EditorTab.ordinary(TabId.ordinary "55aa", "55aa @cy")
  ]

  EditorState.withTabs(tabs, EditorState.initial Following)

let tests =
  testList "editor types" [
    testCase "the pinned tab cannot close" (fun () ->
      let closed = EditorState.closeTab(TabId.history, state)

      Expect.equal
        (EditorState.tabs closed |> List.map EditorTab.id)
        (EditorState.tabs state |> List.map EditorTab.id)
        "the pinned tab left")

    testCase
      "an ordinary tab closes and the history tab takes the focus"
      (fun () ->
        let active = EditorState.selectTab(TabId.ordinary "55aa", state)

        let closed = EditorState.closeTab(TabId.ordinary "55aa", active)

        Expect.equal
          (EditorState.tabs closed |> List.map EditorTab.id)
          [ TabId.history; TabId.ordinary "a1b2" ]
          "the ordinary tab stayed"

        Expect.equal
          (EditorState.activeTab closed)
          TabId.history
          "the focus stayed on the closed tab")

    testCase "a repository tab is ordinary and closes" (fun () ->
      let repo = EditorTab.repo(TabId.repo "octocat", "octocat")
      let opened = EditorState.openTab(repo, EditorState.initial Following)

      Expect.isFalse
        (EditorTab.isPinned repo)
        "the repository tab stayed pinned"

      Expect.equal
        (EditorTab.title repo)
        "@octocat (repo)"
        "the repository title changed"

      let closed = EditorState.closeTab(TabId.repo "octocat", opened)

      Expect.equal
        (EditorState.tabs closed |> List.map EditorTab.id)
        [ TabId.history ]
        "the repository tab did not close")

    testCase "an organization tab is ordinary, distinct from repo, and closes"
    <| fun () ->
      let orgId = TabId.org "acme"
      let repoId = TabId.repo "acme"
      let org = EditorTab.org(orgId, "acme")

      Expect.equal (TabId.key orgId) "org:acme" "the org key changed"
      Expect.isTrue (TabId.isOrg orgId) "the org id did not read as org"
      Expect.isFalse (TabId.isOrg repoId) "a repo id read as org"
      Expect.isFalse (TabId.isRepo orgId) "an org id read as repo"

      Expect.equal
        (TabId.orgHandle orgId)
        (Some "acme")
        "the org id lost its handle"

      Expect.equal
        (TabId.orgHandle repoId)
        None
        "a repo id returned an org handle"

      Expect.equal
        (TabId.orgHandle TabId.history)
        None
        "history returned an org handle"

      Expect.isFalse (EditorTab.isPinned org) "the org tab stayed pinned"
      Expect.equal (EditorTab.title org) "@acme (org)" "the org title changed"

      let opened =
        EditorState.openTab(
          org,
          EditorState.openTab(
            EditorTab.repo(repoId, "acme"),
            EditorState.initial Following
          )
        )

      let again = EditorState.openTab(EditorTab.org(orgId, "acme"), opened)

      Expect.equal
        (EditorState.tabs again |> List.length)
        3
        "the org tab either collided with repo or doubled"

      let closed = EditorState.closeTab(orgId, again)

      Expect.equal
        (EditorState.tabs closed |> List.map EditorTab.id)
        [ TabId.history; repoId ]
        "the org tab did not close"

    testCase "guild tabs are ordinary and close" (fun () ->
      let directory = EditorTab.guilds
      let board = EditorTab.guild(TabId.guild "rust", "rust")

      Expect.equal
        (TabId.key TabId.guilds)
        "guilds"
        "the directory key changed"

      Expect.equal
        (TabId.key(TabId.guild "rust"))
        "guild:rust"
        "the board key changed"

      Expect.isTrue (TabId.isGuilds TabId.guilds) "the directory is not guilds"

      Expect.isTrue
        (TabId.isGuild(TabId.guild "rust"))
        "the board is not a guild"

      Expect.isFalse
        (TabId.isGuild TabId.guilds)
        "the directory read as a board"

      Expect.equal
        (TabId.guildHandle(TabId.guild "rust"))
        (Some "rust")
        "the board lost its handle"

      Expect.equal
        (TabId.guildHandle TabId.history)
        None
        "history gained a handle"

      Expect.equal
        (EditorTab.title directory)
        "GUILDS"
        "the directory title changed"

      Expect.equal
        (EditorTab.title board)
        "#rust (guild)"
        "the board title changed"

      Expect.isFalse (EditorTab.isPinned board) "the board stayed pinned"

      let opened =
        EditorState.openTab(
          board,
          EditorState.openTab(directory, EditorState.initial Following)
        )

      let again =
        EditorState.openTab(
          EditorTab.guild(TabId.guild "rust", "rust"),
          opened
        )

      Expect.equal
        (EditorState.tabs again |> List.length)
        3
        "the board tab doubled"

      let closed = EditorState.closeTab(TabId.guild "rust", again)

      Expect.equal
        (EditorState.tabs closed |> List.map EditorTab.id)
        [ TabId.history; TabId.guilds ]
        "the board tab did not close")

    testCase "the width ladder splits at 1000 and 700" (fun () ->
      Expect.equal (WidthBand.ofWidth 1200.0) Full "1200"
      Expect.equal (WidthBand.ofWidth 1000.0) Full "1000"
      Expect.equal (WidthBand.ofWidth 999.0) Folded "999"
      Expect.equal (WidthBand.ofWidth 700.0) Folded "700"
      Expect.equal (WidthBand.ofWidth 699.0) Trimmed "699"
      Expect.equal (WidthBand.ofWidth 380.0) Trimmed "380")

    testCase "opening the same thread tab twice keeps one" (fun () ->
      let id = TabId.thread "commit"

      let opened =
        EditorState.openTab(
          EditorTab.thread(id, "a1b2 @ana", 3),
          EditorState.initial Following
        )

      let again =
        EditorState.openTab(EditorTab.thread(id, "a1b2 @ana", 9), opened)

      Expect.equal (EditorState.tabs again |> List.length) 2 "the tab doubled"
      Expect.equal (EditorState.activeTab again) id "the thread took the focus")

    testCase "a ref switch retitles the pinned tab" (fun () ->
      let selected = EditorState.selectRef(Trending, state)

      Expect.equal (EditorState.selectedRef selected) Trending "the ref stayed"

      Expect.equal
        (EditorState.tabs selected
         |> List.find(fun tab -> EditorTab.id tab = TabId.history)
         |> EditorTab.title)
        "Trending"
        "the pinned title stayed")

    testCase "syncGuildDirty updates background guild tabs and clears active"
    <| fun () ->
      let rustId = TabId.guild "rust"
      let zigId = TabId.guild "zig"

      let opened =
        EditorState.openTab(
          EditorTab.guild(zigId, "zig"),
          EditorState.openTab(
            EditorTab.guild(rustId, "rust"),
            EditorState.initial Following
          )
        )

      let joined: JoinedGuild list = [
        {
          Handle = "RUST"
          Name = "Rust"
          Emoji = "🦀"
          IconUrl = None
          MissedCommits = 4
          ReadFrom = System.DateTimeOffset.UtcNow
          HtmlUrl = "https://dev-null.sh/guilds/rust"
        }
        {
          Handle = "zig"
          Name = "Zig"
          Emoji = "⚡"
          IconUrl = None
          MissedCommits = 7
          ReadFrom = System.DateTimeOffset.UtcNow
          HtmlUrl = "https://dev-null.sh/guilds/zig"
        }
      ]

      let synced = EditorState.syncGuildDirty(joined, opened)

      let dirtyOf id s =
        EditorState.tabs s
        |> List.find(fun tab -> EditorTab.id tab = id)
        |> EditorTab.dirty

      Expect.equal
        (dirtyOf rustId synced)
        4
        "background guild tab did not pick up missed count"

      Expect.equal (dirtyOf zigId synced) 0 "active guild tab should stay zero"

      let cleared = EditorState.clearGuildDirty("RUST", synced)

      Expect.equal
        (dirtyOf rustId cleared)
        0
        "clearGuildDirty did not zero matched guild tab"
  ]
