module DevNull.Client.Core.Api

open System
open System.Globalization
open System.Text
open System.Text.Json.Nodes
open FSharp.UMX
open JDeck
open DevNull.Client.Core.ApiTypes
open DevNull.Client.Core.Capabilities
open DevNull.Client.Core.Completion
open DevNull.Client.Core.GuildForm
open DevNull.Client.Core.Http
open DevNull.Client.Core.Pkce
open DevNull.Client.Core.Types
open FsToolkit.ErrorHandling
open IcedTasks

/// One staged image as the CLI composite defines it: a name and raw bytes.
type ImageAttachment = DevNull.Client.Core.Commit.ImageAttachment

/// One parsed image: its bytes, its content type, and its SHA-256.
type PostableImage = DevNull.Client.Core.Commit.Image

/// One staged voice note: its bytes, its content type, and its SHA-256.
type VoiceAttachment = DevNull.Client.Core.Commit.Voice

/// One voice note's loudness bars: 48 values between 0 and 100.
type Waveform = DevNull.Client.Core.Commit.Waveform

[<Literal>]
let NamespaceName = "devnull-api"

[<Literal>]
let ImagesNamespaceName = "devnull-api-images"

/// The device's language as RFC 4647 carries it: the app's UI culture.
/// The server translates commits into this language when the person
/// follows the device. Read per request: the culture can change while
/// the app runs.
let acceptLanguage() =
  let name = CultureInfo.CurrentUICulture.Name

  if String.IsNullOrWhiteSpace name then "en" else name

module Signing =

  type Request = {
    KeyFile: string
    Method: string
    Target: string
    Body: string
    Headers: (string * string) list
  }

  type ImageRequest = {
    KeyFile: string
    Method: string
    Target: string
    Body: string
    Images: PostableImage list
  }

  type FilesRequest = {
    KeyFile: string
    Method: string
    Target: string
    Body: string
    PayloadName: string
    Files: (string * PostableImage) list
  }

  type Deps<'Env
    when 'Env :> IProvideClock
    and 'Env :> IProvideNonceSource
    and 'Env :> IProvideSigner> = 'Env

  let signedRequest<'env, 'e
    when Deps<'env> and NonceError<'e> and SigningError<'e>>
    (env: 'env, request: Request)
    : Async<Result<HttpRequest, 'e>> = asyncResult {
    let timestamp = Clock.unixNow env
    let! nonce = Nonces.parse(NonceSource.newHex env)
    let method = request.Method.Trim().ToUpperInvariant()

    let message =
      String.concat "\n" [
        string timestamp
        Nonces.value nonce
        method
        request.Target
        request.Body
      ]

    let! signature = asyncEx {
      let! outcome =
        env.Signer.Sign {
          KeyFile = request.KeyFile
          Namespace = NamespaceName
          Payload = message
        }

      return
        outcome
        |> Result.mapError(fun failure -> 'e.SigningFailed failure.Message)
    }

    return {
      Method = method
      Target = request.Target
      Headers =
        [
          "User-Agent", userAgent
          "Accept-Language", acceptLanguage()
          "X-Devnull-Timestamp", string timestamp
          "X-Devnull-Nonce", Nonces.value nonce
          "X-SSH-Signature", signature
          "Content-Type", "application/json"
        ]
        @ request.Headers
      Body = if request.Body = "" then Empty else Text request.Body
    }
  }

  let signUnder<'env, 'e when 'env :> IProvideSigner and SigningError<'e>>
    (env: 'env, namespaceName: string, keyFile: string, message: string)
    : Async<Result<string, 'e>> = asyncEx {
    let! outcome =
      env.Signer.Sign {
        KeyFile = keyFile
        Namespace = namespaceName
        Payload = message
      }

    return
      outcome
      |> Result.mapError(fun failure -> 'e.SigningFailed failure.Message)
  }

  /// Signs one v1 request with named files: the JSON body rides a
  /// payload part, each file rides under its own part name, and the
  /// signed message carries the comma-separated file hashes on one
  /// line before the body, under the images namespace.
  let signedFilesRequest<'env, 'e
    when Deps<'env> and NonceError<'e> and SigningError<'e>>
    (env: 'env, request: FilesRequest)
    : Async<Result<HttpRequest, 'e>> = asyncResult {
    let timestamp = Clock.unixNow env
    let! nonce = Nonces.parse(NonceSource.newHex env)
    let method = request.Method.Trim().ToUpperInvariant()

    let hashes =
      request.Files |> List.map(fun (_, file) -> file.Hash) |> String.concat ","

    let message =
      String.concat "\n" [
        string timestamp
        Nonces.value nonce
        method
        request.Target
        hashes
        request.Body
      ]

    let! signature =
      signUnder(env, ImagesNamespaceName, request.KeyFile, message)

    let payload = {
      Name = "payload"
      FileName = request.PayloadName
      ContentType = "application/json"
      Content = Encoding.UTF8.GetBytes request.Body
    }

    let files =
      request.Files
      |> List.map(fun (name, file) -> {
        Name = name
        FileName = file.FileName
        ContentType = file.ContentType
        Content = file.Bytes
      })

    return {
      Method = method
      Target = request.Target
      Headers = [
        "User-Agent", userAgent
        "X-Devnull-Timestamp", string timestamp
        "X-Devnull-Nonce", Nonces.value nonce
        "X-SSH-Signature", signature
      ]
      Body =
        Multipart {
          Fields = []
          Files = payload :: files
        }
    }
  }

  /// Signs one v1 request with images: the JSON body rides a payload
  /// part, the images ride `images[]` files beside it, and the signed
  /// message carries the comma-separated image hashes on one line
  /// before the body, under the images namespace.
  let signedImageRequest<'env, 'e
    when Deps<'env> and NonceError<'e> and SigningError<'e>>
    (env: 'env, request: ImageRequest)
    : Async<Result<HttpRequest, 'e>> =
    signedFilesRequest(
      env,
      {
        KeyFile = request.KeyFile
        Method = request.Method
        Target = request.Target
        Body = request.Body
        PayloadName = "commit.json"
        Files = request.Images |> List.map(fun image -> "images[]", image)
      }
    )

module Internal =

  type SignedCall<'value> = {
    KeyFile: string
    Method: string
    Target: string
    Body: string
    Headers: (string * string) list
    Decode: string -> Result<'value, DecodeFailure>
  }

  type ImageCall<'value> = {
    KeyFile: string
    Method: string
    Target: string
    Body: string
    Images: PostableImage list
    Decode: string -> Result<'value, DecodeFailure>
  }

  type FileCall<'value> = {
    KeyFile: string
    Method: string
    Target: string
    Body: string
    PayloadName: string
    Files: (string * PostableImage) list
    Decode: string -> Result<'value, DecodeFailure>
  }

  type SendSignedDeps<'Env
    when 'Env :> IProvideClock
    and 'Env :> IProvideNonceSource
    and 'Env :> IProvideSigner
    and 'Env :> IProvideHttp> = 'Env

  /// Sends one signed request and decodes its answer, reading the
  /// refusal envelope off every non-success status.
  let deliver<'env, 'e, 'value
    when 'env :> IProvideHttp
    and TransportError<'e>
    and Rejected<'e>
    and DecodeError<'e>>
    (
      env: 'env,
      signed: HttpRequest,
      decode: string -> Result<'value, DecodeFailure>
    ) : Async<Result<'value, 'e>> = asyncEx {
    match! env.Http.Send signed with
    | Error failure -> return Error('e.TransportFailed failure.Message)
    | Ok response when isSuccess response.Status ->
      return
        decode response.Body
        |> Result.mapError(fun failure -> 'e.DecodeFailed failure)
    | Ok response ->
      let fallback: Failure = {
        Message = response.Body.Trim()
        Code = None
      }

      let failure =
        ApiTypes.Failure.decode response.Body |> Result.defaultValue fallback

      return Error('e.Refused(response.Status, failure.Code, failure.Message))
  }

  let sendSigned<'env, 'e, 'value
    when SendSignedDeps<'env>
    and NonceError<'e>
    and SigningError<'e>
    and TransportError<'e>
    and Rejected<'e>
    and DecodeError<'e>>
    (env: 'env, call: SignedCall<'value>)
    : Async<Result<'value, 'e>> = asyncEx {
    match!
      Signing.signedRequest(
        env,
        {
          KeyFile = call.KeyFile
          Method = call.Method
          Target = call.Target
          Body = call.Body
          Headers = call.Headers
        }
      )
    with
    | Error error -> return Error error
    | Ok signed -> return! deliver(env, signed, call.Decode)
  }

  let sendSignedFiles<'env, 'e, 'value
    when SendSignedDeps<'env>
    and NonceError<'e>
    and SigningError<'e>
    and TransportError<'e>
    and Rejected<'e>
    and DecodeError<'e>>
    (env: 'env, call: FileCall<'value>)
    : Async<Result<'value, 'e>> = asyncEx {
    match!
      Signing.signedFilesRequest(
        env,
        {
          KeyFile = call.KeyFile
          Method = call.Method
          Target = call.Target
          Body = call.Body
          PayloadName = call.PayloadName
          Files = call.Files
        }
      )
    with
    | Error error -> return Error error
    | Ok signed -> return! deliver(env, signed, call.Decode)
  }

  let sendSignedImage<'env, 'e, 'value
    when SendSignedDeps<'env>
    and NonceError<'e>
    and SigningError<'e>
    and TransportError<'e>
    and Rejected<'e>
    and DecodeError<'e>>
    (env: 'env, call: ImageCall<'value>)
    : Async<Result<'value, 'e>> =
    sendSignedFiles(
      env,
      {
        KeyFile = call.KeyFile
        Method = call.Method
        Target = call.Target
        Body = call.Body
        PayloadName = "commit.json"
        Files = call.Images |> List.map(fun image -> "images[]", image)
        Decode = call.Decode
      }
    )

  let withQuery(target: string, parameters: (string * string) list) =
    match parameters with
    | [] -> target
    | _ ->
      target
      + "?"
      + (parameters
         |> List.map(fun (name, value) ->
           name + "=" + Uri.EscapeDataString value)
         |> String.concat "&")

  let optionalParameter(name: string, value: string option) =
    value
    |> Option.map(fun value -> List.singleton(name, value))
    |> Option.defaultValue []

  let flagParameter(name: string, value: bool) =
    if value then List.singleton(name, "1") else []

  let decodeUnit(_: string) : Result<unit, DecodeFailure> = Ok()

  let userPath(username: string, suffix: string) =
    "/api/v1/users/" + Uri.EscapeDataString username + suffix

  let commitPath<'e when CommitIdError<'e>>
    (suffix: string, rawId: string)
    : Result<string, 'e> =
    CommitIds.parse rawId
    |> Result.map(fun id -> "/api/v1/commits/" + CommitIds.value id + suffix)

module Device =

  type AuthorizationRequest = {
    BaseAddress: string
    Fingerprint: string
    DeviceName: string
    AppName: string
    AppId: string
    RedirectUri: string
  }

  type Authorization = {
    Verifier: string
    State: string
    Challenge: string
    Url: string
  }

  let authorizationUrl
    (request: AuthorizationRequest, challenge: string, state: string)
    =
    let query =
      [
        "fingerprint", request.Fingerprint
        "device_name", request.DeviceName
        "app_name", request.AppName
        "app_id", request.AppId
        "code_challenge", challenge
        "code_challenge_method", "S256"
        "state", state
        "redirect_uri", request.RedirectUri
      ]
      |> List.map(fun (name, value) -> name + "=" + Uri.EscapeDataString value)
      |> String.concat "&"

    request.BaseAddress.TrimEnd('/') + "/mobile/authorize?" + query

  let beginAuthorization
    (
      env: #IProvidePkceSource & #IProvideNonceSource,
      request: AuthorizationRequest
    ) : Authorization =
    let verifier = PkceSource.newVerifier env
    let challenge = Pkce.challenge verifier
    let state = NonceSource.newHex env

    {
      Verifier = verifier
      State = state
      Challenge = challenge
      Url = authorizationUrl(request, challenge, state)
    }

  type RedeemRequest = {
    KeyFile: string
    Code: string
    Verifier: string
  }

  let redeem<'env, 'e
    when 'env :> IProvideClock
    and 'env :> IProvideNonceSource
    and 'env :> IProvideSigner
    and 'env :> IProvideHttp
    and NonceError<'e>
    and SigningError<'e>
    and TransportError<'e>
    and Rejected<'e>
    and DecodeError<'e>>
    (env: 'env, request: RedeemRequest)
    : Async<Result<Me, 'e>> = asyncEx {
    let body =
      Json.object [
        "code", Encode.string request.Code
        "code_verifier", Encode.string request.Verifier
      ]
      |> _.ToJsonString()

    return!
      Internal.sendSigned(
        env,
        {
          KeyFile = request.KeyFile
          Method = "POST"
          Target = "/api/v1/devices"
          Body = body
          Headers = []
          Decode = Me.decode
        }
      )
  }

module Me =

  type Request = { KeyFile: string }

  type PasteisModeRequest = { KeyFile: string; Enabled: bool }

  type LaneRequest = { KeyFile: string; Lane: LaneChoice }

  /// The terms version the app showed the person, as the server takes
  /// it back.
  type TermsRequest = { KeyFile: string; Version: string }

  let get(env, request: Request) =
    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "GET"
        Target = "/api/v1/me"
        Body = ""
        Headers = []
        Decode = Me.decode
      }
    )

  let delete(env, request: Request) =
    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "DELETE"
        Target = "/api/v1/me"
        Body = ""
        Headers = []
        Decode = Internal.decodeUnit
      }
    )

  let setPasteisMode(env, request: PasteisModeRequest) =
    let body =
      Json.object(List.singleton("enabled", Encode.boolean request.Enabled))
      |> _.ToJsonString()

    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "PUT"
        Target = "/api/v1/me/pasteis-mode"
        Body = body
        Headers = []
        Decode = Me.decode
      }
    )

  let syncGithub(env, request: Request) =
    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "PUT"
        Target = "/api/v1/me/github"
        Body = ""
        Headers = []
        Decode = Me.decode
      }
    )

  let setLane(env, request: LaneRequest) = asyncResult {
    let! lane = LaneChoices.validate request.Lane

    let body =
      let json =
        match lane with
        | Automatic -> Json.object(List.singleton("lane", Encode.Null()))
        | Palette index -> Json.object(List.singleton("lane", Encode.int index))
        | Custom color ->
          Json.object [ "lane", Encode.Null(); "color", Encode.string color ]

      json.ToJsonString()

    return!
      Internal.sendSigned(
        env,
        {
          KeyFile = request.KeyFile
          Method = "PUT"
          Target = "/api/v1/me/lane"
          Body = body
          Headers = []
          Decode = Me.decode
        }
      )
  }

  let acceptTerms(env, request: TermsRequest) =
    let body =
      Json.object(List.singleton("version", Encode.string request.Version))
      |> _.ToJsonString()

    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "PUT"
        Target = "/api/v1/me/terms"
        Body = body
        Headers = []
        Decode = Me.decode
      }
    )

  /// Going live: the stream link and for how many hours, as the
  /// caller parsed them, so the server answers the session.
  type LiveRequest = {
    KeyFile: string
    Url: string
    Hours: int
  }

  let goLive(env, request: LiveRequest) =
    let body =
      Json.object [
        "url", Encode.string request.Url
        "hours", Encode.int request.Hours
      ]
      |> _.ToJsonString()

    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "PUT"
        Target = "/api/v1/me/live"
        Body = body
        Headers = []
        Decode = Me.decode
      }
    )

  /// Ending the stream early, as the server answers the session.
  let endLive(env, request: Request) =
    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "DELETE"
        Target = "/api/v1/me/live"
        Body = ""
        Headers = []
        Decode = Me.decode
      }
    )

  /// The followed users who are live right now, a plain collection
  /// rather than a cursor page.
  let liveFollowing(env, request: Request) =
    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "GET"
        Target = "/api/v1/me/live-following"
        Body = ""
        Headers = []
        Decode = Me.decodeLiveFollowing
      }
    )

  type SettingsRequest = { KeyFile: string }

  type TimezoneRequest = {
    KeyFile: string
    Timezone: TimezoneSetting
  }

  type AutomaticTranslationRequest = { KeyFile: string; Enabled: bool }

  type TranslationLanguageRequest = {
    KeyFile: string
    Language: TranslationLanguage option
  }

  let settings(env, request: SettingsRequest) =
    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "GET"
        Target = "/api/v1/me/settings"
        Body = ""
        Headers = []
        Decode = UserSettings.decode
      }
    )

  let setTimezone(env, request: TimezoneRequest) =
    let body =
      match request.Timezone with
      | FollowDevice ->
        Json.object [
          "timezone", Encode.Null()
          "show_local_time", Encode.boolean false
        ]
        |> _.ToJsonString()
      | ZoneOf(id, showLocalTime) ->
        Json.object [
          "timezone", Encode.string id
          "show_local_time", Encode.boolean showLocalTime
        ]
        |> _.ToJsonString()

    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "PUT"
        Target = "/api/v1/me/timezone"
        Body = body
        Headers = []
        Decode = Me.decode
      }
    )

  let setAutomaticTranslation(env, request: AutomaticTranslationRequest) =
    let body =
      Json.object(List.singleton("enabled", Encode.boolean request.Enabled))
      |> _.ToJsonString()

    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "PUT"
        Target = "/api/v1/me/automatic-translation"
        Body = body
        Headers = []
        Decode = Me.decode
      }
    )

  let setTranslationLanguage(env, request: TranslationLanguageRequest) =
    let body =
      let language =
        request.Language
        |> Option.map(fun language -> Encode.string language.Code)
        |> Option.defaultValue(Encode.Null())

      Json.object(List.singleton("translation_language", language))
      |> _.ToJsonString()

    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "PUT"
        Target = "/api/v1/me/translation-language"
        Body = body
        Headers = []
        Decode = Me.decode
      }
    )

module Devices =

  type Request = { KeyFile: string }

  type RevokeRequest = { KeyFile: string; DeviceId: string }

  let list(env, request: Request) =
    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "GET"
        Target = "/api/v1/me/devices"
        Body = ""
        Headers = []
        Decode = Devices.decode
      }
    )

  let revoke(env, request: RevokeRequest) =
    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "DELETE"
        Target = "/api/v1/me/devices/" + Uri.EscapeDataString request.DeviceId
        Body = ""
        Headers = []
        Decode = Internal.decodeUnit
      }
    )

module Users =

  type Request = { KeyFile: string; Username: string }

  type ListRequest = {
    KeyFile: string
    Username: string
    Cursor: string option
  }

  type CommitsRequest = {
    KeyFile: string
    Username: string
    Replies: bool
    Cursor: string option
  }

  type CursorRequest = {
    KeyFile: string
    Cursor: string option
  }

  /// Where the suggestions come from: the general rail, a profile, or
  /// a commit thread.
  type SuggestedContext =
    | General
    | Profile of handle: string
    | CommitThread of commitId: string

  type SuggestedRequest = {
    KeyFile: string
    Round: int
    Context: SuggestedContext
  }

  let get(env, request: Request) =
    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "GET"
        Target = Internal.userPath(request.Username, "")
        Body = ""
        Headers = []
        Decode = ProfileDetails.decode
      }
    )

  let commits(env, request: CommitsRequest) =
    let target =
      Internal.withQuery(
        Internal.userPath(request.Username, "/commits"),
        Internal.flagParameter("replies", request.Replies)
        @ Internal.optionalParameter("cursor", request.Cursor)
      )

    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "GET"
        Target = target
        Body = ""
        Headers = []
        Decode = CommitNode.decodePage
      }
    )

  let followers(env, request: ListRequest) =
    let target =
      Internal.withQuery(
        Internal.userPath(request.Username, "/followers"),
        Internal.optionalParameter("cursor", request.Cursor)
      )

    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "GET"
        Target = target
        Body = ""
        Headers = []
        Decode = User.decodePage
      }
    )

  let following(env, request: ListRequest) =
    let target =
      Internal.withQuery(
        Internal.userPath(request.Username, "/following"),
        Internal.optionalParameter("cursor", request.Cursor)
      )

    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "GET"
        Target = target
        Body = ""
        Headers = []
        Decode = User.decodePage
      }
    )

  let followedOrganizations(env, request: ListRequest) =
    let target =
      Internal.withQuery(
        Internal.userPath(request.Username, "/following/organizations"),
        Internal.optionalParameter("cursor", request.Cursor)
      )

    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "GET"
        Target = target
        Body = ""
        Headers = []
        Decode = FollowedOrganization.decodePage
      }
    )

  let follow(env, request: Request) =
    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "POST"
        Target = Internal.userPath(request.Username, "/follow")
        Body = ""
        Headers = []
        Decode = Internal.decodeUnit
      }
    )

  let unfollow(env, request: Request) =
    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "DELETE"
        Target = Internal.userPath(request.Username, "/follow")
        Body = ""
        Headers = []
        Decode = Internal.decodeUnit
      }
    )

  let suggested(env, request: SuggestedRequest) =
    let context =
      match request.Context with
      | General -> []
      | Profile handle -> List.singleton("handle", handle)
      | CommitThread commitId -> List.singleton("commit_id", commitId)

    let target =
      Internal.withQuery(
        "/api/v1/me/suggested-users",
        ("round", string request.Round) :: context
      )

    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "GET"
        Target = target
        Body = ""
        Headers = []
        Decode = SuggestedUsers.decode
      }
    )

  let dismiss(env, request: Request) =
    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "POST"
        Target = Internal.userPath(request.Username, "/dismiss")
        Body = ""
        Headers = []
        Decode = Internal.decodeUnit
      }
    )

  let muted(env, request: CursorRequest) =
    let target =
      Internal.withQuery(
        "/api/v1/me/muted",
        Internal.optionalParameter("cursor", request.Cursor)
      )

    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "GET"
        Target = target
        Body = ""
        Headers = []
        Decode = User.decodePage
      }
    )

  let mute(env, request: Request) =
    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "POST"
        Target = Internal.userPath(request.Username, "/mute")
        Body = ""
        Headers = []
        Decode = MuteResult.decode
      }
    )

  let unmute(env, request: Request) =
    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "DELETE"
        Target = Internal.userPath(request.Username, "/mute")
        Body = ""
        Headers = []
        Decode = MuteResult.decode
      }
    )

  let blocked(env, request: CursorRequest) =
    let target =
      Internal.withQuery(
        "/api/v1/me/blocked",
        Internal.optionalParameter("cursor", request.Cursor)
      )

    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "GET"
        Target = target
        Body = ""
        Headers = []
        Decode = User.decodePage
      }
    )

  let block(env, request: Request) =
    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "POST"
        Target = Internal.userPath(request.Username, "/block")
        Body = ""
        Headers = []
        Decode = BlockResult.decode
      }
    )

  let unblock(env, request: Request) =
    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "DELETE"
        Target = Internal.userPath(request.Username, "/block")
        Body = ""
        Headers = []
        Decode = BlockResult.decode
      }
    )

module Organizations =

  type Request = { KeyFile: string; Handle: string }

  type MentionsRequest = {
    KeyFile: string
    Handle: string
    Cursor: string option
  }

  let path(handle: string, suffix: string) =
    "/api/v1/organizations/" + Uri.EscapeDataString handle + suffix

  let get(env, request: Request) =
    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "GET"
        Target = path(request.Handle, "")
        Body = ""
        Headers = []
        Decode = OrganizationProfile.decode
      }
    )

  let follow(env, request: Request) =
    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "POST"
        Target = path(request.Handle, "/follow")
        Body = ""
        Headers = []
        Decode = Internal.decodeUnit
      }
    )

  let unfollow(env, request: Request) =
    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "DELETE"
        Target = path(request.Handle, "/follow")
        Body = ""
        Headers = []
        Decode = Internal.decodeUnit
      }
    )

  let claim(env, request: Request) =
    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "POST"
        Target = path(request.Handle, "/claim")
        Body = ""
        Headers = []
        Decode = Internal.decodeUnit
      }
    )

  let mentions(env, request: MentionsRequest) =
    let target =
      Internal.withQuery(
        path(request.Handle, "/mentions"),
        Internal.optionalParameter("cursor", request.Cursor)
      )

    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "GET"
        Target = target
        Body = ""
        Headers = []
        Decode = CommitNode.decodePage
      }
    )

  let commits(env, request: MentionsRequest) =
    let target =
      Internal.withQuery(
        path(request.Handle, "/commits"),
        Internal.optionalParameter("cursor", request.Cursor)
      )

    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "GET"
        Target = target
        Body = ""
        Headers = []
        Decode = CommitNode.decodePage
      }
    )

module Guilds =

  type ListRequest = {
    KeyFile: string
    Query: string option
    Page: int
  }

  type ShowRequest = {
    KeyFile: string
    Handle: string
    Page: int
  }

  type JoinedRequest = { KeyFile: string }

  type MarkReadRequest = { KeyFile: string; Handle: string }

  type HandleRequest = { KeyFile: string; Handle: string }

  type ReportRequest = {
    KeyFile: string
    Handle: string
    Details: GuildReportDetails
  }

  type MembersRequest = {
    KeyFile: string
    Handle: string
    Page: int
  }

  type PinCommitRequest = {
    KeyFile: string
    Handle: string
    CommitId: string
  }

  let path(handle: string, suffix: string) =
    "/api/v1/guilds/" + Uri.EscapeDataString handle + suffix

  let list(env, request: ListRequest) =
    let target =
      Internal.withQuery(
        "/api/v1/guilds",
        Internal.optionalParameter(
          "q",
          request.Query |> Option.filter(fun term -> term <> "")
        )
        @ List.singleton("page", string request.Page)
      )

    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "GET"
        Target = target
        Body = ""
        Headers = []
        Decode = ApiTypes.Guilds.decodePage
      }
    )

  let show(env, request: ShowRequest) =
    let target =
      Internal.withQuery(
        path(request.Handle, ""),
        List.singleton("page", string request.Page)
      )

    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "GET"
        Target = target
        Body = ""
        Headers = []
        Decode = ApiTypes.Guilds.decodeBoard
      }
    )

  let joined(env, request: JoinedRequest) =
    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "GET"
        Target = "/api/v1/me/guilds"
        Body = ""
        Headers = []
        Decode = ApiTypes.Guilds.decodeJoined
      }
    )

  let markRead(env, request: MarkReadRequest) =
    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "PUT"
        Target = path(request.Handle, "/read")
        Body = ""
        Headers = []
        Decode = Internal.decodeUnit
      }
    )

  let join(env, request: HandleRequest) =
    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "POST"
        Target = path(request.Handle, "/membership")
        Body = ""
        Headers = []
        Decode = Internal.decodeUnit
      }
    )

  let leave(env, request: HandleRequest) =
    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "DELETE"
        Target = path(request.Handle, "/membership")
        Body = ""
        Headers = []
        Decode = Internal.decodeUnit
      }
    )

  let mute(env, request: HandleRequest) =
    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "POST"
        Target = path(request.Handle, "/mute")
        Body = ""
        Headers = []
        Decode = Internal.decodeUnit
      }
    )

  let unmute(env, request: HandleRequest) =
    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "DELETE"
        Target = path(request.Handle, "/mute")
        Body = ""
        Headers = []
        Decode = Internal.decodeUnit
      }
    )

  let report(env, request: ReportRequest) =
    let body =
      Json.object(
        List.singleton(
          "details",
          Encode.string(GuildReportDetails.value request.Details)
        )
      )
      |> _.ToJsonString()

    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "POST"
        Target = path(request.Handle, "/reports")
        Body = body
        Headers = []
        Decode = Internal.decodeUnit
      }
    )

  let members(env, request: MembersRequest) =
    let target =
      Internal.withQuery(
        path(request.Handle, "/members"),
        List.singleton("page", string request.Page)
      )

    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "GET"
        Target = target
        Body = ""
        Headers = []
        Decode = ApiTypes.Guilds.decodeMembers
      }
    )

  let pinCommit(env, request: PinCommitRequest) = asyncResult {
    let! commitId = CommitIds.parse request.CommitId

    return!
      Internal.sendSigned(
        env,
        {
          KeyFile = request.KeyFile
          Method = "PUT"
          Target =
            path(
              request.Handle,
              "/commits/" + CommitIds.value commitId + "/pin"
            )
          Body = ""
          Headers = []
          Decode = Internal.decodeUnit
        }
      )
  }

  let unpinCommit(env, request: PinCommitRequest) = asyncResult {
    let! commitId = CommitIds.parse request.CommitId

    return!
      Internal.sendSigned(
        env,
        {
          KeyFile = request.KeyFile
          Method = "DELETE"
          Target =
            path(
              request.Handle,
              "/commits/" + CommitIds.value commitId + "/pin"
            )
          Body = ""
          Headers = []
          Decode = Internal.decodeUnit
        }
      )
  }

  /// One guild to create, or one paused guild to claim: the parsed
  /// form, whose icon — when staged — rides the multipart.
  type CreateRequest = { KeyFile: string; Guild: NewGuild }

  /// One guild to edit: the parsed form for the handle it names.
  type UpdateRequest = {
    KeyFile: string
    Handle: string
    Guild: EditGuild
  }

  // The identity fields every create and edit body carries; the
  // claim's handle rides a create only, and the removal flag an edit
  // only.
  let identityFields
    (name: GuildName, description: GuildDescription, emoji: GuildEmoji)
    : (string * JsonNode) list = [
    "name", Encode.string(GuildNames.value name)
    "description", Encode.string(GuildDescriptions.value description)
    "emoji", Encode.string(GuildEmojis.value emoji)
  ]

  let createBody(guild: NewGuild) =
    let claimed =
      match guild.Handle with
      | Some handle -> [ "handle", Encode.string(GuildHandles.value handle) ]
      | None -> []

    Json.object(
      claimed @ identityFields(guild.Name, guild.Description, guild.Emoji)
    )
    |> _.ToJsonString()

  let editBody(guild: EditGuild) =
    Json.object(
      identityFields(guild.Name, guild.Description, guild.Emoji)
      @ [ "remove_icon", Encode.boolean guild.RemoveIcon ]
    )
    |> _.ToJsonString()

  // One answer read by its status code, the refusal envelope riding the
  // ordinary rejected path, so a 422 carries the server's own message.
  let sendOutcome<'env, 'e
    when 'env :> IProvideHttp
    and TransportError<'e>
    and Rejected<'e>
    and DecodeError<'e>>
    (env: 'env, signed: HttpRequest)
    : Async<Result<GuildOutcome, 'e>> = asyncEx {
    match! env.Http.Send signed with
    | Error failure -> return Error('e.TransportFailed failure.Message)
    | Ok response when isSuccess response.Status ->
      return
        GuildOutcomes.decode(response.Status, response.Body)
        |> Result.mapError(fun failure -> 'e.DecodeFailed failure)
    | Ok response ->
      let fallback: Failure = {
        Message = response.Body.Trim()
        Code = None
      }

      let failure =
        ApiTypes.Failure.decode response.Body |> Result.defaultValue fallback

      return Error('e.Refused(response.Status, failure.Code, failure.Message))
  }

  let sendForm<'env, 'e
    when 'env :> IProvideClock
    and 'env :> IProvideNonceSource
    and 'env :> IProvideSigner
    and 'env :> IProvideHttp
    and NonceError<'e>
    and SigningError<'e>
    and TransportError<'e>
    and Rejected<'e>
    and DecodeError<'e>>
    (env: 'env, requested: Async<Result<HttpRequest, 'e>>)
    : Async<Result<GuildOutcome, 'e>> = async {
    match! requested with
    | Error error -> return Error error
    | Ok signed -> return! sendOutcome(env, signed)
  }

  /// Creates one guild, or claims one paused guild. An icon rides the
  /// images-namespace multipart with the JSON in its payload part; the
  /// body rides plain signed JSON without one.
  let create<'env, 'e
    when 'env :> IProvideClock
    and 'env :> IProvideNonceSource
    and 'env :> IProvideSigner
    and 'env :> IProvideHttp
    and NonceError<'e>
    and SigningError<'e>
    and TransportError<'e>
    and Rejected<'e>
    and DecodeError<'e>>
    (env: 'env, request: CreateRequest)
    : Async<Result<GuildOutcome, 'e>> =
    let body = createBody request.Guild

    let requested =
      match request.Guild.Icon with
      | Some icon ->
        Signing.signedFilesRequest(
          env,
          {
            KeyFile = request.KeyFile
            Method = "POST"
            Target = "/api/v1/guilds"
            Body = body
            PayloadName = "guild.json"
            Files = [ "images[]", icon ]
          }
        )
      | None ->
        Signing.signedRequest(
          env,
          {
            KeyFile = request.KeyFile
            Method = "POST"
            Target = "/api/v1/guilds"
            Body = body
            Headers = []
          }
        )

    sendForm(env, requested)

  /// Edits one guild. The handle is not editable; the body always
  /// carries the removal flag, and a staged icon rides the multipart.
  let update<'env, 'e
    when 'env :> IProvideClock
    and 'env :> IProvideNonceSource
    and 'env :> IProvideSigner
    and 'env :> IProvideHttp
    and NonceError<'e>
    and SigningError<'e>
    and TransportError<'e>
    and Rejected<'e>
    and DecodeError<'e>>
    (env: 'env, request: UpdateRequest)
    : Async<Result<GuildOutcome, 'e>> =
    let body = editBody request.Guild
    let target = path(request.Handle, "")

    let requested =
      match request.Guild.Icon with
      | Some icon ->
        Signing.signedFilesRequest(
          env,
          {
            KeyFile = request.KeyFile
            Method = "PUT"
            Target = target
            Body = body
            PayloadName = "guild.json"
            Files = [ "images[]", icon ]
          }
        )
      | None ->
        Signing.signedRequest(
          env,
          {
            KeyFile = request.KeyFile
            Method = "PUT"
            Target = target
            Body = body
            Headers = []
          }
        )

    sendForm(env, requested)

module Commits =

  type Target =
    | New
    | ReplyTo of parentId: string
    | Quote of quotedId: string

  type CreateRequest = {
    KeyFile: string
    Body: string
    Target: Target
    Images: ImageAttachment list
    ImageDescriptions: string option list
    Poll: PollSpec option
    ReplyRecipients: string list
    GuildHandle: string option
    Author: string option
  }

  type VoteRequest = {
    KeyFile: string
    CommitId: string
    OptionId: string
  }

  type ShowRequest = { KeyFile: string; CommitId: string }

  type RepliesRequest = {
    KeyFile: string
    CommitId: string
    Newest: bool
    Cursor: string option
  }

  type StargazersRequest = {
    KeyFile: string
    CommitId: string
    Cursor: string option
  }

  type ActionRequest = { KeyFile: string; CommitId: string }

  type ReportRequest = {
    KeyFile: string
    CommitId: string
    Reason: ReportReason
    Details: string option
    Images: ImageAttachment list
    ImageDescriptions: string option list
  }

  type PreviewRequest = { KeyFile: string; Body: string }

  type TranslateRequest = {
    KeyFile: string
    CommitId: string
    Language: string<LanguageCode>
  }

  let validateDetails<'e when ReportDetailsError<'e>>
    (details: string option)
    : Result<string option, 'e> =
    match details with
    | Some details when details.Length > 500 ->
      Error('e.ReportDetailsTooLong details.Length)
    | details -> Ok details

  /// The server refuses a poll on a reply, a quote, or a commit with
  /// images; the boundary states the rule before the post.
  let checkPoll<'e when PollError<'e>>
    (poll: PollSpec option, target: Target, images: ImageAttachment list)
    : Result<PollSpec option, 'e> =
    match poll, target, images with
    | None, _, _ -> Ok None
    | Some _, New, [] -> Ok poll
    | Some _, ReplyTo _, _ -> Error('e.PollProhibited PollOnReply)
    | Some _, Quote _, _ -> Error('e.PollProhibited PollOnQuote)
    | Some _, New, _ -> Error('e.PollProhibited PollWithImages)

  /// How many participants a reply may reach, as the server bounds it.
  let maxReplyRecipients = 100

  /// The reply's participant bound, stated at the boundary before the
  /// post: the selected recipients joined with the handles the body
  /// mentions stay within the server's count, each person counted
  /// once. Only a reply carries the field, so only a reply is checked.
  let checkRecipients<'e when ReplyParticipantsError<'e>>
    (target: Target, recipients: string list, handles: string list)
    : Result<string list, 'e> =
    match target with
    | New
    | Quote _ -> Ok recipients
    | ReplyTo _ ->
      let combined = List.distinct(recipients @ handles)

      if combined.Length > maxReplyRecipients then
        Error('e.TooManyReplyParticipants combined.Length)
      else
        Ok recipients

  /// The description bound each image carries, as the server counts it.
  let descriptionMaxLength = 1000

  /// One optional description per image, stated at the boundary: none
  /// ride without images, never more than images, and none longer than
  /// the server's own bound.
  let checkDescriptions<'e when ImageError<'e>>
    (descriptions: string option list, images: ImageAttachment list)
    : Result<string option list, 'e> =
    let refused =
      descriptions
      |> List.indexed
      |> List.tryPick(fun (index, description) ->
        match description with
        | Some text when text.Length > descriptionMaxLength ->
          Some('e.DescriptionTooLong(index, text.Length))
        | _ -> None)

    match descriptions, images with
    | [], _
    | _, [] -> Ok []
    | descriptions, images when descriptions.Length > images.Length ->
      Error('e.TooManyDescriptions descriptions.Length)
    | descriptions, _ ->
      match refused with
      | Some error -> Error error
      | None -> Ok descriptions

  /// The image-descriptions field as a post rides it: one slot per
  /// image, an undescribed image carrying null. A post that describes
  /// nothing leaves the field out entirely; fewer descriptions than
  /// images still send one slot per image.
  let descriptionsField
    (descriptions: string option list, images: PostableImage list)
    =
    let describesNothing =
      descriptions |> List.forall(fun description -> description = None)

    match images, describesNothing with
    | [], _
    | _, true -> []
    | _ ->
      let encoded =
        descriptions
        |> List.map(fun description ->
          description
          |> Option.map Encode.string
          |> Option.defaultValue(Encode.Null()))

      let padding =
        List.replicate (images.Length - encoded.Length) (Encode.Null())

      List.singleton("image_descriptions", Json.sequence(encoded @ padding, id))

  /// The poll field, when a poll rides the post.
  let pollField(poll: PollSpec option) =
    poll
    |> Option.map(fun spec ->
      Json.object [
        "options", Json.sequence(PollSpecs.options spec, Encode.string)
        "duration", Encode.int(PollDurations.wire(PollSpecs.duration spec))
      ])
    |> Option.map(fun pollJson ->
      // The upcast is needed: this standalone let has no Json.object
      // argument position to make the JsonObject a JsonNode.
      List.singleton("poll", pollJson :> System.Text.Json.Nodes.JsonNode))
    |> Option.defaultValue []

  /// The reply's recipients field: on a reply it always rides, an empty
  /// list included, the way the web sends it; a fresh commit and a
  /// quote never carry it.
  let recipientsField(target: Target, recipients: string list) =
    match target with
    | ReplyTo _ ->
      List.singleton(
        "reply_recipients",
        Json.sequence(recipients, Encode.string)
      )
    | New
    | Quote _ -> []

  /// The guild board field, when the post aims at one.
  let guildHandleField(handle: string option) =
    handle
    |> Option.map(fun board ->
      List.singleton("guild_handle", Encode.string board))
    |> Option.defaultValue []

  // The author field, when the post goes out as an organization:
  // the org handle the membership check passed. Omitted as the
  // user, the way the guild board stays out of a user post.
  let authorField(handle: string option) =
    handle
    |> Option.map(fun author -> List.singleton("author", Encode.string author))
    |> Option.defaultValue []

  let create(env, request: CreateRequest) = asyncResult {
    let! body = CommitBodies.parse request.Body

    let! target =
      match request.Target with
      | New -> Ok None
      | ReplyTo raw ->
        CommitIds.parse raw
        |> Result.map(fun id ->
          Some("parent_id", Encode.string(CommitIds.value id)))
      | Quote raw ->
        CommitIds.parse raw
        |> Result.map(fun id ->
          Some("quoted_commit_id", Encode.string(CommitIds.value id)))

    let! poll = checkPoll(request.Poll, request.Target, request.Images)

    let! images = DevNull.Client.Core.Commit.CommitImages.parse request.Images

    let! descriptions =
      checkDescriptions(request.ImageDescriptions, request.Images)

    let! recipients =
      checkRecipients(
        request.Target,
        request.ReplyRecipients,
        CommitMentions.handles body
      )

    let json =
      Json.object(
        List.concat [
          List.singleton("body", Encode.string(CommitBodies.value body))
          match target with
          | Some(name, value) -> List.singleton(name, value)
          | None -> ()
          descriptionsField(descriptions, images)
          pollField poll
          recipientsField(request.Target, recipients)
          guildHandleField request.GuildHandle
          authorField request.Author
        ]
      )
      |> _.ToJsonString()

    let baseCall: Internal.SignedCall<Commit> = {
      KeyFile = request.KeyFile
      Method = "POST"
      Target = "/api/v1/commits"
      Body = json
      Headers = []
      Decode = Commit.decodeCreated
    }

    return!
      match images with
      | [] -> Internal.sendSigned(env, baseCall)
      | staged ->
        Internal.sendSignedImage(
          env,
          {
            KeyFile = baseCall.KeyFile
            Method = baseCall.Method
            Target = baseCall.Target
            Body = baseCall.Body
            Images = staged
            Decode = baseCall.Decode
          }
        )
  }

  /// Votes one poll option; the answer is the commit as its page shows
  /// it, poll results included.
  let vote(env, request: VoteRequest) = asyncResult {
    let! path = Internal.commitPath("/poll/votes", request.CommitId)

    let json =
      Json.object(List.singleton("option", Encode.string request.OptionId))
      |> _.ToJsonString()

    let call: Internal.SignedCall<Commit> = {
      KeyFile = request.KeyFile
      Method = "POST"
      Target = path
      Body = json
      Headers = []
      Decode = Commit.decodeCreated
    }

    return! Internal.sendSigned(env, call)
  }

  let show(env, request: ShowRequest) = asyncResult {
    let! path = Internal.commitPath("", request.CommitId)

    return!
      Internal.sendSigned(
        env,
        {
          KeyFile = request.KeyFile
          Method = "GET"
          Target = path
          Body = ""
          Headers = []
          Decode = CommitPage.decode
        }
      )
  }

  let replies(env, request: RepliesRequest) = asyncResult {
    let! path = Internal.commitPath("/replies", request.CommitId)

    let target =
      Internal.withQuery(
        path,
        Internal.flagParameter("newest", request.Newest)
        @ Internal.optionalParameter("cursor", request.Cursor)
      )

    return!
      Internal.sendSigned(
        env,
        {
          KeyFile = request.KeyFile
          Method = "GET"
          Target = target
          Body = ""
          Headers = []
          Decode = CommitNode.decodePage
        }
      )
  }

  let stargazers(env, request: StargazersRequest) = asyncResult {
    let! path = Internal.commitPath("/stars", request.CommitId)

    let target =
      Internal.withQuery(
        path,
        Internal.optionalParameter("cursor", request.Cursor)
      )

    return!
      Internal.sendSigned(
        env,
        {
          KeyFile = request.KeyFile
          Method = "GET"
          Target = target
          Body = ""
          Headers = []
          Decode = User.decodePage
        }
      )
  }

  /// Reads the commits closest in meaning to one commit, closest first:
  /// a plain collection, nothing of it paginated. Nothing close answers
  /// an empty list.
  let related(env, request: ShowRequest) = asyncResult {
    let! path = Internal.commitPath("/related", request.CommitId)

    return!
      Internal.sendSigned(
        env,
        {
          KeyFile = request.KeyFile
          Method = "GET"
          Target = path
          Body = ""
          Headers = []
          Decode = RelatedCommits.decode
        }
      )
  }

  let delete(env, request: ActionRequest) = asyncResult {
    let! path = Internal.commitPath("", request.CommitId)

    return!
      Internal.sendSigned(
        env,
        {
          KeyFile = request.KeyFile
          Method = "DELETE"
          Target = path
          Body = ""
          Headers = []
          Decode = Internal.decodeUnit
        }
      )
  }

  let restore(env, request: ActionRequest) = asyncResult {
    let! path = Internal.commitPath("/restoration", request.CommitId)

    return!
      Internal.sendSigned(
        env,
        {
          KeyFile = request.KeyFile
          Method = "POST"
          Target = path
          Body = ""
          Headers = []
          Decode = Commit.decodeCreated
        }
      )
  }

  let report(env, request: ReportRequest) = asyncResult {
    let! path = Internal.commitPath("/reports", request.CommitId)
    let! details = validateDetails request.Details

    let! images = DevNull.Client.Core.Commit.CommitImages.parse request.Images

    let! descriptions =
      checkDescriptions(request.ImageDescriptions, request.Images)

    let body =
      Json.object(
        List.concat [
          List.singleton(
            "reason",
            Encode.string(ReportReasons.wire request.Reason)
          )
          match details with
          | Some details -> List.singleton("details", Encode.string details)
          | None -> ()
          descriptionsField(descriptions, images)
        ]
      )
      |> _.ToJsonString()

    let baseCall: Internal.SignedCall<unit> = {
      KeyFile = request.KeyFile
      Method = "POST"
      Target = path
      Body = body
      Headers = []
      Decode = Internal.decodeUnit
    }

    return!
      match images with
      | [] -> Internal.sendSigned(env, baseCall)
      | images ->
        Internal.sendSignedFiles(
          env,
          {
            KeyFile = baseCall.KeyFile
            Method = baseCall.Method
            Target = baseCall.Target
            Body = baseCall.Body
            PayloadName = "report.json"
            Files = images |> List.map(fun image -> "images[]", image)
            Decode = baseCall.Decode
          }
        )
  }

  let preview(env, request: PreviewRequest) = asyncResult {
    let! body = CommitBodies.parse request.Body

    let json =
      Json.object(
        List.singleton("body", Encode.string(CommitBodies.value body))
      )
      |> _.ToJsonString()

    return!
      Internal.sendSigned(
        env,
        {
          KeyFile = request.KeyFile
          Method = "POST"
          Target = "/api/v1/commits/preview"
          Body = json
          Headers = []
          Decode = CommitPreview.decode
        }
      )
  }

  let translate(env, request: TranslateRequest) = asyncResult {
    let! commitId = CommitIds.parse request.CommitId

    let body =
      Json.object(
        List.singleton(
          "language",
          Encode.string(LanguageCodes.value request.Language)
        )
      )
      |> _.ToJsonString()

    return!
      Internal.sendSigned(
        env,
        {
          KeyFile = request.KeyFile
          Method = "POST"
          Target =
            "/api/v1/commits/"
            + Uri.EscapeDataString(CommitIds.value commitId)
            + "/translation"
          Body = body
          Headers = []
          Decode =
            fun answer ->
              CommitTranslation.decode answer
              |> Result.map(fun translation -> {
                Translation = translation
                Json = answer
              })
        }
      )
  }

module ScheduledCommits =

  type ListRequest = { KeyFile: string; Page: int }

  type CreateRequest = {
    KeyFile: string
    Body: string
    Images: ImageAttachment list
    ImageDescriptions: string option list
    Poll: PollSpec option
    Card: LinkCard
    ScheduledAt: ScheduledMoment
    GuildHandle: string option
    Author: string option
  }

  type ActionRequest = {
    KeyFile: string
    ScheduledCommitId: string
  }

  let path(id: string, suffix: string) =
    "/api/v1/scheduled-commits/" + Uri.EscapeDataString id + suffix

  let list(env, request: ListRequest) =
    let target =
      Internal.withQuery(
        "/api/v1/scheduled-commits",
        List.singleton("page", string request.Page)
      )

    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "GET"
        Target = target
        Body = ""
        Headers = []
        Decode = ApiTypes.ScheduledCommits.decodePage
      }
    )

  let create(env, request: CreateRequest) = asyncResult {
    let! body = CommitBodies.parse request.Body

    let! poll = Commits.checkPoll(request.Poll, Commits.New, request.Images)

    let! images = DevNull.Client.Core.Commit.CommitImages.parse request.Images

    let! descriptions =
      Commits.checkDescriptions(request.ImageDescriptions, request.Images)

    let json =
      Json.object(
        List.concat [
          List.singleton("body", Encode.string(CommitBodies.value body))

          (match request.Card with
           | FirstLink -> []
           | NoCard -> List.singleton("link_preview_url", Encode.Null())
           | CardOf url -> List.singleton("link_preview_url", Encode.string url))

          Commits.descriptionsField(descriptions, images)
          Commits.pollField poll

          List.singleton(
            "scheduled_at",
            Encode.string(ScheduledMoments.wire request.ScheduledAt)
          )

          Commits.guildHandleField request.GuildHandle
          Commits.authorField request.Author
        ]
      )
      |> _.ToJsonString()

    let baseCall: Internal.SignedCall<ScheduledCommit> = {
      KeyFile = request.KeyFile
      Method = "POST"
      Target = "/api/v1/scheduled-commits"
      Body = json
      Headers = []
      Decode = ApiTypes.ScheduledCommits.decode
    }

    return!
      match images with
      | [] -> Internal.sendSigned(env, baseCall)
      | staged ->
        Internal.sendSignedImage(
          env,
          {
            KeyFile = baseCall.KeyFile
            Method = baseCall.Method
            Target = baseCall.Target
            Body = baseCall.Body
            Images = staged
            Decode = baseCall.Decode
          }
        )
  }

  let cancel(env, request: ActionRequest) =
    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "DELETE"
        Target = path(request.ScheduledCommitId, "")
        Body = ""
        Headers = []
        Decode = Internal.decodeUnit
      }
    )

  let submitNow(env, request: ActionRequest) =
    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "POST"
        Target = path(request.ScheduledCommitId, "/submission")
        Body = ""
        Headers = []
        Decode = ApiTypes.ScheduledCommits.decode
      }
    )

module Stars =

  type ListRequest = {
    KeyFile: string
    Cursor: string option
  }

  type ActionRequest = { KeyFile: string; CommitId: string }

  let index(env, request: ListRequest) =
    let target =
      Internal.withQuery(
        "/api/v1/starred",
        Internal.optionalParameter("cursor", request.Cursor)
      )

    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "GET"
        Target = target
        Body = ""
        Headers = []
        Decode = CommitNode.decodePage
      }
    )

  let star(env, request: ActionRequest) = asyncResult {
    let! path = Internal.commitPath("/star", request.CommitId)

    return!
      Internal.sendSigned(
        env,
        {
          KeyFile = request.KeyFile
          Method = "POST"
          Target = path
          Body = ""
          Headers = []
          Decode = Commit.decodeCreated
        }
      )
  }

  let unstar(env, request: ActionRequest) = asyncResult {
    let! path = Internal.commitPath("/star", request.CommitId)

    return!
      Internal.sendSigned(
        env,
        {
          KeyFile = request.KeyFile
          Method = "DELETE"
          Target = path
          Body = ""
          Headers = []
          Decode = Commit.decodeCreated
        }
      )
  }

module CommitPins =

  type ActionRequest = { KeyFile: string; CommitId: string }

  /// Pins one of the author's own top-level commits to the top of
  /// their profile, replacing the one pinned before, and answers with
  /// the commit as its page shows it, `is_pinned` on.
  let pin(env, request: ActionRequest) = asyncResult {
    let! path = Internal.commitPath("/pin", request.CommitId)

    return!
      Internal.sendSigned(
        env,
        {
          KeyFile = request.KeyFile
          Method = "PUT"
          Target = path
          Body = ""
          Headers = []
          Decode = Commit.decodeCreated
        }
      )
  }

  /// Takes the pin off the profile. Only the pinned commit's own
  /// unpin clears it; any other answers the commit unchanged. The
  /// answer is the commit as its page shows it, `is_pinned` off.
  let unpin(env, request: ActionRequest) = asyncResult {
    let! path = Internal.commitPath("/pin", request.CommitId)

    return!
      Internal.sendSigned(
        env,
        {
          KeyFile = request.KeyFile
          Method = "DELETE"
          Target = path
          Body = ""
          Headers = []
          Decode = Commit.decodeCreated
        }
      )
  }

module Search =

  type ProfilesRequest = { KeyFile: string; Term: string }

  type CommitsRequest = {
    KeyFile: string
    Term: string
    Limit: int option
  }

  /// Reads the people and the organizations matching the term, as the
  /// site's profile search finds them: the server's eight people at
  /// most, exact handles first, the viewer's muted and blocked left
  /// out.
  let profiles(env, request: ProfilesRequest) =
    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "GET"
        Target =
          Internal.withQuery(
            "/api/v1/search/profiles",
            List.singleton("q", request.Term)
          )
        Body = ""
        Headers = []
        Decode = SearchProfiles.decode
      }
    )

  /// Reads the commits nearest in meaning to the term, closest first,
  /// possibly fewer than the limit asked for once the server leaves the
  /// irrelevant ones out. Fifteen searches a minute, tops.
  let commits(env, request: CommitsRequest) =
    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "GET"
        Target =
          Internal.withQuery(
            "/api/v1/search/commits",
            [
              "q", request.Term
              yield!
                Internal.optionalParameter(
                  "limit",
                  request.Limit |> Option.map string
                )
            ]
          )
        Body = ""
        Headers = []
        Decode = SearchCommits.decode
      }
    )

module Suggestions =

  type MentionsRequest = {
    KeyFile: string
    Query: string
    Reply: string voption
    Quote: string voption
  }

  type IssueRequest = { KeyFile: string; Number: IssueNumber }

  /// Reads the people and organizations the site's own composer
  /// suggests for a mention: at most six people — the people followed
  /// first, a reply's participants first in a reply, the quoted author
  /// first in a quote — and at most three organizations once the query
  /// has letters.
  let mentions(env, request: MentionsRequest) =
    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "GET"
        Target =
          Internal.withQuery(
            "/api/v1/search/mentions",
            [
              "q", request.Query
              yield!
                Internal.optionalParameter(
                  "reply",
                  request.Reply |> ValueOption.toOption
                )
              yield!
                Internal.optionalParameter(
                  "quote",
                  request.Quote |> ValueOption.toOption
                )
            ]
          )
        Body = ""
        Headers = []
        Decode = MentionSuggestions.decode
      }
    )

  /// Reads the issue or pull request a number names, as the site's
  /// own composer suggests it, or none when the site knows of none.
  let issue(env, request: IssueRequest) =
    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "GET"
        Target =
          Internal.withQuery(
            "/api/v1/search/issues",
            List.singleton("q", IssueNumber.value request.Number)
          )
        Body = ""
        Headers = []
        Decode = IssueSuggestions.decode
      }
    )

module Pasteis =

  type ActionRequest = { KeyFile: string; CommitId: string }

  let give(env, request: ActionRequest) = asyncResult {
    let! path = Internal.commitPath("/pasteis", request.CommitId)

    return!
      Internal.sendSigned(
        env,
        {
          KeyFile = request.KeyFile
          Method = "POST"
          Target = path
          Body = ""
          Headers = []
          Decode = PastelResult.decode
        }
      )
  }

module Logs =

  type Request = {
    KeyFile: string
    Log: LogKind
    Since: string option
    Cursor: string option
    Arrived: string list
    Pending: string list
    Everything: bool
    Through: string list
  }

  [<Literal>]
  let ArrivedCap = 100

  [<Literal>]
  let PendingCap = 100

  [<Literal>]
  let ThroughCap = 20

  let get(env, request: Request) = asyncResult {
    let! since = request.Since |> Option.traverseResult CommitIds.parse

    let! arrived =
      request.Arrived
      |> List.traverseResultM CommitIds.parse
      |> Result.map(List.truncate ArrivedCap)

    let! pending =
      request.Pending
      |> List.traverseResultM CommitIds.parse
      |> Result.map(List.truncate PendingCap)

    let! through =
      request.Through
      |> List.traverseResultM CommitIds.parse
      |> Result.map(List.truncate ThroughCap)

    let target =
      Internal.withQuery(
        "/api/v1/log/" + LogKinds.wire request.Log,
        [
          yield!
            Internal.optionalParameter(
              "since",
              since |> Option.map CommitIds.value
            )

          yield! arrived |> List.map(fun id -> "arrived[]", CommitIds.value id)
          yield! pending |> List.map(fun id -> "pending[]", CommitIds.value id)
          yield! Internal.flagParameter("everything", request.Everything)
          yield! Internal.optionalParameter("cursor", request.Cursor)
        ]
      )

    let headers =
      match through with
      | [] -> []
      | ids -> [
          "X-Log-Through", ids |> List.map CommitIds.value |> String.concat ","
        ]

    return!
      Internal.sendSigned(
        env,
        {
          KeyFile = request.KeyFile
          Method = "GET"
          Target = target
          Body = ""
          Headers = headers
          Decode = LogPage.decode
        }
      )
  }

module Notifications =

  type ListRequest = {
    KeyFile: string
    Filter: string option
    Through: DateTimeOffset option
    Cursor: string option
  }

  type GroupRequest = {
    KeyFile: string
    NotificationId: string
    Filter: string option
    Cursor: string option
  }

  let list(env, request: ListRequest) =
    let target =
      Internal.withQuery(
        "/api/v1/notifications",
        [
          yield! Internal.optionalParameter("type", request.Filter)

          yield!
            request.Through
            |> Option.map(fun through ->
              List.singleton(
                "through",
                through.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ")
              ))
            |> Option.defaultValue []

          yield! Internal.optionalParameter("cursor", request.Cursor)
        ]
      )

    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "GET"
        Target = target
        Body = ""
        Headers = []
        Decode = NotificationPage.decode
      }
    )

  let group(env, request: GroupRequest) =
    let target =
      Internal.withQuery(
        "/api/v1/notifications/"
        + Uri.EscapeDataString request.NotificationId
        + "/group",
        Internal.optionalParameter("type", request.Filter)
        @ Internal.optionalParameter("cursor", request.Cursor)
      )

    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "GET"
        Target = target
        Body = ""
        Headers = []
        Decode = Notification.decodePage
      }
    )

module Remotes =

  type ThreadTarget =
    | Partner of username: string
    | Org of orgId: string

  type TargetRequest = {
    KeyFile: string
    Target: ThreadTarget
  }

  type ReadRequest = {
    KeyFile: string
    Target: ThreadTarget
    Through: int
  }

  type MuteRequest = {
    KeyFile: string
    Target: ThreadTarget
    Duration: MuteDuration
  }

  type PinRequest = {
    KeyFile: string
    Target: ThreadTarget
    Pinned: bool
  }

  type InboxRequest = {
    KeyFile: string
    Tab: InboxTab
    Search: string option
    Before: string option
  }

  type ThreadRequest = {
    KeyFile: string
    Partner: string
    After: int option
    Before: int option
    ReactionsAfter: int option
  }

  type OrgThreadRequest = {
    KeyFile: string
    OrgId: string
    After: int option
    Before: int option
    ReactionsAfter: int option
  }

  type LinkCard = DevNull.Client.Core.ApiTypes.LinkCard

  type PushRequest = {
    KeyFile: string
    Target: ThreadTarget
    Body: string option
    ClientId: string<ClientId>
    ReplyTo: int option
    Card: LinkCard
    Images: ImageAttachment list
    ImageDescriptions: string option list
    Voice: (ImageAttachment * Waveform) option
  }

  type MergeRequest = { KeyFile: string; Partner: string }

  type ReactionRequest = {
    KeyFile: string
    MessageId: int
    Emoji: string
  }

  type LinkPreviewRequest = { KeyFile: string; MessageId: int }

  type MessagePinRequest = { KeyFile: string; MessageId: int }

  type UsageRequest = { KeyFile: string }

  type SettingsRequest = { KeyFile: string; Enabled: bool }

  type PreferencesRequest = {
    KeyFile: string
    From: RemotesFrom
    PullReceipts: bool
  }

  type CandidateFor =
    | ForRemote
    | ForOrg
    | ForShare

  type CandidatesRequest = {
    KeyFile: string
    Search: string option
    Org: string option
    For: CandidateFor option
  }

  type CreateOrgRequest = {
    KeyFile: string
    Name: string option
    Members: string list
  }

  type RenameOrgRequest = {
    KeyFile: string
    OrgId: string
    Name: string option
  }

  type AddMembersRequest = {
    KeyFile: string
    OrgId: string
    Members: string list
    ShareHistory: bool
  }

  type MemberRoleRequest = {
    KeyFile: string
    OrgId: string
    Member: string
    Role: OrgRole
  }

  type RemoveMemberRequest = {
    KeyFile: string
    OrgId: string
    Member: string
  }

  let path(target: ThreadTarget, suffix: string) =
    match target with
    | Partner username ->
      "/api/v1/remotes/@" + Uri.EscapeDataString username + suffix
    | Org orgId -> "/api/v1/remotes/orgs/" + Uri.EscapeDataString orgId + suffix

  let inbox(env, request: InboxRequest) =
    let target =
      Internal.withQuery(
        "/api/v1/remotes",
        List.concat [
          List.singleton("tab", InboxTabs.wire request.Tab)
          Internal.optionalParameter("q", request.Search)
          Internal.optionalParameter("before", request.Before)
        ]
      )

    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "GET"
        Target = target
        Body = ""
        Headers = []
        Decode = Inbox.decode
      }
    )

  let thread(env, request: ThreadRequest) =
    let target =
      Internal.withQuery(
        path(Partner request.Partner, "/messages"),
        List.concat [
          Internal.optionalParameter(
            "after",
            request.After |> Option.map string
          )
          Internal.optionalParameter(
            "before",
            request.Before |> Option.map string
          )
          Internal.optionalParameter(
            "reactions_after",
            request.ReactionsAfter |> Option.map string
          )
        ]
      )

    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "GET"
        Target = target
        Body = ""
        Headers = []
        Decode = Thread.decode
      }
    )

  let orgThread(env, request: OrgThreadRequest) =
    let target =
      Internal.withQuery(
        path(Org request.OrgId, "/messages"),
        List.concat [
          Internal.optionalParameter(
            "after",
            request.After |> Option.map string
          )
          Internal.optionalParameter(
            "before",
            request.Before |> Option.map string
          )
          Internal.optionalParameter(
            "reactions_after",
            request.ReactionsAfter |> Option.map string
          )
        ]
      )

    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "GET"
        Target = target
        Body = ""
        Headers = []
        Decode = OrgThread.decode
      }
    )

  /// The JSON body one pushed message rides in its payload part: the
  /// client id, the body when there is one, the reply, the chosen link
  /// card, and the descriptions or the waveform its files brought.
  let pushBody(clientId: string<ClientId>, request: PushRequest) =
    let descriptions =
      request.ImageDescriptions
      |> List.map(fun description ->
        description
        |> Option.map Encode.string
        |> Option.defaultValue(Encode.Null()))

    let waveform =
      request.Voice
      |> Option.map(fun (_, waveform) ->
        Json.sequence(Commit.Voices.bars waveform, Encode.int))

    Json.object(
      List.concat [
        List.singleton("client_id", Encode.string(ClientIds.value clientId))

        request.Body
        |> Option.map(fun text -> List.singleton("body", Encode.string text))
        |> Option.defaultValue []

        request.ReplyTo
        |> Option.map(fun reply ->
          List.singleton("reply_to_id", Encode.int reply))
        |> Option.defaultValue []

        match request.Card with
        | FirstLink -> []
        | NoCard -> List.singleton("link_preview_url", Encode.Null())
        | CardOf url -> List.singleton("link_preview_url", Encode.string url)

        match request.Images with
        | [] -> []
        | _ ->
          List.singleton("image_descriptions", Json.sequence(descriptions, id))

        waveform
        |> Option.map(fun bars -> List.singleton("voice_waveform", bars))
        |> Option.defaultValue []
      ]
    )
    |> _.ToJsonString()

  let push(env, request: PushRequest) = asyncResult {
    let! body = request.Body |> Option.traverseResult MessageBodies.parse

    let! images = DevNull.Client.Core.Commit.CommitImages.parse request.Images

    let! voice =
      request.Voice
      |> Option.traverseResult(fun (voice, waveform) ->
        Commit.Voices.parse(voice.FileName, voice.Bytes)
        |> Result.map(fun staged -> staged, waveform))

    do!
      Commit.Voices.check(
        voice |> Option.map fst,
        body.IsSome,
        not images.IsEmpty
      )

    let json = pushBody(request.ClientId, request)

    let baseCall: Internal.SignedCall<Message> = {
      KeyFile = request.KeyFile
      Method = "POST"
      Target = path(request.Target, "/messages")
      Body = json
      Headers = []
      Decode = Message.decode
    }

    let files =
      List.concat [
        [ for image in images -> "images[]", image ]

        voice
        |> Option.map(fun (staged, _) -> List.singleton("voice", staged))
        |> Option.defaultValue []
      ]

    return!
      match files with
      | [] -> Internal.sendSigned(env, baseCall)
      | files ->
        Internal.sendSignedFiles(
          env,
          {
            KeyFile = baseCall.KeyFile
            Method = baseCall.Method
            Target = baseCall.Target
            Body = baseCall.Body
            PayloadName = "message.json"
            Files = files
            Decode = baseCall.Decode
          }
        )
  }

  let markRead(env, request: ReadRequest) =
    let body =
      Json.object(List.singleton("through", Encode.int request.Through))
      |> _.ToJsonString()

    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "PUT"
        Target = path(request.Target, "/read")
        Body = body
        Headers = []
        Decode = Internal.decodeUnit
      }
    )

  let typing(env, request: TargetRequest) =
    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "PUT"
        Target = path(request.Target, "/typing")
        Body = ""
        Headers = []
        Decode = Internal.decodeUnit
      }
    )

  /// Nudges the partner or the org: a small attention ping the other
  /// side sees the way they see typing.
  let ping(env, request: TargetRequest) =
    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "POST"
        Target = path(request.Target, "/ping")
        Body = ""
        Headers = []
        Decode = Internal.decodeUnit
      }
    )

  let stash(env, request: TargetRequest) =
    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "POST"
        Target = path(request.Target, "/archive")
        Body = ""
        Headers = []
        Decode = Internal.decodeUnit
      }
    )

  let unstash(env, request: TargetRequest) =
    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "DELETE"
        Target = path(request.Target, "/archive")
        Body = ""
        Headers = []
        Decode = Internal.decodeUnit
      }
    )

  let mute(env, request: MuteRequest) =
    let body =
      Json.object(
        List.singleton(
          "duration",
          Encode.string(MuteDurations.wire request.Duration)
        )
      )
      |> _.ToJsonString()

    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "PUT"
        Target = path(request.Target, "/mute")
        Body = body
        Headers = []
        Decode = ThreadMuteResult.decode
      }
    )

  let pin(env, request: PinRequest) =
    let body =
      Json.object(List.singleton("pinned", Encode.boolean request.Pinned))
      |> _.ToJsonString()

    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "PUT"
        Target = path(request.Target, "/pin")
        Body = body
        Headers = []
        Decode = PinResult.decode
      }
    )

  let merge(env, request: MergeRequest) =
    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "POST"
        Target = path(Partner request.Partner, "/merge")
        Body = ""
        Headers = []
        Decode = Internal.decodeUnit
      }
    )

  let drop(env, request: MergeRequest) =
    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "POST"
        Target = path(Partner request.Partner, "/drop")
        Body = ""
        Headers = []
        Decode = Internal.decodeUnit
      }
    )

  let reactionUsage(env, request: UsageRequest) =
    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "GET"
        Target = "/api/v1/remotes/reactions"
        Body = ""
        Headers = []
        Decode = ReactionUses.decode
      }
    )

  let react(env, request: ReactionRequest) =
    let body =
      Json.object(List.singleton("emoji", Encode.string request.Emoji))
      |> _.ToJsonString()

    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "POST"
        Target =
          "/api/v1/remotes/messages/" + string request.MessageId + "/reactions"
        Body = body
        Headers = []
        Decode = Reactions.decode
      }
    )

  let unreact(env, request: ReactionRequest) =
    let body =
      Json.object(List.singleton("emoji", Encode.string request.Emoji))
      |> _.ToJsonString()

    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "DELETE"
        Target =
          "/api/v1/remotes/messages/" + string request.MessageId + "/reactions"
        Body = body
        Headers = []
        Decode = Reactions.decode
      }
    )

  let linkPreview(env, request: LinkPreviewRequest) =
    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "GET"
        Target =
          "/api/v1/remotes/messages/"
          + string request.MessageId
          + "/link-preview"
        Body = ""
        Headers = []
        Decode = MessageLinkPreview.decode
      }
    )

  /// The most messages one org can hold pinned, as the server counts
  /// them.
  let pinCap = 25

  /// The server's own words at that cap.
  let pinCapMessage = "An org can pin up to 25 messages. Unpin one first."

  let pinMessage(env, request: MessagePinRequest) =
    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "PUT"
        Target = "/api/v1/remotes/messages/" + string request.MessageId + "/pin"
        Body = ""
        Headers = []
        Decode = MessagePinResult.decode
      }
    )

  let unpinMessage(env, request: MessagePinRequest) =
    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "DELETE"
        Target = "/api/v1/remotes/messages/" + string request.MessageId + "/pin"
        Body = ""
        Headers = []
        Decode = MessagePinResult.decode
      }
    )

  let candidates(env, request: CandidatesRequest) =
    let target =
      Internal.withQuery(
        "/api/v1/remotes/candidates",
        List.concat [
          Internal.optionalParameter("q", request.Search)
          Internal.optionalParameter("org", request.Org)

          request.For
          |> Option.map(fun forWhat ->
            List.singleton(
              "for",
              match forWhat with
              | ForRemote -> "remote"
              | ForOrg -> "org"
              | ForShare -> "share"
            ))
          |> Option.defaultValue []
        ]
      )

    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "GET"
        Target = target
        Body = ""
        Headers = []
        Decode = RemoteCandidates.decode
      }
    )

  let createOrg(env, request: CreateOrgRequest) =
    let body =
      Json.object(
        List.concat [
          List.singleton(
            "members",
            Json.sequence(request.Members, Encode.string)
          )

          request.Name
          |> Option.map(fun name -> List.singleton("name", Encode.string name))
          |> Option.defaultValue []
        ]
      )
      |> _.ToJsonString()

    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "POST"
        Target = "/api/v1/remotes/orgs"
        Body = body
        Headers = []
        Decode = CreatedOrg.decode
      }
    )

  let renameOrg(env, request: RenameOrgRequest) =
    let body =
      Json.object(
        List.singleton(
          "name",
          request.Name
          |> Option.map Encode.string
          |> Option.defaultValue(Encode.Null())
        )
      )
      |> _.ToJsonString()

    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "PUT"
        Target = "/api/v1/remotes/orgs/" + Uri.EscapeDataString request.OrgId
        Body = body
        Headers = []
        Decode = Internal.decodeUnit
      }
    )

  let addMembers(env, request: AddMembersRequest) =
    let body =
      Json.object [
        "members", Json.sequence(request.Members, Encode.string)
        "share_history", Encode.boolean request.ShareHistory
      ]
      |> _.ToJsonString()

    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "POST"
        Target =
          "/api/v1/remotes/orgs/"
          + Uri.EscapeDataString request.OrgId
          + "/members"
        Body = body
        Headers = []
        Decode = Internal.decodeUnit
      }
    )

  let setMemberRole(env, request: MemberRoleRequest) =
    let body =
      Json.object(
        List.singleton("role", Encode.string(OrgRoles.wire request.Role))
      )
      |> _.ToJsonString()

    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "PUT"
        Target =
          "/api/v1/remotes/orgs/"
          + Uri.EscapeDataString request.OrgId
          + "/members/"
          + Uri.EscapeDataString request.Member
        Body = body
        Headers = []
        Decode = Internal.decodeUnit
      }
    )

  let removeMember(env, request: RemoveMemberRequest) =
    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "DELETE"
        Target =
          "/api/v1/remotes/orgs/"
          + Uri.EscapeDataString request.OrgId
          + "/members/"
          + Uri.EscapeDataString request.Member
        Body = ""
        Headers = []
        Decode = Internal.decodeUnit
      }
    )

  let setEnabled(env, request: SettingsRequest) =
    let body =
      Json.object(List.singleton("enabled", Encode.boolean request.Enabled))
      |> _.ToJsonString()

    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "PUT"
        Target = "/api/v1/me/remotes"
        Body = body
        Headers = []
        Decode = Me.decode
      }
    )

  let setPreferences(env, request: PreferencesRequest) =
    let body =
      Json.object [
        "from", Encode.string(RemotesFroms.wire request.From)
        "pull_receipts", Encode.boolean request.PullReceipts
      ]
      |> _.ToJsonString()

    Internal.sendSigned(
      env,
      {
        KeyFile = request.KeyFile
        Method = "PUT"
        Target = "/api/v1/me/remote-preferences"
        Body = body
        Headers = []
        Decode = Me.decode
      }
    )
