module DevNull.Client.UI.Tests.GuildJoinedTests

open System
open Avalonia
open Avalonia.Controls
open Avalonia.VisualTree
open Expecto

open DevNull.Client.Core.ApiTypes
open DevNull.Client.Core.Http
open DevNull.Client.GuildBoard
open DevNull.Client.UI.Tests.App
open DevNull.Client.UI.Tests.Fixtures
open DevNull.Client.UI.Tests.Harness

let private makeCommit
  (id: string, handle: string, createdAt: DateTimeOffset)
  : CommitNode =
  LiveCommit {
    Id = id
    ShortHash = id
    Body = $"Commit {id}"
    BodySegments = []
    PreviewSegments = None
    Mentions = []
    ParentId = None
    Parent = None
    HtmlUrl = $"https://dev-null.sh/@{handle}/{id}"
    CreatedAt = createdAt
    StarsCount = Some 0
    RepliesCount = Some 0
    Status = CommitStatus.Approved
    Author =
      Person {
        Id = $"user-{handle}"
        Handle = handle
        Name = handle
        AvatarUrl = None
        Bio = None
        Lane = None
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

let private textTop(window: Window, text: string) : float option =
  window.GetVisualDescendants()
  |> Seq.tryPick(function
    | :? TextBlock as block when
      block.IsEffectivelyVisible && textBlockShows(block, text)
      ->
      block.TranslatePoint(Point(0.0, 0.0), window)
      |> Option.ofNullable
      |> Option.map _.Y
    | _ -> None)

let tests =
  testList "website joined guilds" [
    test
      "firstReadCommitId returns the first read commit when preceded by another author" {
      let readFrom = DateTimeOffset(2026, 10, 20, 4, 15, 0, TimeSpan.Zero)

      let commits = [
        makeCommit("c1", "kai", readFrom.AddMinutes 10.0)
        makeCommit("c2", "octocat", readFrom.AddMinutes 5.0)
        makeCommit("c3", "octocat", readFrom)
        makeCommit("c4", "ada", readFrom.AddMinutes -5.0)
      ]

      Expect.equal
        (GuildBoard.firstReadCommitId(commits, readFrom, "octocat"))
        (Some "c3")
        "expected the first commit at or before readFrom"
    }

    test
      "firstReadCommitId returns None when only viewer commits precede the watermark" {
      let readFrom = DateTimeOffset(2026, 10, 20, 4, 15, 0, TimeSpan.Zero)

      let commits = [
        makeCommit("c1", "octocat", readFrom.AddMinutes 10.0)
        makeCommit("c2", "kai", readFrom.AddMinutes -5.0)
      ]

      Expect.equal
        (GuildBoard.firstReadCommitId(commits, readFrom, "octocat"))
        None
        "viewer's own commits should not trigger the unseen divider"
    }

    test
      "firstReadCommitId returns None when no commit is at or before the watermark or none precedes it" {
      let readFrom = DateTimeOffset(2026, 10, 20, 4, 15, 0, TimeSpan.Zero)

      let allNew = [
        makeCommit("c1", "kai", readFrom.AddMinutes 10.0)
        makeCommit("c2", "ada", readFrom.AddMinutes 5.0)
      ]

      let allRead = [
        makeCommit("c1", "kai", readFrom)
        makeCommit("c2", "ada", readFrom.AddMinutes -5.0)
      ]

      Expect.equal
        (GuildBoard.firstReadCommitId(allNew, readFrom, "octocat"))
        None
        "all-unseen board has no first read commit"

      Expect.equal
        (GuildBoard.firstReadCommitId(allRead, readFrom, "octocat"))
        None
        "all-read board has no unseen commits before the first read commit"
    }

    test "firstReadCommitId skips tombstones while scanning" {
      let readFrom = DateTimeOffset(2026, 10, 20, 4, 15, 0, TimeSpan.Zero)

      let commits = [
        Tombstone {
          Id = "t1"
          ParentId = None
          DeletedAt = readFrom.AddMinutes 6.0
          RepliesCount = None
        }
        makeCommit("c1", "kai", readFrom.AddMinutes 5.0)
        Tombstone {
          Id = "t2"
          ParentId = None
          DeletedAt = readFrom.AddMinutes 1.0
          RepliesCount = None
        }
        makeCommit("c2", "ada", readFrom.AddMinutes -1.0)
      ]

      Expect.equal
        (GuildBoard.firstReadCommitId(commits, readFrom, "octocat"))
        (Some "c2")
        "tombstones should not block finding the first read commit"
    }

    testCaseAsync
      "joined guilds appear in the Website sidebar with 99+ formatting and 0 hidden"
      (async {
        let api = joinedGuildsApi()
        let! window = startShell(signedInStore(), api :> IHttp)

        let! heading = seesVisible(window, "Your guilds")
        Expect.isTrue heading "Your guilds heading never appeared"

        let! rustShown = seesVisible(window, "Rustaceans")
        let! fsharpShown = seesVisible(window, "F# Crafters")
        let! nixShown = seesVisible(window, "NixOS")
        Expect.isTrue rustShown "Rustaceans row never appeared"
        Expect.isTrue fsharpShown "F# Crafters row never appeared"
        Expect.isTrue nixShown "NixOS row never appeared"

        let! rustBadgeText, fsharpBadgeText, nixBadgeVisible =
          probeUiAsync(fun () ->
            let badgeText(name: string) =
              controlByName(window, name)
              |> Option.bind(fun control ->
                if not control.IsVisible then
                  None
                else
                  control.GetVisualDescendants()
                  |> Seq.tryPick(function
                    | :? TextBlock as block -> Some block.Text
                    | _ -> None))

            let nixVisible =
              controlByName(window, "JoinedGuildBadge_nix")
              |> Option.map _.IsVisible
              |> Option.defaultValue true

            badgeText "JoinedGuildBadge_rust",
            badgeText "JoinedGuildBadge_fsharp",
            nixVisible)

        Expect.equal
          rustBadgeText
          (Some "99+")
          "missed commits > 99 should render as 99+"

        Expect.equal
          fsharpBadgeText
          (Some "4")
          "small missed commits count should render directly"

        Expect.isFalse
          nixBadgeVisible
          "zero missed commits badge should stay hidden"

        do! onUiAsync(fun () -> window.Close())
      })

    testCaseAsync
      "opening a joined guild board marks it read, clears the sidebar badge, and shows the unseen divider"
      (async {
        let api = joinedGuildsApi()
        let! window = startShell(signedInStore(), api :> IHttp)

        let! rustShown = seesVisible(window, "Rustaceans")
        Expect.isTrue rustShown "Rustaceans row never appeared"

        let! badgeShown =
          waitForAsync(
            5000,
            (fun () -> controlByName(window, "JoinedGuildBadge_rust")),
            Option.exists _.IsVisible
          )

        Expect.isTrue badgeShown "Rustaceans missed badge never appeared"

        do! clickNamed(window, "JoinedGuildRow_rust")

        let! unseenShown = seesVisible(window, "↑ new since your last visit")
        Expect.isTrue unseenShown "the unseen divider never appeared"

        let! newerShown =
          seesVisible(window, "Clippy pedantic caught a subtle bug.")

        let! firstReadShown =
          seesVisible(window, "First read commit from yesterday.")

        Expect.isTrue newerShown "unseen commit never rendered"
        Expect.isTrue firstReadShown "first read commit never rendered"

        let! marked =
          waitForAsync(
            5000,
            (fun () ->
              api.Requests
              |> List.exists(fun req ->
                req.Method = "PUT" && req.Target = "/api/v1/guilds/rust/read")),
            id
          )

        Expect.isTrue marked "PUT /api/v1/guilds/rust/read was never sent"

        let! clearedOnBoard =
          waitForAsync(
            5000,
            (fun () -> controlByName(window, "JoinedGuildBadge_rust")),
            Option.exists(fun control -> not control.IsVisible)
          )

        Expect.isTrue
          clearedOnBoard
          "sidebar badge did not hide while viewing the guild board"

        let! positions =
          probeUiAsync(fun () ->
            textTop(window, "Clippy pedantic caught a subtle bug."),
            textTop(window, "↑ new since your last visit"),
            textTop(window, "First read commit from yesterday."))

        match positions with
        | Some unseenY, Some dividerY, Some firstReadY ->
          Expect.isLessThan
            unseenY
            dividerY
            "unseen commit should sit above the divider"

          Expect.isLessThan
            dividerY
            firstReadY
            "divider should sit above the first read commit"
        | _ ->
          failtest "could not measure commit and divider vertical positions"

        // Navigate away and verify the cleared missed count stays hidden.
        do! clickWhenShown(window, "Log")
        let! logShown = seesVisible(window, "It was DNS.")
        Expect.isTrue logShown "returning to log never rendered"

        let! staysCleared =
          probeUiAsync(fun () ->
            controlByName(window, "JoinedGuildBadge_rust")
            |> Option.map(fun control -> not control.IsVisible)
            |> Option.defaultValue false)

        Expect.isTrue
          staysCleared
          "cleared missed-commits badge reappeared after leaving the board"

        do! onUiAsync(fun () -> window.Close())
      })

    testCaseAsync
      "a Following commit with JoinedGuild displays because you joined beside the guild badge"
      (async {
        let api = joinedGuildsApi()
        let! window = startShell(signedInStore(), api :> IHttp)

        let! logShown = seesVisible(window, "It was DNS.")
        Expect.isTrue logShown "initial log never rendered"

        do! clickWhenShown(window, "Following")

        let! commitShown =
          seesVisible(window, "Zero-cost abstractions still need a profiler.")

        Expect.isTrue commitShown "Following commit never rendered"

        let! attributionShown = seesVisible(window, "because you joined")
        Expect.isTrue attributionShown "because you joined never rendered"

        let! lineHasBadge =
          probeUiAsync(fun () ->
            controlByName(window, "JoinedGuildLine")
            |> Option.map(fun line ->
              hasText(line, "because you joined")
              && hasText(line, "Rustaceans"))
            |> Option.defaultValue false)

        Expect.isTrue
          lineHasBadge
          "JoinedGuildLine did not pair 'because you joined' with the Rustaceans badge"

        do! onUiAsync(fun () -> window.Close())
      })

    testCaseAsync
      "a commit with JoinedGuild and no matching Guild summary falls back to a clickable #handle badge"
      (async {
        let handleOnlyCommitJson =
          """{"id":"018f4c1e-7a99-7c3a-9b2d-5e6f7a8b9c0d","short_hash":"99a8b7c","body":"Fallback handle attribution.","body_segments":[],"preview_segments":null,"mentions":[],"parent_id":null,"quoted_commit_id":null,"html_url":"https://dev-null.sh/@kai-kou/018f4c1e-7a99-7c3a-9b2d-5e6f7a8b9c0d","created_at":"2026-10-20T04:22:00Z","stars_count":1,"replies_count":0,"status":"approved","is_pinned":false,"pasteis_count":0,"starred":false,"author":{"id":"01a151db-7fee-727b-a7ce-c911a7550002","handle":"kai-kou","name":"Kai","avatar_url":null,"lane":2},"images":[],"guild":null,"joined_guild":"rust"}"""

        let fallbackFollowingJson =
          sprintf
            "{\"data\":[%s],\"links\":{},\"meta\":{\"per_page\":20,\"next_cursor\":null,\"prev_cursor\":null},\"log\":\"following\",\"is_ranked\":false,\"new_commits_count\":null,\"suggestions\":[]}"
            handleOnlyCommitJson

        let api =
          FakeApi(fun request ->
            if
              request.Method = "GET" && request.Target = "/api/v1/me/guilds"
            then
              ok joinedGuildsJson
            elif
              request.Method = "PUT"
              && request.Target.StartsWith "/api/v1/guilds/"
              && request.Target.EndsWith "/read"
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
              ok fallbackFollowingJson
            elif request.Target.StartsWith "/api/v1/log/" then
              ok logPageJson
            else
              (match accountAnswer request with
               | ValueSome answer -> answer
               | ValueNone -> ok "{}"))

        let! window = startShell(signedInStore(), api :> IHttp)

        let! logShown = seesVisible(window, "It was DNS.")
        Expect.isTrue logShown "initial log never rendered"

        do! clickWhenShown(window, "Following")

        let! fallbackShown = seesVisible(window, "Fallback handle attribution.")
        Expect.isTrue fallbackShown "fallback commit never rendered"

        let! lineHasHandle =
          probeUiAsync(fun () ->
            controlByName(window, "JoinedGuildLine")
            |> Option.map(fun line ->
              hasText(line, "because you joined") && hasText(line, "#rust"))
            |> Option.defaultValue false)

        Expect.isTrue
          lineHasHandle
          "JoinedGuildLine did not render #rust fallback badge"

        do! clickWhenShown(window, "#rust")

        let! boardShown =
          seesVisible(window, "Borrow checker saved my weekend.")

        Expect.isTrue
          boardShown
          "clicking #rust badge did not open the guild board"

        do! onUiAsync(fun () -> window.Close())
      })
  ]
