module DevNull.Client.UI.Tests.GuildMembershipTests

// The guild board's membership surface over the fake api: Join clears
// Mute, Leave reveals Mute again, Report submits the details and hides
// for a moderator, Members lists the moderator first with Load more,
// and Pin/Unpin land only on top-level commits.

open System
open Avalonia
open Avalonia.Controls
open Avalonia.VisualTree
open Expecto

open DevNull.Client.Core.Http
open DevNull.Client.UI.Tests.App
open DevNull.Client.UI.Tests.Fixtures
open DevNull.Client.UI.Tests.Harness

let private textBoxValue(window: Window, name: string) : string option =
  controlByName(window, name)
  |> Option.bind(function
    | :? TextBox as box -> Option.ofObj box.Text
    | _ -> None)

let tests =
  testList "website guild membership" [
    testCaseAsync
      "join clears mute and leave reveals the mute toggle"
      (async {
        let api = guildMembershipApi()
        let! window = startShell(signedInStore(), api :> IHttp)

        let! rustShown = seesVisible(window, "Rustaceans")
        Expect.isTrue rustShown "Rustaceans row never appeared"

        do! clickNamed(window, "JoinedGuildRow_rust")

        // The moderated board opens joined and muted.
        let! pinnedShown = seesVisible(window, "Pinned to board")
        Expect.isTrue pinnedShown "the pinned marker never appeared"

        let! leaveShown = seesVisible(window, "Leave")
        Expect.isTrue leaveShown "the Leave button never appeared"

        // Leave keeps the mute, so the Unmute toggle reveals itself.
        do! clickNamed(window, "GuildJoinButton")

        let! leaveSent =
          waitForAsync(
            5000,
            (fun () -> api.Requests),
            (fun requests ->
              requests
              |> List.exists(fun req ->
                req.Method = "DELETE"
                && req.Target = "/api/v1/guilds/rust/membership"))
          )

        Expect.isTrue leaveSent "DELETE membership was never sent"

        let! joinShown =
          waitForAsync(
            8000,
            (fun () -> controlByName(window, "GuildJoinButton")),
            (fun control ->
              control
              |> Option.map(fun button ->
                button :? Button
                && effectiveVisible button
                && hasText(button, "Join"))
              |> Option.defaultValue false)
          )

        Expect.isTrue joinShown "the header never flipped to Join"

        let! unmuteShown =
          waitForAsync(
            5000,
            (fun () -> controlByName(window, "GuildMuteButton")),
            (fun control ->
              control
              |> Option.map(fun button ->
                button :? Button && effectiveVisible button)
              |> Option.defaultValue false)
          )

        Expect.isTrue unmuteShown "the Mute toggle never revealed after Leave"

        // Join clears the mute: the toggle hides again.
        do! clickNamed(window, "GuildJoinButton")

        let! joinSent =
          waitForAsync(
            5000,
            (fun () -> api.Requests),
            (fun requests ->
              requests
              |> List.exists(fun req ->
                req.Method = "POST"
                && req.Target = "/api/v1/guilds/rust/membership"))
          )

        Expect.isTrue joinSent "POST membership was never sent"

        let! leaveBack =
          waitForAsync(
            8000,
            (fun () -> controlByName(window, "GuildJoinButton")),
            (fun control ->
              control
              |> Option.map(fun button ->
                button :? Button && hasText(button, "Leave"))
              |> Option.defaultValue false)
          )

        Expect.isTrue leaveBack "the header never flipped back to Leave"

        let! muteHidden =
          waitForAsync(
            5000,
            (fun () -> controlByName(window, "GuildMuteButton")),
            (fun control ->
              control
              |> Option.map(fun button -> not(effectiveVisible button))
              |> Option.defaultValue true)
          )

        Expect.isTrue muteHidden "the Mute toggle stayed visible after Join"

        do! onUiAsync(fun () -> window.Close())
      })

    testCaseAsync
      "report dialog submits details and hides for a moderator"
      (async {
        let api = guildMembershipApi()
        let! window = startShell(signedInStore(), api :> IHttp)

        let! rustShown = seesVisible(window, "Rustaceans")
        Expect.isTrue rustShown "Rustaceans row never appeared"

        do! clickNamed(window, "JoinedGuildRow_rust")

        // The moderated board: no Report button anywhere.
        let! reportAppeared =
          waitForAsync(
            5000,
            (fun () -> controlByName(window, "GuildReportButton")),
            Option.isNone
          )

        Expect.isTrue reportAppeared "the Report button showed for a moderator"

        do! onUiAsync(fun () -> window.Close())
      })

    testCaseAsync
      "report dialog opens for a non-moderator and submits trimmed details"
      (async {
        // The plain joined board: can_moderate false, joined, not muted.
        let api = joinedGuildsApi()
        let! window = startShell(signedInStore(), api :> IHttp)

        let! rustShown = seesVisible(window, "Rustaceans")
        Expect.isTrue rustShown "Rustaceans row never appeared"

        do! clickNamed(window, "JoinedGuildRow_rust")

        let! boardShown = seesVisible(window, "Bulletin board · Latest commits")
        Expect.isTrue boardShown "the board never rendered"

        do! clickNamed(window, "GuildReportButton")

        let! dialogShown = seesVisible(window, "Report #rust")
        Expect.isTrue dialogShown "the report dialog never opened"

        do!
          onUiAsync(fun () ->
            controlByName(window, "GuildReportDetails")
            |> Option.iter(function
              | :? TextBox as box -> box.Text <- "  Spam posts every day.  "
              | _ -> ()))

        do! clickNamed(window, "GuildReportSubmit")

        let! requestSeen =
          waitForAsync(
            5000,
            (fun () -> api.Requests),
            (fun requests ->
              requests
              |> List.exists(fun req ->
                req.Method = "POST"
                && req.Target = "/api/v1/guilds/rust/reports"
                && (match req.Body with
                    | Text body ->
                      body = """{"details":"Spam posts every day."}"""
                    | _ -> false)))
          )

        Expect.isTrue
          requestSeen
          "the report POST never carried the trimmed details"

        let! submitted =
          seesVisible(
            window,
            "Report submitted. Moderators will review this guild."
          )

        Expect.isTrue submitted "the confirmation never showed"

        do! clickNamed(window, "GuildReportDone")

        let! closed =
          waitForAsync(
            5000,
            (fun () -> controlByName(window, "GuildReportDialogCard")),
            (fun control ->
              control
              |> Option.map(fun card -> not(effectiveVisible card))
              |> Option.defaultValue true)
          )

        Expect.isTrue closed "the report dialog never closed"

        do! onUiAsync(fun () -> window.Close())
      })

    testCaseAsync
      "members dialog lists the moderator first and pages with Load more"
      (async {
        let api = guildMembershipApi()
        let! window = startShell(signedInStore(), api :> IHttp)

        let! rustShown = seesVisible(window, "Rustaceans")
        Expect.isTrue rustShown "Rustaceans row never appeared"

        do! clickNamed(window, "JoinedGuildRow_rust")

        let! boardShown = seesVisible(window, "Bulletin board · Latest commits")
        Expect.isTrue boardShown "the board never rendered"

        do! clickNamed(window, "GuildMembersButton")

        let! dialogShown = seesVisible(window, "Members")
        Expect.isTrue dialogShown "the members dialog never opened"

        let! moderatorFirst =
          waitForAsync(
            8000,
            (fun () -> window),
            (fun root ->
              hasText(root, "(moderator)")
              && hasText(root, "Kai")
              && hasText(root, "412 members"))
          )

        Expect.isTrue moderatorFirst "the moderator row never rendered"

        let! moderatorOnTop =
          probeUiAsync(fun () ->
            let topOf(control: Control) =
              control.TranslatePoint(Point(0.0, 0.0), window)
              |> Option.ofNullable
              |> Option.map _.Y

            let named(name: string) =
              controlByName(window, name) |> Option.bind topOf

            named "MemberModerator_kai-kou", named "MemberFollow_ada")

        match moderatorOnTop with
        | Some moderatorY, Some adaY ->
          Expect.isLessThan moderatorY adaY "the moderator row is not first"
        | _ -> failtest "the moderator and member rows never laid out"

        // Load more walks to the second page.
        do! clickNamed(window, "GuildMembersLoadMore")

        let! graceShown = seesVisible(window, "Grace")
        Expect.isTrue graceShown "the second page never arrived"

        let! moreGone =
          waitForAsync(
            5000,
            (fun () -> controlByName(window, "GuildMembersLoadMore")),
            (fun control ->
              control
              |> Option.map(fun button -> not(effectiveVisible button))
              |> Option.defaultValue false)
          )

        Expect.isTrue moreGone "Load more stayed after the last page"

        do! clickNamed(window, "GuildMembersClose")
        do! onUiAsync(fun () -> window.Close())
      })

    testCaseAsync
      "moderator pin moves a top-level commit to the pinned slot and unpin removes it"
      (async {
        let api = guildMembershipApi()
        let! window = startShell(signedInStore(), api :> IHttp)

        let! rustShown = seesVisible(window, "Rustaceans")
        Expect.isTrue rustShown "Rustaceans row never appeared"

        do! clickNamed(window, "JoinedGuildRow_rust")

        // The canned board opens with one pinned commit leading.
        let! pinnedMarker = seesVisible(window, "Pinned to board")
        Expect.isTrue pinnedMarker "the pinned marker never rendered"

        let! pinnedPin = seesVisible(window, "Unpin from board")
        Expect.isTrue pinnedPin "the pinned row never carried its Unpin action"

        let! plainPin = seesVisible(window, "Pin to board")
        Expect.isTrue plainPin "the plain rows never carried Pin actions"

        // Pin the newest plain commit: the pinned marker moves to it.
        do! clickNamed(window, "BoardPin_018f4c1e-8002-7c3a-9b2d-5e6f7a8b9c0d")

        let! pinSent =
          waitForAsync(
            5000,
            (fun () -> api.Requests),
            (fun requests ->
              requests
              |> List.exists(fun req ->
                req.Method = "PUT"
                && req.Target =
                  "/api/v1/guilds/rust/commits/018f4c1e-8002-7c3a-9b2d-5e6f7a8b9c0d/pin"))
          )

        Expect.isTrue pinSent "the pin PUT never went out"

        let! swapped =
          waitForAsync(
            8000,
            (fun () -> window),
            (fun root ->
              hasText(root, "Clippy pedantic caught a subtle bug.")
              && hasText(root, "Pinned to board"))
          )

        Expect.isTrue swapped "the board never showed the new pinned commit"

        // Unpin it again: the board carries no pinned marker.
        do! clickNamed(window, "BoardPin_018f4c1e-8002-7c3a-9b2d-5e6f7a8b9c0d")

        let! unpinSent =
          waitForAsync(
            5000,
            (fun () -> api.Requests),
            (fun requests ->
              requests
              |> List.exists(fun req ->
                req.Method = "DELETE"
                && req.Target =
                  "/api/v1/guilds/rust/commits/018f4c1e-8002-7c3a-9b2d-5e6f7a8b9c0d/pin"))
          )

        Expect.isTrue unpinSent "the unpin DELETE never went out"

        let! markerGone =
          waitForAsync(
            8000,
            (fun () -> window),
            (fun root -> not(visibleText(root, "Pinned to board")))
          )

        Expect.isTrue markerGone "the pinned marker stayed after unpin"

        do! onUiAsync(fun () -> window.Close())
      })
  ]
