module DevNull.Client.UI.Tests.GuildFormTests

// The guild create and edit forms over the fake api: the directory's
// create button opens the form with a live hashtag preview, the send
// answers published, waiting-for-review, or the server's own refusal,
// the moderator edits prefilled with the icon removal, and a
// non-moderator never sees the action.

open System
open Avalonia
open Avalonia.Controls
open Avalonia.Controls.Primitives
open Avalonia.Input
open Avalonia.VisualTree
open Expecto

open DevNull.Client.Core.Http
open DevNull.Client.UI.Tests.App
open DevNull.Client.UI.Tests.Fixtures
open DevNull.Client.UI.Tests.Harness

/// The Rust guild row whose display name derives to its handle, so the
/// edit form's own validation accepts the prefill.
let formGuildJson(name: string) : string =
  sprintf
    """{"handle":"rust","name":"%s","description":"Systems programming without the footguns.","emoji":"🦀","icon_url":"https://dev-null.sh/commit-images/icon-rust","member_count":412,"is_joined":false,"is_muted":false,"is_paused":false,"html_url":"https://dev-null.sh/guilds/rust"}"""
    name

/// The directory page the create flow opens the form from.
let directoryPageJson =
  sprintf
    """{"data":[%s],"links":{},"meta":{"current_page":1,"last_page":1,"total":1}}"""
    (formGuildJson "Rust")

/// One moderator board page for the rust guild.
let formBoardJson(name: string) : string =
  sprintf
    """{"data":[%s],"links":{"next":null},"meta":{"current_page":1,"per_page":30},"guild":%s,"pinned_commit":null,"can_moderate":true}"""
    commitJson
    (formGuildJson name)

/// The 204 the mark-read and membership writes answer with.
let noContent: HttpResponse = {
  Status = 204
  Headers = []
  Body = ""
}

/// The api of the form tests: the directory, the joined list, the rust
/// board whose guild name flips once the edit lands, the members page,
/// and the create and edit answers from the test's own cans.
let guildFormApi(create: HttpResponse, updated: HttpResponse) : FakeApi =
  let renamed = ResizeArray<bool>()

  FakeApi(fun request ->
    if request.Method = "POST" && request.Target = "/api/v1/guilds" then
      create
    elif request.Method = "PUT" && request.Target = "/api/v1/guilds/rust" then
      renamed.Add true
      updated
    elif request.Method = "GET" && request.Target = "/api/v1/me/guilds" then
      ok joinedGuildsJson
    elif
      request.Method = "GET"
      && request.Target.StartsWith "/api/v1/guilds/rust/members"
    then
      ok guildMembersPageJson
    elif
      request.Method = "PUT" && request.Target = "/api/v1/guilds/rust/read"
    then
      noContent
    elif
      request.Method = "GET" && request.Target.StartsWith "/api/v1/guilds/rust"
    then
      ok(
        if renamed.Count > 0 then
          formBoardJson "RUST"
        else
          formBoardJson "Rust"
      )
    elif
      request.Method = "GET" && request.Target.StartsWith "/api/v1/guilds?"
    then
      ok directoryPageJson
    elif request.Target.StartsWith "/api/v1/log/" then
      ok logPageJson
    else
      (match accountAnswer request with
       | ValueSome answer -> answer
       | ValueNone -> ok "{}"))

/// The text the named TextBlock carries, read on the UI thread.
let textNamed(window: Window, name: string) : string option =
  controlByName(window, name)
  |> Option.bind(function
    | :? TextBlock as block -> Option.ofObj block.Text
    | _ -> None)

/// Waits until the named text box holds exactly the text.
let showsNamedBoxText
  (window: Window, name: string, text: string)
  : Async<bool> =
  waitForAsync(
    8000,
    (fun () -> boxTextNamed(window, name)),
    (fun carried -> carried = Some text)
  )

/// Waits until the named TextBlock carries exactly the text.
let showsNamedText(window: Window, name: string, text: string) : Async<bool> =
  waitForAsync(
    8000,
    (fun () -> textNamed(window, name)),
    (fun carried -> carried = Some text)
  )

/// Picks the catalog's first emoji for the guild form.
let pickFirstEmoji(window: Window) : Async<unit> =
  pickFirstEmojiFrom(window, "GuildFormEmoji")

/// Opens the directory and the create form, types the fields, and
/// picks an emoji, so a submit test starts armed.
let armCreateForm(window: Window, api: FakeApi) : Async<unit> = async {
  do! clickWhenShown(window, "Guilds")

  let! navigated =
    waitForAsync(
      8000,
      (fun () -> api.Requests),
      (fun requests ->
        requests
        |> List.exists(fun req -> req.Target.StartsWith "/api/v1/guilds?"))
    )

  Expect.isTrue navigated "the directory read never went out"

  let! directoryShown =
    seesVisible(
      window,
      "Public groups, biggest first. Join to see their commits in Following."
    )

  Expect.isTrue directoryShown "the directory never rendered"

  do! clickNamed(window, "GuildCreate")

  let! dialogShown = seesVisible(window, "Create a guild")
  Expect.isTrue dialogShown "the create form never opened"

  do! typeInto(window, "GuildFormName", "Rust")

  let! preview = showsNamedText(window, "GuildFormHashtag", "#rust")
  Expect.isTrue preview "the live hashtag preview never showed #rust"

  do! typeInto(window, "GuildFormDescription", "Systems programming.")
  do! pickFirstEmoji window
}

let tests =
  testList "website guild form" [
    testCaseAsync
      "create navigates to the new guild's board on a published answer"
      (async {
        let created = ok(sprintf "{\"data\":%s}" (formGuildJson "Rust"))

        let api = guildFormApi(created, ok "{}")
        let! window = startShell(signedInStore(), api :> IHttp)

        do! armCreateForm(window, api)
        do! clickNamed(window, "GuildFormSubmit")

        let! posted =
          waitForAsync(
            8000,
            (fun () -> api.Requests),
            (fun requests ->
              requests
              |> List.exists(fun req ->
                req.Method = "POST" && req.Target = "/api/v1/guilds"))
          )

        Expect.isTrue posted "the create POST never went out"

        let! boardShown = seesVisible(window, "Bulletin board · Latest commits")
        Expect.isTrue boardShown "the new guild's board never opened"

        do! onUiAsync(fun () -> window.Close())
      })

    testCaseAsync
      "create with a waiting-for-review answer shows the notice"
      (async {
        let created =
          refused(
            202,
            "Your guild is waiting for review. It goes live once an admin approves it."
          )

        let api = guildFormApi(created, ok "{}")
        let! window = startShell(signedInStore(), api :> IHttp)

        do! armCreateForm(window, api)
        do! clickNamed(window, "GuildFormSubmit")

        let! notice =
          showsNamedText(
            window,
            "GuildsNotice",
            "Your guild is waiting for review. It goes live once an admin approves it."
          )

        Expect.isTrue notice "the review notice never showed"

        do! onUiAsync(fun () -> window.Close())
      })

    testCaseAsync
      "edit as moderator sends remove_icon and reloads the board with the new name"
      (async {
        let updated = ok(sprintf "{\"data\":%s}" (formGuildJson "RUST"))

        let api = guildFormApi(ok "{}", updated)
        let! window = startShell(signedInStore(), api :> IHttp)

        let! rustShown = seesVisible(window, "Rustaceans")
        Expect.isTrue rustShown "Rustaceans row never appeared"

        do! clickNamed(window, "JoinedGuildRow_rust")

        let! boardShown = seesVisible(window, "Bulletin board · Latest commits")
        Expect.isTrue boardShown "the board never rendered"

        do! clickNamed(window, "GuildEditButton")

        let! dialogShown = seesVisible(window, "Edit guild")
        Expect.isTrue dialogShown "the edit form never opened"

        let! prefilled = showsNamedBoxText(window, "GuildFormName", "Rust")
        Expect.isTrue prefilled "the edit form never prefilled the name"

        do! toggleNamed(window, "GuildFormRemoveIcon")

        let! toggled =
          waitForAsync(
            8000,
            (fun () -> checkedNamed(window, "GuildFormRemoveIcon")),
            ((=)(Some true))
          )

        Expect.isTrue toggled "the icon removal toggle never turned on"

        do! clickNamed(window, "GuildFormSubmit")

        let! putSeen =
          waitForAsync(
            8000,
            (fun () -> api.Requests),
            (fun requests ->
              requests
              |> List.exists(fun req ->
                req.Method = "PUT"
                && req.Target = "/api/v1/guilds/rust"
                && (match req.Body with
                    | Text body -> body.Contains "\"remove_icon\":true"
                    | _ -> false)))
          )

        Expect.isTrue putSeen "the edit PUT never carried remove_icon"

        let! renamedShown = seesVisible(window, "RUST")
        Expect.isTrue renamedShown "the board never reloaded with the new name"

        do! onUiAsync(fun () -> window.Close())
      })

    testCaseAsync
      "edit is absent for a non-moderator"
      (async {
        let api = joinedGuildsApi()
        let! window = startShell(signedInStore(), api :> IHttp)

        let! rustShown = seesVisible(window, "Rustaceans")
        Expect.isTrue rustShown "Rustaceans row never appeared"

        do! clickNamed(window, "JoinedGuildRow_rust")

        let! boardShown = seesVisible(window, "Bulletin board · Latest commits")
        Expect.isTrue boardShown "the board never rendered"

        let! editAppeared =
          waitForAsync(
            5000,
            (fun () -> controlByName(window, "GuildEditButton")),
            Option.isNone
          )

        Expect.isTrue
          editAppeared
          "the Edit guild action showed for a non-moderator"

        do! onUiAsync(fun () -> window.Close())
      })

    testCaseAsync
      "a refusal shows the server's own message inline"
      (async {
        let created =
          refused(
            422,
            "A guild already uses this hashtag. Choose a different display name."
          )

        let api = guildFormApi(created, ok "{}")
        let! window = startShell(signedInStore(), api :> IHttp)

        do! armCreateForm(window, api)
        do! clickNamed(window, "GuildFormSubmit")

        let! shown =
          showsNamedText(
            window,
            "GuildFormFailure",
            "A guild already uses this hashtag. Choose a different display name."
          )

        Expect.isTrue shown "the server's message never showed inline"

        do! onUiAsync(fun () -> window.Close())
      })
  ]
