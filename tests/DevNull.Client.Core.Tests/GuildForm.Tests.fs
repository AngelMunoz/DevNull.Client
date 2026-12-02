module Tests.GuildForm

// The guild form domain over its parse leaves, and the create and
// edit leaves of the signed API: the hashtag derivation, the length
// and catalog bounds, the icon rules, the multipart shape under the
// images namespace, and the three answers the wire gives.

open System
open Expecto
open DevNull.Client.Core.Api
open DevNull.Client.Core.ApiTypes
open DevNull.Client.Core.Capabilities
open DevNull.Client.Core.Commit
open DevNull.Client.Core.GuildForm
open DevNull.Client.Core.Http
open DevNull.Client.Core.Types
open Tests.TestSupport

let pngBytes: byte array =
  Convert.FromBase64String
    "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAAC0lEQVR42mNkYAAAAAYAAjCB0C8AAAAASUVORK5CYII="

let stagedImage(name: string) : ImageAttachment = {
  FileName = name
  Bytes = pngBytes
}

let created =
  match
    parseNewGuild<TestError> {
      Name = "Rust"
      Description = "Systems programming."
      Emoji = "🦀"
      Icon = []
      Claimed = None
    }
  with
  | Ok form -> form
  | Error error -> failtestf "unexpected %A" error

let edited =
  match
    parseEditGuild<TestError> {
      Name = "Rust"
      Description = "Systems programming."
      Emoji = "🦀"
      Icon = []
      RemoveIcon = true
      Handle = "rust"
    }
  with
  | Ok form -> form
  | Error error -> failtestf "unexpected %A" error

/// One env whose signer records the namespace every signature asked
/// for, so a test can assert which one a request signed under.
let recordingEnv
  (http: IHttp, namespaces: ResizeArray<string>)
  : ICommitRequirements =
  let signer =
    signerWith(fun signed ->
      namespaces.Add signed.Namespace
      Ok "c2lnbmF0dXJl")

  createEnv {
    Clock = FixedClock 1760000000L
    NonceSource = FixedNonceSource "00112233445566778899aabbccddeeff"
    Signer = signer
    Http = http
  }

let guildJson =
  """{"handle":"rust","name":"Rust","description":"Systems programming.","emoji":"🦀","icon_url":null,"member_count":1,"is_joined":false,"is_muted":false,"is_paused":false,"html_url":"https://dev-null.sh/g/rust"}"""

let domainTests =
  testList "GuildForm.parse" [
    testCase
      "the hashtag strips everything but letters, digits, and underscores"
      (fun () ->
        Expect.equal (GuildNames.hashtagOf "C# / .NET") "cnet" "stripped")

    testCase "the hashtag keeps accents" (fun () ->
      Expect.equal (GuildNames.hashtagOf "Café René") "caférené" "accents")

    testCase "the hashtag keeps underscores and digits" (fun () ->
      Expect.equal (GuildNames.hashtagOf "C_64 Room") "c_64room" "kept")

    testCase
      "a hashtag starting with a digit refuses the handle rule"
      (fun () ->
        match GuildHandles.parse<TestError> "2fast" with
        | Error(GuildHandleInvalid raw) ->
          Expect.equal "2fast" raw "the raw travels"
        | other -> failtestf "expected GuildHandleInvalid: %A" other)

    testCase "an uppercase handle refuses the handle rule" (fun () ->
      match GuildHandles.parse<TestError> "Rust" with
      | Error(GuildHandleInvalid raw) ->
        Expect.equal "Rust" raw "the raw travels"
      | other -> failtestf "expected GuildHandleInvalid: %A" other)

    testCase
      "a handle with a trailing newline refuses the handle rule"
      (fun () ->
        match GuildHandles.parse<TestError> "rust\n" with
        | Error(GuildHandleInvalid raw) ->
          Expect.equal "rust\n" raw "the raw travels"
        | other -> failtestf "expected GuildHandleInvalid: %A" other)

    testCase "a name of exactly 60 code points parses" (fun () ->
      let name = String.replicate 60 "a"

      match GuildNames.parse<TestError> name with
      | Ok parsed -> Expect.equal name (GuildNames.value parsed) "the text"
      | Error error -> failtestf "unexpected %A" error)

    testCase "a name one over the cap refuses" (fun () ->
      let name = String.replicate 61 "a"

      match GuildNames.parse<TestError> name with
      | Error(GuildNameTooLong length) -> Expect.equal 61 length "the length"
      | other -> failtestf "expected GuildNameTooLong: %A" other)

    testCase "a description of exactly 500 code points parses" (fun () ->
      let text = String.replicate 500 "a"

      match GuildDescriptions.parse<TestError> text with
      | Ok parsed ->
        Expect.equal text (GuildDescriptions.value parsed) "the text"
      | Error error -> failtestf "unexpected %A" error)

    testCase "a description one over the cap refuses" (fun () ->
      let text = String.replicate 501 "a"

      match GuildDescriptions.parse<TestError> text with
      | Error(GuildDescriptionTooLong length) ->
        Expect.equal 501 length "the length"
      | other -> failtestf "expected GuildDescriptionTooLong: %A" other)

    testCase "a catalog emoji parses and a stranger refuses" (fun () ->
      match GuildEmojis.parse<TestError> "🦀" with
      | Ok emoji -> Expect.equal "🦀" (GuildEmojis.value emoji) "the emoji"
      | Error error -> failtestf "unexpected %A" error

      match GuildEmojis.parse<TestError> "λ" with
      | Error(GuildEmojiUnknown raw) -> Expect.equal "λ" raw "the raw travels"
      | other -> failtestf "expected GuildEmojiUnknown: %A" other)

    testCase "two staged icons refuse" (fun () ->
      match
        GuildIcons.parse<TestError> [
          stagedImage "a.png"
          stagedImage "b.png"
        ]
      with
      | Error(TooManyGuildIcons count) -> Expect.equal 2 count "the count"
      | other -> failtestf "expected TooManyGuildIcons: %A" other)

    testCase "an icon over the byte cap refuses" (fun () ->
      let large: ImageAttachment = {
        FileName = "big.png"
        Bytes = Array.append pngBytes (Array.zeroCreate(GuildIcons.MaxBytes))
      }

      match GuildIcons.parse<TestError> [ large ] with
      | Error(GuildIconTooLarge(fileName, size)) ->
        Expect.equal "big.png" fileName "the file"
        Expect.isGreaterThan size (2048 * 1024) "over the cap"
      | other -> failtestf "expected GuildIconTooLarge: %A" other)

    testCase "a gif refuses" (fun () ->
      let gif: ImageAttachment = {
        FileName = "cat.gif"
        Bytes = "GIF89a"B
      }

      match GuildIcons.parse<TestError> [ gif ] with
      | Error(GuildIconUnsupported fileName) ->
        Expect.equal "cat.gif" fileName "the file"
      | other -> failtestf "expected GuildIconUnsupported: %A" other)

    testCase "a png wider than 6000 pixels refuses" (fun () ->
      let wide = Array.copy pngBytes
      wide[16] <- 0x00uy
      wide[17] <- 0x00uy
      wide[18] <- 0x17uy
      wide[19] <- 0x71uy

      let icon: ImageAttachment = { FileName = "wide.png"; Bytes = wide }

      match GuildIcons.parse<TestError> [ icon ] with
      | Error(GuildIconDimensionsTooLarge(fileName, width, height)) ->
        Expect.equal "wide.png" fileName "the file"
        Expect.equal 6001 width "width"
        Expect.equal 1 height "height"
      | other -> failtestf "expected GuildIconDimensionsTooLarge: %A" other)

    testCase "one png parses to an icon with its hash" (fun () ->
      match GuildIcons.parse<TestError> [ stagedImage "icon.png" ] with
      | Ok(Some icon) ->
        Expect.equal "icon.png" icon.FileName "the file"
        Expect.equal "image/png" icon.ContentType "the content type"
        Expect.equal 64 icon.Hash.Length "a sha-256 hex"
      | other -> failtestf "expected one icon: %A" other)

    testCase "a create form parses whole with no handle" (fun () ->
      Expect.isNone created.Handle "the server derives the handle"
      Expect.equal "rust" (GuildNames.hashtag created.Name) "the hashtag")

    testCase "a claim form carries its handle" (fun () ->
      match
        parseNewGuild<TestError> {
          Name = "RUST"
          Description = "Systems programming."
          Emoji = "🦀"
          Icon = []
          Claimed = Some "rust"
        }
      with
      | Ok form ->
        match form.Handle with
        | Some handle ->
          Expect.equal "rust" (GuildHandles.value handle) "claimed"
        | None -> failtest "expected the claimed handle"
      | Error error -> failtestf "unexpected %A" error)

    testCase "a claim whose name derives elsewhere refuses" (fun () ->
      match
        parseNewGuild<TestError> {
          Name = "Go"
          Description = "Systems programming."
          Emoji = "🦀"
          Icon = []
          Claimed = Some "rust"
        }
      with
      | Error(GuildNameHandleMismatch hashtag) ->
        Expect.equal "go" hashtag "the derived hashtag"
      | other -> failtestf "expected GuildNameHandleMismatch: %A" other)

    testCase
      "a create name whose hashtag starts with a digit refuses"
      (fun () ->
        match
          parseNewGuild<TestError> {
            Name = "2 Fast 2 Furious"
            Description = "Systems programming."
            Emoji = "🦀"
            Icon = []
            Claimed = None
          }
        with
        | Error(GuildHandleInvalid _) -> ()
        | other -> failtestf "expected GuildHandleInvalid: %A" other)


    testCase
      "an edit form carries the removal flag against its handle"
      (fun () ->
        Expect.equal true edited.RemoveIcon "the removal flag"
        Expect.equal "rust" (GuildNames.hashtag edited.Name) "the hashtag")

    testCase "an edit whose name derives to another handle refuses" (fun () ->
      match
        parseEditGuild<TestError> {
          Name = "Rustaceans"
          Description = "Systems programming."
          Emoji = "🦀"
          Icon = []
          RemoveIcon = false
          Handle = "rust"
        }
      with
      | Error(GuildNameHandleMismatch _) -> ()
      | other -> failtestf "expected GuildNameHandleMismatch: %A" other)
  ]

let apiTests =
  testList "Api.guilds create and edit" [
    testAsync "a plain create signs the JSON body under the api namespace" {
      let http = CapturingHttp(ok(sprintf "{\"data\":%s}" guildJson))
      let namespaces = ResizeArray<string>()

      let! (result: Result<GuildOutcome, TestError>) =
        Guilds.create(
          recordingEnv(http, namespaces),
          {
            KeyFile = "key-file"
            Guild = created
          }
        )

      match result with
      | Ok(Published guild) ->
        Expect.equal "rust" guild.Handle "the published handle"

        let sent = http.Requests |> List.exactlyOne
        Expect.equal "POST" sent.Method "method"
        Expect.equal "/api/v1/guilds" sent.Target "target"

        Expect.equal
          "{\"name\":\"Rust\",\"description\":\"Systems programming.\",\"emoji\":\"\\uD83E\\uDD80\"}"
          (bodyText sent)
          "body"

        Expect.equal [ "devnull-api" ] (namespaces |> Seq.toList) "namespace"
      | other -> failtestf "expected a published guild: %A" other
    }

    testAsync "a create with an icon rides the images-namespace multipart" {
      let http = CapturingHttp(ok(sprintf "{\"data\":%s}" guildJson))

      let withIcon =
        match
          parseNewGuild<TestError> {
            Name = "Rust"
            Description = "Systems programming."
            Emoji = "🦀"
            Icon = [ stagedImage "icon.png" ]
            Claimed = None
          }
        with
        | Ok form -> form
        | Error error -> failtestf "unexpected %A" error

      let namespaces = ResizeArray<string>()

      let! (result: Result<GuildOutcome, TestError>) =
        Guilds.create(
          recordingEnv(http, namespaces),
          {
            KeyFile = "key-file"
            Guild = withIcon
          }
        )

      match result with
      | Ok(Published guild) ->
        Expect.equal "rust" guild.Handle "the published handle"

        let sent = http.Requests |> List.exactlyOne
        Expect.equal "POST" sent.Method "method"
        Expect.equal "/api/v1/guilds" sent.Target "target"

        let form = multipartForm sent

        let payload =
          form.Files |> List.tryFind(fun file -> file.Name = "payload")

        match payload with
        | Some part ->
          Expect.equal "guild.json" part.FileName "the payload name"

          Expect.equal
            "{\"name\":\"Rust\",\"description\":\"Systems programming.\",\"emoji\":\"\\uD83E\\uDD80\"}"
            (System.Text.Encoding.UTF8.GetString part.Content)
            "the payload holds the JSON"
        | None -> failtest "the payload part never rode along"

        Expect.isSome
          (form.Files |> List.tryFind(fun file -> file.Name = "images[]"))
          "the images[] part never rode along"

        Expect.equal
          [ "devnull-api-images" ]
          (namespaces |> Seq.toList)
          "namespace"
      | other -> failtestf "expected a published guild: %A" other
    }

    testAsync "an edit carries remove_icon on the guild path" {
      let http = CapturingHttp(ok(sprintf "{\"data\":%s}" guildJson))

      let! (result: Result<GuildOutcome, TestError>) =
        Guilds.update(
          recordingEnv(http, ResizeArray()),
          {
            KeyFile = "key-file"
            Handle = "rust"
            Guild = edited
          }
        )

      match result with
      | Ok(Published guild) ->
        Expect.equal "rust" guild.Handle "the published handle"

        let sent = http.Requests |> List.exactlyOne
        Expect.equal "PUT" sent.Method "method"
        Expect.equal "/api/v1/guilds/rust" sent.Target "target"

        Expect.equal
          "{\"name\":\"Rust\",\"description\":\"Systems programming.\",\"emoji\":\"\\uD83E\\uDD80\",\"remove_icon\":true}"
          (bodyText sent)
          "body"
      | other -> failtestf "expected a published guild: %A" other
    }

    testAsync "a create answer of 202 carries the review message" {
      let http =
        CapturingHttp(
          refused
            202
            """{"message":"Your guild is waiting for review. It goes live once an admin approves it."}"""
        )

      let! (result: Result<GuildOutcome, TestError>) =
        Guilds.create(
          recordingEnv(http, ResizeArray()),
          {
            KeyFile = "key-file"
            Guild = created
          }
        )

      match result with
      | Ok(PendingReview message) ->
        Expect.equal
          "Your guild is waiting for review. It goes live once an admin approves it."
          message
          "message"
      | other -> failtestf "expected a pending review: %A" other
    }

    testAsync "an edit answer of 202 carries the review message" {
      let http =
        CapturingHttp(
          refused
            202
            """{"message":"Your changes are waiting for review. They go live once an admin approves them."}"""
        )

      let! (result: Result<GuildOutcome, TestError>) =
        Guilds.update(
          recordingEnv(http, ResizeArray()),
          {
            KeyFile = "key-file"
            Handle = "rust"
            Guild = edited
          }
        )

      match result with
      | Ok(PendingReview message) ->
        Expect.equal
          "Your changes are waiting for review. They go live once an admin approves them."
          message
          "message"
      | other -> failtestf "expected a pending review: %A" other
    }

    testAsync "a refusal surfaces the server's own message" {
      let http =
        CapturingHttp(
          refused
            422
            """{"message":"A guild already uses this hashtag. Choose a different display name.","errors":{"name":["A guild already uses this hashtag. Choose a different display name."]}}"""
        )

      let! (result: Result<GuildOutcome, TestError>) =
        Guilds.create(
          recordingEnv(http, ResizeArray()),
          {
            KeyFile = "key-file"
            Guild = created
          }
        )

      match result with
      | Error(Refused(422, None, message)) ->
        Expect.equal
          "A guild already uses this hashtag. Choose a different display name."
          message
          "message"
      | other -> failtestf "expected a refusal: %A" other
    }
  ]

let tests = [ domainTests; apiTests ]
