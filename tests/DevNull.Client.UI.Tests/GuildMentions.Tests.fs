module DevNull.Client.UI.Tests.GuildMentionsTests

// The guild board's mention and reply surfaces over the fake api: a
// hashtag that names a guild renders the guild chip and opens that
// board, an unmatched hashtag keeps the search click, a board reply
// carries its reply context and the View full thread action instead of
// a pin, and a deleted parent says so.

open System
open Avalonia.Controls
open Avalonia.VisualTree
open Expecto

open DevNull.Client.Core.Http
open DevNull.Client.UI.Tests.App
open DevNull.Client.UI.Tests.Fixtures
open DevNull.Client.UI.Tests.Harness

let tests =
  testList "website guild mentions" [
    testCaseAsync
      "a matched hashtag renders the guild chip and opens its board"
      (async {
        let api = guildMentionsApi()
        let! window = startShell(signedInStore(), api :> IHttp)

        let! logShown = showsText(window, "The Octocat")
        Expect.isTrue logShown "the log never rendered"

        let! chip =
          waitForAsync(
            5000,
            (fun () -> controlByName(window, "GuildMention")),
            (fun control ->
              control
              |> Option.map(fun button ->
                button :? Button && effectiveVisible button)
              |> Option.defaultValue false)
          )

        Expect.isTrue chip "the guild chip never rendered"

        let! rust = seesVisible(window, "Rustaceans")
        Expect.isTrue rust "the chip never carried the guild name"

        do! clickNamed(window, "GuildMention")

        let! boardShown = seesVisible(window, "Bulletin board · Latest commits")
        Expect.isTrue boardShown "the guild board never opened"

        let boardAsked =
          api.Requests
          |> List.exists(fun req ->
            req.Method = "GET" && req.Target.StartsWith "/api/v1/guilds/rust")

        Expect.isTrue boardAsked "the board read never went out"

        do! onUiAsync(fun () -> window.Close())
      })

    testCaseAsync
      "an unmatched hashtag keeps the search click"
      (async {
        let api = guildMentionsApi()
        let! window = startShell(signedInStore(), api :> IHttp)

        let! logShown = showsText(window, "The Octocat")
        Expect.isTrue logShown "the log never rendered"

        let! chipAppeared =
          waitForAsync(
            5000,
            (fun () -> controlByName(window, "GuildMention")),
            Option.isSome
          )

        Expect.isTrue chipAppeared "the matched chip never rendered"

        do! clickWhenShown(window, "#nosuchguild")

        let! searchAsked =
          waitForAsync(
            5000,
            (fun () -> api.Requests),
            (fun requests ->
              requests
              |> List.exists(fun req ->
                req.Target.Contains "search"
                && req.Target.Contains "nosuchguild"))
          )

        Expect.isTrue searchAsked "the tag never opened the search"

        do! onUiAsync(fun () -> window.Close())
      })

    testCaseAsync
      "a reply row shows its reply context and View full thread, never a pin"
      (async {
        let api = guildRepliesApi()
        let! window = startShell(signedInStore(), api :> IHttp)

        let! rustShown = seesVisible(window, "Rustaceans")
        Expect.isTrue rustShown "Rustaceans row never appeared"

        do! clickNamed(window, "JoinedGuildRow_rust")

        // The reply with the live parent names its author.
        let! context = seesVisible(window, "replying to @ada")
        Expect.isTrue context "the live reply context never rendered"

        let! viewThread =
          waitForAsync(
            5000,
            (fun () ->
              controlByName(
                window,
                "ViewThread_018f4c1e-6f8a-7c3a-9b2d-5e6f7a8b9c0d"
              )),
            (fun control ->
              control
              |> Option.map(fun button ->
                button :? Button && hasText(button, "View full thread"))
              |> Option.defaultValue false)
          )

        Expect.isTrue viewThread "the View full thread action never rendered"

        // The moderator board never pins a reply.
        let! pinAppeared =
          waitForAsync(
            3000,
            (fun () ->
              controlByName(
                window,
                "BoardPin_018f4c1e-6f8a-7c3a-9b2d-5e6f7a8b9c0d"
              )),
            (fun control ->
              control
              |> Option.map(fun button -> button :? Button)
              |> Option.defaultValue false)
          )

        Expect.isFalse pinAppeared "the reply carried a pin control"

        let! pinShown = seesVisible(window, "Pin to board")
        Expect.isTrue pinShown "the top-level commit never carried its pin"

        do!
          clickNamed(window, "ViewThread_018f4c1e-6f8a-7c3a-9b2d-5e6f7a8b9c0d")

        let! threadShown = seesVisible(window, "It was DNS.")
        Expect.isTrue threadShown "the reply's thread never opened"

        let threadAsked =
          api.Requests
          |> List.exists(fun req ->
            req.Method = "GET"
            && req.Target.StartsWith
              "/api/v1/commits/018f4c1e-6f8a-7c3a-9b2d-5e6f7a8b9c0d")

        Expect.isTrue threadAsked "the thread read never went out"

        do! onUiAsync(fun () -> window.Close())
      })

    testCaseAsync
      "a reply whose parent stands deleted says so"
      (async {
        let api = guildRepliesApi()
        let! window = startShell(signedInStore(), api :> IHttp)

        let! rustShown = seesVisible(window, "Rustaceans")
        Expect.isTrue rustShown "Rustaceans row never appeared"

        do! clickNamed(window, "JoinedGuildRow_rust")

        let! deleted = seesVisible(window, "replying to [deleted]")
        Expect.isTrue deleted "the deleted reply context never rendered"

        do! onUiAsync(fun () -> window.Close())
      })

    testCaseAsync
      "a poll option guild mention renders its chip and opens the board"
      (async {
        let api = guildMentionPollApi()
        let! window = startShell(signedInStore(), api :> IHttp)

        let! logShown = showsText(window, "The Octocat")
        Expect.isTrue logShown "the log never rendered"

        let! chip =
          waitForAsync(
            5000,
            (fun () -> controlByName(window, "GuildMention")),
            (fun control ->
              control
              |> Option.map(fun button ->
                button :? Button
                && effectiveVisible button
                && hasText(button, "Rustaceans"))
              |> Option.defaultValue false)
          )

        Expect.isTrue chip "the poll option guild chip never rendered"

        do! clickNamed(window, "GuildMention")

        let! boardShown = seesVisible(window, "Bulletin board · Latest commits")
        Expect.isTrue boardShown "the guild board never opened"

        let boardAsked =
          api.Requests
          |> List.exists(fun req ->
            req.Method = "GET" && req.Target.StartsWith "/api/v1/guilds/rust")

        Expect.isTrue boardAsked "the board read never went out"

        do! onUiAsync(fun () -> window.Close())
      })

    testCaseAsync
      "a scheduled commit guild mention renders its chip and opens the board"
      (async {
        let api = guildMentionScheduledApi()
        let! window = startShell(signedInStore(), api :> IHttp)

        let! logShown = showsText(window, "The Octocat")
        Expect.isTrue logShown "the log never rendered"

        let! scheduleButton =
          waitForAsync(
            5000,
            (fun () -> controlByName(window, "ScheduleButton")),
            Option.isSome
          )

        Expect.isTrue scheduleButton "the schedule button never appeared"

        do! clickNamed(window, "ScheduleButton")

        let! queueLink =
          waitForAsync(
            5000,
            (fun () -> controlByName(window, "ScheduledCommitsLink")),
            (fun control ->
              control
              |> Option.map effectiveVisible
              |> Option.defaultValue false)
          )

        Expect.isTrue queueLink "the scheduled commits link never appeared"

        do! clickNamed(window, "ScheduledCommitsLink")

        let! chip =
          waitForAsync(
            5000,
            (fun () -> controlByName(window, "GuildMention")),
            (fun control ->
              control
              |> Option.map(fun button ->
                button :? Button
                && effectiveVisible button
                && hasText(button, "Rustaceans"))
              |> Option.defaultValue false)
          )

        Expect.isTrue chip "the scheduled commit guild chip never rendered"

        do! clickNamed(window, "GuildMention")

        let! boardShown = seesVisible(window, "Bulletin board · Latest commits")
        Expect.isTrue boardShown "the guild board never opened"

        let boardAsked =
          api.Requests
          |> List.exists(fun req ->
            req.Method = "GET" && req.Target.StartsWith "/api/v1/guilds/rust")

        Expect.isTrue boardAsked "the board read never went out"

        do! onUiAsync(fun () -> window.Close())
      })

    testCaseAsync
      "a guild mention with an icon_url renders an Image inside the chip"
      (async {
        let api = guildMentionIconApi()
        let! window = startShell(signedInStore(), api :> IHttp)

        let! logShown = showsText(window, "The Octocat")
        Expect.isTrue logShown "the log never rendered"

        let! iconRendered =
          waitForAsync(
            5000,
            (fun () -> controlByName(window, "GuildMention")),
            (fun control ->
              control
              |> Option.map(fun button ->
                button :? Button
                && effectiveVisible button
                && (button.GetVisualDescendants()
                    |> Seq.exists(fun visual ->
                      match visual with
                      | :? Image as image -> image.Source <> null
                      | _ -> false)))
              |> Option.defaultValue false)
          )

        Expect.isTrue
          iconRendered
          "the guild mention chip never rendered an Image control"

        do! onUiAsync(fun () -> window.Close())
      })
  ]
