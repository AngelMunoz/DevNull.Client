module DevNull.Client.UI.Tests.Fixtures

open System
open System.Collections.Concurrent
open System.IO
open System.Threading.Tasks
open Microsoft.Extensions.Logging.Abstractions
open DevNull.Client
open DevNull.Client.AttachmentSources
open DevNull.Client.Components.UserFlyout
open DevNull.Client.Core.Api
open DevNull.Client.Core.ApiTypes
open DevNull.Client.Core.Capabilities
open DevNull.Client.Core.Commit
open DevNull.Client.Core.Http
open DevNull.Client.DeviceAuth
open DevNull.Client.Env
open DevNull.Client.Errors
open DevNull.Client.ImageCache
open DevNull.Client.LastVisitStore
open DevNull.Client.Natives
open DevNull.Client.RecentSearchStore
open DevNull.Client.Profiles
open DevNull.Client.Remotes
open DevNull.Client.RouteStore
open DevNull.Client.SettingsStore
open DevNull.Client.SshKeys
open DevNull.Client.Stores
open DevNull.Client.Timeline
open DevNull.Client.UiClock
open DevNull.Client.Unread
open DevNull.Client.UserSettingsStore
open DevNull.Client.TranslationCache
open DevNull.Client.UI.Tests.Harness

/// The cache's file tier in memory: one dictionary the tests share across
/// cache instances, with a hook that ages one file as the disk's clock
/// would.
type MemoryFiles() =
  let store = ConcurrentDictionary<string, string * DateTime>()

  member _.Files: TranslationCache.Files = {
    Read =
      fun path -> async {
        match store.TryGetValue path with
        | true, held -> return Some held
        | false, _ -> return None
      }

    Keep =
      fun (path, json) -> async {
        return store[path] <- (json, DateTime.UtcNow)
      }

    Drop = fun path -> store.TryRemove path |> ignore
    List = fun () -> store.Keys |> Seq.toList
  }

  member _.Age(path: string, writtenAt: DateTime) =
    store[path] <- (fst store[path], writtenAt)

/// The canned clock: one fixed unix second for every request.
type FixedClock(epoch: int64) =

  interface IClock with
    member _.UnixNow() = epoch

type FixedNonceSource(hex: string) =

  interface INonceSource with
    member _.NewHex() = hex

type FixedPkceSource(verifier: string) =

  interface IPkceSource with
    member _.NewVerifier() = verifier

/// Bytes served for every commit image: one real 1x1 PNG. The camera
/// session decodes through Skia, so the payload must parse; the load
/// path is still exercised in full — decode, cache, hand-off, dispose.
let imageBytes: byte array =
  Convert.FromBase64String
    "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAAC0lEQVR42mNkYAAAAAYAAjCB0C8AAAAASUVORK5CYII="

/// One staged image with a true PNG, so both the sniffing parser and
/// the camera session's real decode accept it.
let stagedImage(name: string) : ImageAttachment = {
  FileName = name
  Bytes = imageBytes
}

/// An opaque 16x16 PNG so a staged report chip carries a visible
/// thumbnail, without changing the shared 1x1 fixture the composer and
/// camera tests decode.
let opaqueImageBytes: byte array =
  Convert.FromBase64String
    "iVBORw0KGgoAAAANSUhEUgAAABAAAAAQCAYAAAAf8/9hAAAAAXNSR0IArs4c6QAAAARnQU1BAACxjwv8YQUAAAAJcEhZcwAADsMAAA7DAcdvqGQAAAAdSURBVDhPY/CacPM/JZgBXYBUPGrAqAGjBgwWAwCyGLIf9MX24wAAAABJRU5ErkJggg=="

let opaqueStagedImage(name: string) : ImageAttachment = {
  FileName = name
  Bytes = opaqueImageBytes
}

/// The fake attachment sources: every answer is a property the test
/// sets before the composer asks.
type FakeAttachments() =
  member val PickResponse: ImageAttachment list = [] with get, set

  member val ClipboardImage: ImageAttachment option = None with get, set

  member val ClipboardText: string option = None with get, set

  interface IAttachmentSources with
    member this.PickFiles() = async { return this.PickResponse }

    member this.ReadClipboardImage() = async { return this.ClipboardImage }

    member this.ReadClipboardText() = async { return this.ClipboardText }

/// The fake profile worker: one canned answer, every username
/// recorded. A set gate holds every read until the test releases it,
/// so a waiting read can be caught mid-flight.
type FakeProfiles() =
  let asked = ResizeArray<string>()

  member val Details: ProfileDetails option = None with get, set

  // The per-username answers, when one test needs several kinds at
  // once; a username the map does not name takes the Details answer.
  member val ByUsername: Map<string, ProfileDetails option> =
    Map.empty with get, set

  member val Gate: TaskCompletionSource<unit> option = None with get, set

  member _.Asked = asked |> Seq.toList

  interface IProfiles with
    member this.Fetch(username: string) = async {
      asked.Add username

      match this.Gate with
      | Some gate -> do! gate.Task |> Async.AwaitTask
      | None -> ()

      return
        match Map.tryFind username this.ByUsername with
        | Some details -> details
        | None -> this.Details
    }

/// The one "type base64" line the fake key source offers and the fake
/// key lookup answers with.
let lookupKey = "ssh-ed25519 AAAAFakeKeyOfferedToTheLookup"

/// The fake ssh key source: one canned key the lookup claims, one
/// private path the tests set, every ask recorded.
type FakeSshKeys() =
  let asked = ResizeArray<string>()

  member val PrivatePath: string = "/tmp/devnull-test-id_ed25519" with get, set

  member _.Asked = asked |> Seq.toList

  interface ISshKeys with
    member _.Candidates() = [| lookupKey |]

    member this.PrivateKeyOf(keyId: string) =
      asked.Add keyId

      if keyId = lookupKey then Some this.PrivatePath else None

/// One http worker that records every request and answers through the
/// given handler; no test reaches the network. Byte downloads answer
/// through the given bytes handler; the default serves every commit
/// image and refuses anything else.
type FakeApi
  (
    handler: HttpRequest -> HttpResponse,
    ?bytes: string -> Result<byte array, TransportFailure>
  ) =
  let requests = ResizeArray<HttpRequest>()
  let byteRequests = ResizeArray<string>()

  // Pages poll in the background while tests read, so the log and its
  // readers share a lock.
  let gate = obj()

  let bytesHandler =
    bytes
    |> Option.defaultWith(fun () ->
      fun target ->
        if target.Contains "/commit-images/" then
          Ok imageBytes
        else
          Error(
            {
              Message = $"no canned bytes for {target}"
            }
            : TransportFailure
          ))

  new(body: string) =
    FakeApi(fun _ -> {
      Status = 200
      Headers = []
      Body = body
    })

  member _.Requests = lock gate (fun () -> requests |> Seq.toList)

  member _.ByteRequests = lock gate (fun () -> byteRequests |> Seq.toList)

  interface IHttp with
    member _.Send(request) = async {
      lock gate (fun () -> requests.Add request)
      return Ok(handler request)
    }

    member _.GetBytes(target: string) = async {
      lock gate (fun () -> byteRequests.Add target)
      return bytesHandler target
    }

/// A one-second 16 kHz mono WAV whose samples count up, so waveform
/// bars come out nonzero. The header is the canonical 44 bytes, which
/// is the offset the client's own sample reader skips.
let cannedWav: byte array =
  let samples = [| for value in 0..15999 -> int16(value % 3000) |]

  let payload = Array.zeroCreate(samples.Length * 2)

  for index, sample in Array.indexed samples do
    Buffer.BlockCopy(samples, index * 2, payload, index * 2, 2)

  [|
    yield! "RIFF"B
    yield! BitConverter.GetBytes(36 + payload.Length)
    yield! "WAVE"B
    yield! "fmt "B
    yield! BitConverter.GetBytes(16)
    yield! BitConverter.GetBytes(1us)
    yield! BitConverter.GetBytes(1us)
    yield! BitConverter.GetBytes(16000)
    yield! BitConverter.GetBytes(32000)
    yield! BitConverter.GetBytes(2us)
    yield! BitConverter.GetBytes(16us)
    yield! "data"B
    yield! BitConverter.GetBytes(payload.Length)
    yield! payload
  |]

/// The scheme registrar that always says yes: no test touches the OS.
type FakeRegistrar() =

  interface ISchemeRegistrar with
    member _.Register() = Ok()

/// A playback whose life the test drives: `Finish` fires `Ended` the
/// way a real speaker does when the last sample plays, and `MoveTo`
/// moves the position the way the pipeline would.
type FakePlayback(media: byte array, speed: float, volume: float) =
  let ended = Event<unit>()
  let mutable stopped = false
  let mutable at = TimeSpan.Zero
  let mutable loudness = volume

  /// The bytes the engine was asked to sound.
  member _.Media = media

  /// The speed the engine was asked to run at.
  member _.Speed = speed

  /// The volume the note started at.
  member _.Volume = volume

  /// The volume the note sounds at now, after the fader moved.
  member _.VolumeNow = loudness

  /// Whether the playback was stopped before its end.
  member _.Stopped = stopped

  /// Fires the ended event, on the thread the test chooses.
  member _.Finish() = ended.Trigger()

  /// Moves the playing position, for the clock and the fill.
  member _.MoveTo(position: TimeSpan) = at <- position

  /// Where the note stands now, the word the tests read.
  member _.Position = at

  interface IAudioPlayback with
    member _.Stop() = stopped <- true

    member _.SetVolume(volume: float) = loudness <- volume

    member _.Ended = ended.Publish

    member _.Position = at

    member _.Seek(to': TimeSpan) = at <- to'

/// A capture that always reads half-scale on the meter and hands back
/// the canned WAV when stopped.
type FakeCapture() =
  let mutable cancelled = false

  /// Whether the capture was cancelled without a stop.
  member _.Cancelled = cancelled

  interface IMicrophoneCapture with
    member _.Level() = 0.5

    member _.Stop() = async { return Ok cannedWav }

    member _.Cancel() = cancelled <- true

/// The headless system sounds: one counter per note the page asked the
/// operating system for. Nothing sounds anywhere.
type FakeSounds(?fail: bool) =
  let gate = obj()
  let notes = ResizeArray<unit>()

  /// How many notes were asked.
  member _.Notified = lock gate (fun () -> notes.Count)

  interface ISystemSounds with
    member _.Notify() =
      lock gate (fun () -> notes.Add()) |> ignore

      if defaultArg fail false then
        raise(InvalidOperationException "the sound failed")

/// The headless audio engine: every capture hands back the same canned
/// WAV, and every playback is a `FakePlayback` the test finishes. No
/// device is opened and nothing decodes: the engine takes the note's
/// bytes and always sounds them, unless a test arms its refusal. A
/// test that holds the opens freezes `StartCapture` until it releases.
type FakeAudio() =
  let gate = obj()
  let captures = ResizeArray<IMicrophoneCapture>()
  let playbacks = ResizeArray<FakePlayback>()
  let heldOpens = ResizeArray<TaskCompletionSource<unit>>()

  /// Whether the engine refuses every playback, to try the failed
  /// word.
  member val RefusePlay = false with get, set

  /// Whether each capture waits for its release before it opens.
  member val HoldOpens = false with get, set

  /// How many captures the engine opened.
  member _.Captures = lock gate (fun () -> captures.Count)

  /// Every playback asked of the engine, in order.
  member _.Playbacks = lock gate (fun () -> playbacks |> Seq.toList)

  /// The last capture the engine opened, for its cancelled word.
  member _.LastCapture =
    lock gate (fun () ->
      captures
      |> Seq.tryLast
      |> Option.map(fun capture -> capture :?> FakeCapture))

  /// Lets every held open land.
  member _.ReleaseOpens() =
    lock gate (fun () ->
      heldOpens |> Seq.iter(fun held -> held.SetResult())
      heldOpens.Clear())

  interface IAudioEngine with
    member this.StartCapture() = async {
      if this.HoldOpens then
        let held = TaskCompletionSource<unit>()

        lock gate (fun () -> heldOpens.Add held)

        do! Async.AwaitTask held.Task

      let capture = FakeCapture()

      lock gate (fun () -> captures.Add capture)

      return Ok capture
    }

    member this.Play(media, speed, volume) = async {
      if this.RefusePlay then
        return Error(AudioFailed "the engine refused to play")
      else
        let playback = FakePlayback(media, speed, volume)

        lock gate (fun () -> playbacks.Add playback)

        return Ok playback
    }

/// The headless browser: every opened URL is recorded and nothing
/// opens, so a click test asserts the URL instead of launching the
/// system browser on the developer's machine.
type FakeBrowser() =
  let opened = ResizeArray<string>()
  let gate = obj()

  /// Every URL asked of the opener, in order.
  member _.Opened: string list = lock gate (fun () -> opened |> Seq.toList)

  interface IBrowser with
    member _.Open(url: string) =
      lock gate (fun () -> opened.Add url)
      Ok()

/// The app environment over fakes: fixed workers and the given store.
type TestEnv
  (
    store: SessionStore,
    http: IHttp,
    ?settings: AppSettingsStore,
    ?attachments: FakeAttachments,
    ?lastVisit: LastVisitStore,
    ?recentSearches: RecentSearchStore,
    ?profiles: FakeProfiles,
    ?translations: TranslationCache,
    ?sshKeys: FakeSshKeys,
    ?audio: FakeAudio,
    ?sounds: FakeSounds,
    ?browser: FakeBrowser
  ) as this =

  let settingsStore =
    settings
    |> Option.defaultWith(fun () -> AppSettingsStore.create(None, ignore))

  let attachmentSources =
    attachments |> Option.defaultWith(fun () -> FakeAttachments())

  // The in-memory marker store: no test touches the marker file.
  let lastVisitStore =
    lastVisit
    |> Option.defaultWith(fun () ->
      LastVisitStore.createWith(Map.empty, ignore))

  // The in-memory recent searches: no test touches the recents file.
  let recentSearchStore =
    recentSearches
    |> Option.defaultWith(fun () ->
      RecentSearchStore.createWith(Map.empty, ignore))

  let profileWorker = profiles |> Option.defaultWith(fun () -> FakeProfiles())

  let keySource = sshKeys |> Option.defaultWith(fun () -> FakeSshKeys())

  let browserWorker = browser |> Option.defaultWith(fun () -> FakeBrowser())

  // The signature answers are fixed; every signed input is recorded,
  // so a test can assert which key file a post signed with.
  let signed = ResizeArray<SignRequest>()

  let signer = {
    new ISigner with
      member _.Sign(request: SignRequest) = async {
        signed.Add request
        return Ok "dGVzdC1zaWduYXR1cmU"
      }
  }

  let clock = FixedClock(1760000000L)
  let nonceSource = FixedNonceSource("00112233445566778899aabbccddeeff")

  let pkceSource =
    FixedPkceSource("dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk")

  /// A fast clock, so time-driven assertions tick in milliseconds.
  let uiClock = UiClockService.create(TimeSpan.FromSeconds 1.0)

  // A throw-away folder per suite run, so the disk tier never shares
  // state between tests.
  let imageCache =
    ImageCacheService.create(
      Path.Combine(
        Path.GetTempPath(),
        "devnull-imagecache-" + Guid.NewGuid().ToString("N")
      ),
      http.GetBytes,
      NullLogger.Instance
    )

  let unread =
    UnreadService.create(
      store,
      (fun () ->
        match store.SignedIn with
        | ValueSome current -> Me.get(this, { KeyFile = current.KeyFile })
        | ValueNone -> async { return Error(SignInFailed "signed out") }),
      NullLogger.Instance
    )

  let timeline = TimelineService.create()

  let routes = RouteStore.create()

  // The in-memory file tier: no test touches a disk.
  let translationCache =
    translations
    |> Option.defaultWith(fun () ->
      TranslationCache.createWith(
        "translations",
        MemoryFiles().Files,
        NullLogger.Instance
      ))

  let userSettings =
    UserSettingsStore.create {
      Session = store
      Fetch =
        (fun () ->
          match store.SignedIn with
          | ValueSome current ->
            Me.settings(this, { KeyFile = current.KeyFile })
          | ValueNone -> async { return Error(SignInFailed "signed out") })
      Log = NullLogger.Instance
      Dispatcher = Harness.ui
    }

  let remotes =
    RemotesStore.create(
      {
        Clock = clock
        NonceSource = nonceSource
        Signer = signer
        Http = http
        Dispatcher = Harness.ui
      },
      store,
      NullLogger.Instance
    )

  // The native services: only the audio and the sounds are fake-able,
  // and only when a test opts in. Without the engine the voice UI
  // stays hidden, exactly like a head with no engine.
  let natives = {
    Registrar = FakeRegistrar()
    Audio =
      audio
      |> Option.map(fun engine -> engine :> IAudioEngine)
      |> ValueOption.ofOption
    Sounds =
      sounds
      |> Option.map(fun head -> head :> ISystemSounds)
      |> ValueOption.ofOption
  }

  interface IProvideClock with
    member _.Clock = clock

  interface IProvideNonceSource with
    member _.NonceSource = nonceSource

  interface IProvideSigner with
    member _.Signer = signer

  interface IProvidePkceSource with
    member _.PkceSource = pkceSource

  /// The machine the tests sign in from.
  interface IProvideMachineName with
    member _.MachineName = "A test machine"

  interface IProvideHttp with
    member _.Http = http

  /// Every input the fake signer signed, in order.
  member _.SignedRequests = signed |> Seq.toList

  interface IProvideSession with
    member _.Session = store

  interface IProvideSettings with
    member _.Settings = settingsStore

  interface IProvideLogging with
    member _.LoggerFactory = NullLoggerFactory.Instance

  interface IProvideUnread with
    member _.Unread = unread

  interface IProvideUserSettings with
    member _.UserSettings = userSettings

  interface IProvideTranslations with
    member _.Translations = translationCache

  interface IProvideRemotes with
    member _.Remotes = remotes

  interface IProvideTimeline with
    member _.Timeline = timeline

  interface IProvideRoutes with
    member _.Routes = routes

  interface IProvideUiClock with
    member _.UiClock = uiClock

  interface IProvideImageCache with
    member _.ImageCache = imageCache

  interface IProvideAttachmentSources with
    member _.Attachments = attachmentSources

  interface IProvideLastVisit with
    member _.LastVisit = lastVisitStore

  interface IProvideRecentSearches with
    member _.RecentSearches = recentSearchStore

  interface IProvideProfiles with
    member _.Profiles = profileWorker

  interface IProvideSshKeys with
    member _.SshKeys = keySource

  interface IProvideDispatcher with
    member _.Dispatcher = Harness.ui

  interface IProvideNatives with
    member _.Natives = natives

  /// Every URL the headless browser was asked to open, in order.
  member _.OpenedUrls: string list = browserWorker.Opened

  interface IProvideBrowser with
    member _.Browser = browserWorker :> IBrowser

/// The fingerprint of the canned session's own device key, so the
/// devices list can name its own row.
let ownFingerprint = "SHA256:OwnDeviceFingerprint0123456789012345"

let sessionOf(username: string) : DeviceSession = {
  User = {
    Id = "018f4c1e-6f8a-7c3a-9b2d-5e6f7a8b9c0d"
    Handle = username
    Name = "The Octocat"
    AvatarUrl = None
  }
  DeviceFingerprint = ownFingerprint
  UnreadNotificationsCount = 3
  PasteisMode = true
  AutomaticTranslation = true
  TermsVersion = "20261001"
  TermsAccepted = Some true
  Remotes = None
  Organizations = []
}

let signedInStore() =
  SessionStore.create {
    Initial = Some(sessionOf "octocat")
    KeyFile = devicePrivateKeyPath
    Forget = ignore
    Dispatcher = Harness.ui
  }

/// A signed-in store whose viewer has pastéis mode off, so the pastel
/// controls must stay hidden everywhere.
let signedInStoreWithoutPasteis() =
  SessionStore.create {
    Initial =
      Some(
        {
          sessionOf "octocat" with
              PasteisMode = false
        }
      )
    KeyFile = devicePrivateKeyPath
    Forget = ignore
    Dispatcher = Harness.ui
  }

/// A signed-in store with a custom unread notification count, so the
/// badge assertions can use a count no canned commit carries.
let signedInStoreWithUnread(unread: int) =
  SessionStore.create {
    Initial =
      Some(
        {
          sessionOf "octocat" with
              UnreadNotificationsCount = unread
        }
      )
    KeyFile = devicePrivateKeyPath
    Forget = ignore
    Dispatcher = Harness.ui
  }

let signedOutStore() =
  SessionStore.create {
    Initial = None
    KeyFile = devicePrivateKeyPath
    Forget = ignore
    Dispatcher = Harness.ui
  }

/// A signed-in store whose account has not accepted the terms, so the
/// gate dialog stands over the app.
let signedInStoreWithoutTerms() =
  SessionStore.create {
    Initial =
      Some(
        {
          sessionOf "octocat" with
              TermsAccepted = Some false
        }
      )
    KeyFile = devicePrivateKeyPath
    Forget = ignore
    Dispatcher = Harness.ui
  }

/// A signed-in store whose stored session predates the terms state, so
/// nothing knows the answer yet and the gate must stay down.
let signedInStoreWithUnknownTerms() =
  SessionStore.create {
    Initial =
      Some(
        {
          sessionOf "octocat" with
              TermsAccepted = None
              TermsVersion = ""
        }
      )
    KeyFile = devicePrivateKeyPath
    Forget = ignore
    Dispatcher = Harness.ui
  }

/// One commit as the server returns it, with one author, one body, and
/// one image.
let commitJson =
  """{"id":"018f4c1e-6f8a-7c3a-9b2d-5e6f7a8b9c0d","short_hash":"b8b9c0d","body":"It was DNS.","body_segments":[],"preview_segments":null,"mentions":[],"parent_id":null,"quoted_commit_id":null,"html_url":"https://dev-null.sh/@octocat/018f4c1e-6f8a-7c3a-9b2d-5e6f7a8b9c0d","created_at":"2026-10-20T04:17:19Z","stars_count":7,"replies_count":3,"status":"approved","is_pinned":false,"pasteis_count":0,"starred":false,"author":{"id":"01a151db-7fee-727b-a7ce-c911a7556242","handle":"octocat","name":"The Octocat","avatar_url":null},"images":[{"id":"018f4c1e-img0-7c3a-9b2d-5e6f7a8b9c0d","width":1600,"height":900,"description":"a diagram","url":"https://dev-null.sh/commit-images/018f4c1e-img0-7c3a-9b2d-5e6f7a8b9c0d"}]}"""

/// A second commit for the next page of the log.
let secondCommitJson =
  """{"id":"018f4c1e-9999-7c3a-9b2d-5e6f7a8b9c0d","short_hash":"c0d1e2f","body":"Second commit.","body_segments":[],"preview_segments":null,"mentions":[],"parent_id":null,"quoted_commit_id":null,"html_url":"https://dev-null.sh/@octocat/018f4c1e-9999-7c3a-9b2d-5e6f7a8b9c0d","created_at":"2026-10-20T04:18:19Z","stars_count":0,"replies_count":0,"status":"approved","is_pinned":false,"pasteis_count":0,"starred":false,"author":{"id":"01a151db-7fee-727b-a7ce-c911a7556242","handle":"octocat","name":"The Octocat","avatar_url":null},"images":[]}"""

/// One commit whose highlighted shell block carries the escaped quotes
/// the server writes into the segment html.
let codeBlockCommitJson =
  commitJson.Replace(
    "\"body_segments\":[]",
    "\"body_segments\":[{\"type\":\"block\",\"language\":\"shell\",\"html\":\"<span>figlet &quot;HAVE A GREAT DAY GUYS&quot; | lolcat</span>\"}]"
  )

/// The same titled commit: the block names its file beside the
/// language, so the header shows the filename.
let titledCodeBlockCommitJson =
  codeBlockCommitJson.Replace(
    "{\"type\":\"block\",\"language\":\"shell\"",
    "{\"type\":\"block\",\"language\":\"shell\",\"filename\":\"fig.sh\""
  )

/// One commit whose prose carries a real hashtag.
let hashtagCommitJson =
  commitJson.Replace(
    "\"body_segments\":[]",
    "\"body_segments\":[{\"type\":\"text\",\"text\":\"Pair with #fsharp today.\"}]"
  )

/// One log page with the commit above and a cursor for the next page.
let logPageJson =
  sprintf
    "{\"data\":[%s],\"links\":{},\"meta\":{\"per_page\":20,\"next_cursor\":\"next\",\"prev_cursor\":null},\"log\":\"latest\",\"is_ranked\":false,\"new_commits_count\":null,\"suggestions\":[]}"
    commitJson

/// The second log page, answered to a cursor request.
let secondLogPageJson =
  sprintf
    "{\"data\":[%s],\"links\":{},\"meta\":{\"per_page\":20,\"next_cursor\":null,\"prev_cursor\":null},\"log\":\"latest\",\"is_ranked\":false,\"new_commits_count\":null,\"suggestions\":[]}"
    secondCommitJson

/// One empty log page: no items and no cursor.
let emptyLogPageJson =
  """{"data":[],"links":{},"meta":{"per_page":20,"next_cursor":null,"prev_cursor":null},"log":"latest","is_ranked":false,"suggestions":[]}"""

/// One successful response with the body.
let ok(body: string) : HttpResponse = {
  Status = 200
  Headers = []
  Body = body
}

/// One refusal with the server's own words.
let refused(status: int, message: string) : HttpResponse = {
  Status = status
  Headers = []
  Body = sprintf "{\"message\":\"%s\"}" message
}

/// The signed-in account, as GET /api/v1/me returns it.
let meJson =
  """{"data":{"id":"018f4c1e-6f8a-7c3a-9b2d-5e6f7a8b9c0d","handle":"octocat","name":"The Octocat","avatar_url":null,"bio":"Builds things.","company":"GitHub","location":"San Francisco","website":"https://example.test","github_url":"https://github.com/octocat","html_url":"https://dev-null.sh/@octocat","feed_url":"https://dev-null.sh/@octocat/feed.atom","created_at":"2026-01-01T00:00:00Z","commits_count":7,"followers_count":11,"following_count":13,"lane":3,"pasteis_mode":true,"pasteis_remaining":7,"pasteis_resets_at":"2026-10-27T00:00:00Z","pasteis_received":12,"preferred_lane":null,"automatic_lane":4,"sponsors_url":null,"github_synced_at":null,"terms_version":"20261001","terms_accepted_at":"2026-10-02T00:00:00Z","terms_accepted":true,"remotes":null},"unread_notifications_count":3}"""

/// The author of the canned commits, as a bare user.
let apiUserJson =
  """{"id":"018f4c1e-6f8a-7c3a-9b2d-5e6f7a8b9c0d","handle":"octocat","name":"The Octocat","avatar_url":null,"bio":"Builds things.","company":"GitHub","location":"San Francisco","website":"https://example.test","github_url":"https://github.com/octocat","html_url":"https://dev-null.sh/@octocat","feed_url":"https://dev-null.sh/@octocat/feed.atom","created_at":"2026-01-01T00:00:00Z","commits_count":7,"followers_count":11,"following_count":13,"lane":3}"""

/// One profile with the viewer's relation, as GET /api/v1/users/{username} returns it.
let profileJson =
  sprintf
    """{"data":%s,"is_following":false,"follows_you":true,"is_muting":false,"pasteis_received":7,"activity":null,"streaks":null,"achievements":null,"pinned_commit":null}"""
    apiUserJson

/// The same profile carrying its activity, streaks, and achievements.
let profileWithStatsJson =
  profileJson.Replace(
    "\"activity\":null,\"streaks\":null,\"achievements\":null",
    "\"activity\":{\"scale\":\"week\",\"buckets\":[{\"date\":\"2026-10-13\",\"count\":3},{\"date\":\"2026-10-14\",\"count\":5},{\"date\":\"2026-10-15\",\"count\":1}]},\"streaks\":{\"longest\":12,\"current\":3},\"achievements\":{\"level\":3,\"rank\":\"Wizard\",\"xp\":1234,\"next_level_xp\":2000,\"level_progress\":61,\"xp_breakdown\":{\"commits\":{\"count\":10,\"multiplier\":2,\"xp\":200},\"streak\":{\"count\":5,\"multiplier\":3,\"xp\":150},\"stars_received\":{\"count\":4,\"multiplier\":5,\"xp\":200},\"replies\":{\"count\":2,\"multiplier\":4,\"xp\":80},\"stars_given\":{\"count\":6,\"multiplier\":1,\"xp\":60},\"luddite\":{\"count\":1,\"multiplier\":2,\"xp\":20}},\"ranks\":[],\"badges\":[{\"id\":\"b1\",\"name\":\"First commit\",\"description\":\"You committed\",\"icon\":\"commit\",\"unlocked\":true,\"progress\":1,\"target\":1}]}"
  )

/// The account answers every fake serves: the shell's aside card asks
/// for the profile on every page, so every fake must answer with the
/// shape the real server sends — a wrong-shaped body here turns into
/// decode noise the tests never asserted on. /me stays unanswered: the
/// unread poll's failures are silent under the test logger, and a
/// canned answer would overwrite each test's own session values.
let accountAnswer(request: HttpRequest) : HttpResponse voption =
  if
    request.Target.StartsWith "/api/v1/users/"
    && request.Target.Contains "/commits"
  then
    ValueSome(
      ok(
        sprintf
          "{\"data\":[%s],\"links\":{},\"meta\":{\"per_page\":20,\"next_cursor\":null,\"prev_cursor\":null}}"
          commitJson
      )
    )
  elif request.Target.StartsWith "/api/v1/users/" then
    ValueSome(ok profileJson)
  else
    ValueNone

/// The api of the tests: log reads answer page one, then page two for
/// the cursor; a commit post answers the created commit. The bytes
/// handler of the worker is the caller's.
let logApiWithBytes(bytes: string -> Result<byte array, TransportFailure>) =
  FakeApi(
    (fun request ->
      if
        request.Method = "POST" && request.Target = "/api/cli/key-lookups"
      then
        ok(lookupKey + "\n")
      elif request.Method = "POST" && request.Target = "/api/cli/commits" then
        ok
          "Committed: https://dev-null.sh/@octocat/018f4c1e-9999-7c3a-9b2d-5e6f7a8b9c0d\n"
      elif request.Method = "POST" && request.Target = "/api/v1/commits" then
        ok(sprintf "{\"data\":%s}" commitJson)
      elif request.Target.Contains "cursor=next" then
        ok secondLogPageJson
      elif request.Target.StartsWith "/api/v1/log/" then
        ok logPageJson
      else
        (match accountAnswer request with
         | ValueSome answer -> answer
         | ValueNone -> ok "{}")),
    bytes
  )

/// The api of the tests: log reads answer page one, then page two for
/// the cursor; a commit post answers the created commit.
let logApi() = logApiWithBytes(fun _ -> Ok imageBytes)

/// The api of the code-block test: the boot log carries the commit whose
/// segment html holds the escaped quotes.
let codeBlockLogApi() =
  let page =
    sprintf
      "{\"data\":[%s],\"links\":{},\"meta\":{\"per_page\":20,\"next_cursor\":null,\"prev_cursor\":null},\"log\":\"latest\",\"is_ranked\":false,\"new_commits_count\":null,\"suggestions\":[]}"
      codeBlockCommitJson

  FakeApi(
    (fun request ->
      if request.Target.StartsWith "/api/v1/log/" then
        ok page
      else
        (match accountAnswer request with
         | ValueSome answer -> answer
         | ValueNone -> ok "{}")),
    (fun _ -> Ok imageBytes)
  )

/// The api of the titled code-block test: the boot log carries the
/// commit whose block names its file.
let titledCodeBlockLogApi() =
  let page =
    sprintf
      "{\"data\":[%s],\"links\":{},\"meta\":{\"per_page\":20,\"next_cursor\":null,\"prev_cursor\":null},\"log\":\"latest\",\"is_ranked\":false,\"new_commits_count\":null,\"suggestions\":[]}"
      titledCodeBlockCommitJson

  FakeApi(
    (fun request ->
      if request.Target.StartsWith "/api/v1/log/" then
        ok page
      else
        (match accountAnswer request with
         | ValueSome answer -> answer
         | ValueNone -> ok "{}")),
    (fun _ -> Ok imageBytes)
  )

/// The api of the hashtag capture: the boot log carries the commit
/// with the tag in its prose.
let hashtagLogApi() =
  let page =
    sprintf
      "{\"data\":[%s],\"links\":{},\"meta\":{\"per_page\":20,\"next_cursor\":null,\"prev_cursor\":null},\"log\":\"latest\",\"is_ranked\":false,\"new_commits_count\":null,\"suggestions\":[]}"
      hashtagCommitJson

  FakeApi(
    (fun request ->
      if request.Target.StartsWith "/api/v1/log/" then
        ok page
      else
        (match accountAnswer request with
         | ValueSome answer -> answer
         | ValueNone -> ok "{}")),
    (fun _ -> Ok imageBytes)
  )

/// A commit authored by the signed-in viewer: the star can only ever
/// be the count, never the toggle, because the server refuses a star
/// on one's own commit.
let ownCommitJson =
  commitJson
    .Replace(
      "018f4c1e-6f8a-7c3a-9b2d-5e6f7a8b9c0d",
      "018f4c1e-0aa0-7c3a-9b2d-5e6f7a8b9c0d"
    )
    .Replace("\"short_hash\":\"b8b9c0d\"", "\"short_hash\":\"0aa0c0d\"")
    .Replace("\"body\":\"It was DNS.\"", "\"body\":\"My own commit.\"")
    .Replace(
      "\"author\":{\"id\":\"01a151db-7fee-727b-a7ce-c911a7556242\"",
      "\"author\":{\"id\":\"018f4c1e-6f8a-7c3a-9b2d-5e6f7a8b9c0d\""
    )

/// The log of both directions: the viewer's own commit beside someone
/// else's, so the star affordances can differ on one screen.
/// The log of both directions: the viewer's own commit beside someone
/// else's, so the star affordances can differ on one screen.
let ownLogJson =
  sprintf
    "{\"data\":[%s,%s],\"links\":{},\"meta\":{\"per_page\":20,\"next_cursor\":null,\"prev_cursor\":null},\"log\":\"latest\",\"is_ranked\":false,\"new_commits_count\":null,\"suggestions\":[]}"
    ownCommitJson
    commitJson

let ownLogApi() =
  FakeApi(
    (fun request ->
      if
        request.Method = "POST" && request.Target = "/api/cli/key-lookups"
      then
        ok(lookupKey + "\n")
      elif request.Target.StartsWith "/api/v1/log/" then
        ok ownLogJson
      else
        (match accountAnswer request with
         | ValueSome answer -> answer
         | ValueNone -> ok "{}")),
    (fun _ -> Ok imageBytes)
  )

/// The thread of the viewer's own commit, as its page shows it: the
/// audience carries no one besides the author.
let ownThreadPageJson =
  sprintf
    "{\"data\":%s,\"ancestors\":[],\"reply_participants\":[]}"
    ownCommitJson

/// The api of the undo tests: the log carries the viewer's own commit,
/// its thread answers, the delete answers with nothing, and the
/// restoration answers with the commit back.
let undoApi() =
  FakeApi(fun request ->
    if
      request.Method = "DELETE"
      && request.Target.StartsWith "/api/v1/commits/018f4c1e-0aa0"
    then
      ok ""
    elif request.Method = "POST" && request.Target.EndsWith "/restoration" then
      ok(sprintf "{\"data\":%s}" ownCommitJson)
    elif request.Target.Contains "/replies" then
      ok
        "{\"data\":[],\"links\":{},\"meta\":{\"per_page\":20,\"next_cursor\":null,\"prev_cursor\":null}}"
    elif
      request.Target.StartsWith
        "/api/v1/commits/018f4c1e-0aa0-7c3a-9b2d-5e6f7a8b9c0d"
    then
      ok ownThreadPageJson
    elif request.Target.StartsWith "/api/v1/log/" then
      ok ownLogJson
    else
      (match accountAnswer request with
       | ValueSome answer -> answer
       | ValueNone -> ok "{}"))

/// A reply to the first commit, for the thread page.
let replyJson =
  """{"id":"018f4c1e-7777-7c3a-9b2d-5e6f7a8b9c0d","short_hash":"d1e2f3a","body":"A reply.","body_segments":[],"preview_segments":null,"mentions":[],"parent_id":"018f4c1e-6f8a-7c3a-9b2d-5e6f7a8b9c0d","quoted_commit_id":null,"html_url":"https://dev-null.sh/@octocat/018f4c1e-7777-7c3a-9b2d-5e6f7a8b9c0d","created_at":"2026-10-20T04:19:19Z","stars_count":0,"replies_count":0,"status":"approved","is_pinned":false,"pasteis_count":0,"starred":false,"author":{"id":"01a151db-7fee-727b-a7ce-c911a7556242","handle":"octocat","name":"The Octocat","avatar_url":null},"images":[]}"""

/// The people the parent's mentions reached, minus the viewer and its
/// author: the audience a reply may choose from.
let participantRowsJson =
  """{"id":"01a15638-1111-733c-89b3-373a1a0c538a","handle":"mona"},{"id":"01a15638-2222-733c-89b3-373a1a0c538a","handle":"hubot"}"""

/// The thread envelope of GET /api/v1/commits/{commit}.
let threadPageJson =
  sprintf
    "{\"data\":%s,\"ancestors\":[],\"reply_participants\":[%s]}"
    commitJson
    participantRowsJson

/// The replies page of the thread.
let repliesPageJson =
  sprintf
    "{\"data\":[%s],\"links\":{},\"meta\":{\"per_page\":20,\"next_cursor\":null,\"prev_cursor\":null}}"
    replyJson

/// The pastel result of POST /api/v1/commits/{commit}/pasteis.
let pastelJson =
  sprintf
    "{\"data\":%s,\"pasteis_remaining\":6,\"pasteis_resets_at\":\"2026-10-27T00:00:00Z\",\"author_pasteis_received\":1}"
    commitJson

/// One stargazer for the star-list tests: named by the handle its
/// row carries, so the dialog's row and the profile it opens meet.
let stargazerJson =
  """{"id":"01a15638-aaaa-733c-89b3-373a1a0c538a","handle":"kai","name":"Kai","avatar_url":null,"bio":null,"lane":null}"""

/// A second stargazer, for the cursor page of the star list.
let stargazerTwoJson =
  """{"id":"01a15638-bbbb-733c-89b3-373a1a0c538a","handle":"mona","name":"Mona","avatar_url":null,"bio":null,"lane":null}"""

/// The star list's first page, with no next cursor.
let starsPageOneJson =
  sprintf
    "{\"data\":[%s],\"links\":{},\"meta\":{\"per_page\":20,\"next_cursor\":null,\"prev_cursor\":null}}"
    stargazerJson

/// The star list's first page, with a next cursor.
let starsPageNextJson =
  sprintf
    "{\"data\":[%s],\"links\":{},\"meta\":{\"per_page\":20,\"next_cursor\":\"next\",\"prev_cursor\":null}}"
    stargazerJson

/// The star list's second page, with no next cursor.
let starsPageTwoJson =
  sprintf
    "{\"data\":[%s],\"links\":{},\"meta\":{\"per_page\":20,\"next_cursor\":null,\"prev_cursor\":null}}"
    stargazerTwoJson

/// The api of the stargazers tests: the log carries the viewer's own
/// commit beside someone else's, both threads answer, and the star
/// list answers from the test's own cans. A refusal in place of the
/// first page proves the dialog's error words.
let starsThreadApi(first: HttpResponse, second: string option) =
  FakeApi(fun request ->
    if request.Target.StartsWith "/api/v1/log/" then
      ok ownLogJson
    elif request.Target.Contains "/stars?cursor=next" then
      ok(second |> Option.defaultValue starsPageTwoJson)
    elif request.Method = "GET" && request.Target.Contains "/stars" then
      first
    elif request.Target.Contains "/replies" then
      ok
        "{\"data\":[],\"links\":{},\"meta\":{\"per_page\":20,\"next_cursor\":null,\"prev_cursor\":null}}"
    elif request.Target.Contains "/related" then
      ok "{\"data\":[]}"
    elif
      request.Target.StartsWith
        "/api/v1/commits/018f4c1e-0aa0-7c3a-9b2d-5e6f7a8b9c0d"
    then
      ok ownThreadPageJson
    elif
      request.Target.StartsWith
        "/api/v1/commits/018f4c1e-6f8a-7c3a-9b2d-5e6f7a8b9c0d"
    then
      ok threadPageJson
    else
      (match accountAnswer request with
       | ValueSome answer -> answer
       | ValueNone -> ok "{}"))

/// The api of the thread tests: the log feeds the boot, the commit,
/// its replies, the pastel, and the reply post all answer from cans.
let threadApi() =
  FakeApi(fun request ->
    if request.Target.StartsWith "/api/v1/log/" then
      ok logPageJson
    elif request.Method = "POST" && request.Target = "/api/v1/commits" then
      ok(sprintf "{\"data\":%s}" replyJson)
    elif
      request.Method = "POST"
      && request.Target =
        "/api/v1/commits/018f4c1e-6f8a-7c3a-9b2d-5e6f7a8b9c0d/pasteis"
    then
      ok pastelJson
    elif
      request.Method = "GET"
      && request.Target.StartsWith(
        "/api/v1/commits/018f4c1e-6f8a-7c3a-9b2d-5e6f7a8b9c0d/replies"
      )
    then
      ok repliesPageJson
    elif
      request.Target.StartsWith
        "/api/v1/commits/018f4c1e-6f8a-7c3a-9b2d-5e6f7a8b9c0d"
    then
      ok threadPageJson
    else
      (match accountAnswer request with
       | ValueSome answer -> answer
       | ValueNone -> ok "{}"))

/// The viewer's own commit with its pin on, as the pin's answer and
/// the profile's pinned slot carry it.
let pinnedOwnCommitJson =
  ownCommitJson.Replace("\"is_pinned\":false", "\"is_pinned\":true")

/// The profile answer carrying the pinned commit above the feed.
let pinnedProfileJson =
  profileJson.Replace(
    "\"pinned_commit\":null",
    sprintf "\"pinned_commit\":%s" pinnedOwnCommitJson
  )

/// One commits page of one node.
let commitsPageOf(node: string) : string =
  sprintf
    "{\"data\":[%s],\"links\":{},\"meta\":{\"per_page\":20,\"next_cursor\":null,\"prev_cursor\":null}}"
    node

/// The api of the pin tests: one pin rides the server or it does not,
/// and every answer follows that one bit — the pin's calls, the
/// profile's slot, and the commits list, which keeps the pinned commit
/// out of itself.
let pinApi(startingPinned: bool) =
  let pins = ResizeArray<string>()

  if startingPinned then
    pins.Add "seeded"

  FakeApi(fun request ->
    if
      request.Method = "PUT"
      && request.Target =
        "/api/v1/commits/018f4c1e-0aa0-7c3a-9b2d-5e6f7a8b9c0d/pin"
    then
      pins.Add request.Target

      ok(sprintf "{\"data\":%s}" pinnedOwnCommitJson)
    elif
      request.Method = "DELETE"
      && request.Target =
        "/api/v1/commits/018f4c1e-0aa0-7c3a-9b2d-5e6f7a8b9c0d/pin"
    then
      pins.Clear()

      ok(sprintf "{\"data\":%s}" ownCommitJson)
    elif request.Target = "/api/v1/users/octocat" then
      if pins.Count = 0 then
        ok profileJson
      else
        ok pinnedProfileJson
    elif
      request.Target.StartsWith "/api/v1/users/octocat/commits"
      && not(request.Target.Contains "replies=1")
    then
      if pins.Count = 0 then
        ok(commitsPageOf ownCommitJson)
      else
        ok(commitsPageOf "")
    elif request.Target.StartsWith "/api/v1/log/" then
      ok ownLogJson
    elif
      request.Target.StartsWith
        "/api/v1/commits/018f4c1e-0aa0-7c3a-9b2d-5e6f7a8b9c0d/replies"
    then
      ok
        "{\"data\":[],\"links\":{},\"meta\":{\"per_page\":20,\"next_cursor\":null,\"prev_cursor\":null}}"
    elif
      request.Target.StartsWith
        "/api/v1/commits/018f4c1e-0aa0-7c3a-9b2d-5e6f7a8b9c0d/related"
    then
      ok "{\"data\":[]}"
    elif
      request.Target.StartsWith
        "/api/v1/commits/018f4c1e-0aa0-7c3a-9b2d-5e6f7a8b9c0d"
    then
      ok ownThreadPageJson
    else
      (match accountAnswer request with
       | ValueSome answer -> answer
       | ValueNone -> ok "{}"))

/// The api of the related-commits tests: the thread of the canned
/// commit answers with a chosen related list.
let relatedApi(related: string) =
  FakeApi(fun request ->
    if request.Target.StartsWith "/api/v1/log/" then
      ok logPageJson
    elif
      request.Target.StartsWith
        "/api/v1/commits/018f4c1e-6f8a-7c3a-9b2d-5e6f7a8b9c0d/related"
    then
      ok(sprintf "{\"data\":[%s]}" related)
    elif request.Target.Contains "/replies" then
      ok
        "{\"data\":[],\"links\":{},\"meta\":{\"per_page\":20,\"next_cursor\":null,\"prev_cursor\":null}}"
    elif
      request.Target.StartsWith
        "/api/v1/commits/018f4c1e-6f8a-7c3a-9b2d-5e6f7a8b9c0d"
    then
      ok threadPageJson
    else
      (match accountAnswer request with
       | ValueSome answer -> answer
       | ValueNone -> ok "{}"))

/// The profiles a search finds, as GET /api/v1/search/profiles answers:
/// the people and the organizations beside them.
let searchProfilesJson =
  """{"users":[{"id":"01a15638-ae71-733c-89b3-373a1a0c538a","handle":"kai-kou","name":"kai kou","avatar_url":null,"bio":"Writes about Rails.","lane":3,"is_followed":false,"follows_you":false}],"organizations":[{"handle":"acme","name":"Acme","avatar_url":null,"bio":"Ships everything.","website":"https://acme.example","github_url":"https://github.com/acme","html_url":"https://dev-null.sh/org/acme","lane":null,"followers_count":12,"is_followed":true},{"handle":"void","name":"Void Collective","avatar_url":null,"bio":null,"website":null,"github_url":null,"html_url":null,"lane":null,"is_followed":false}]}"""

/// The organization page a search result opens, as GET
/// /api/v1/organizations/acme answers it.
let searchOrgJson =
  """{"data":{"handle":"acme","name":"Acme","avatar_url":null,"bio":"Ships everything, eventually.","location":"The moon","website":"https://acme.example","github_url":"https://github.com/acme","html_url":"https://dev-null.sh/org/acme"}}"""

/// The api of the search tests: profiles and commits answer their
/// searches, the slow-down flag answers both searches with the
/// server's own refusal, and the empty flag answers both with nothing.
let searchApi(slowDown: bool, empty: bool) =
  FakeApi(fun request ->
    if request.Target.StartsWith "/api/v1/search/profiles" then
      if slowDown then
        refused(429, "Slow down: too many searches. Give it a few seconds.")
      elif empty then
        ok """{"users":[],"organizations":[]}"""
      else
        ok searchProfilesJson
    elif request.Target.StartsWith "/api/v1/organizations/acme/mentions" then
      ok
        "{\"data\":[],\"links\":{},\"meta\":{\"per_page\":20,\"next_cursor\":null,\"prev_cursor\":null}}"
    elif request.Target.StartsWith "/api/v1/organizations/acme" then
      ok searchOrgJson
    elif request.Target.StartsWith "/api/v1/search/commits" then
      if slowDown then
        refused(429, "Slow down: too many searches. Give it a few seconds.")
      elif empty then
        ok """{"data":[]}"""
      else
        ok(sprintf "{\"data\":[%s]}" commitJson)
    elif request.Target.StartsWith "/api/v1/log/" then
      ok logPageJson
    elif request.Target.Contains "/replies" then
      ok
        "{\"data\":[],\"links\":{},\"meta\":{\"per_page\":20,\"next_cursor\":null,\"prev_cursor\":null}}"
    elif request.Target.StartsWith "/api/v1/commits/" then
      ok threadPageJson
    else
      (match accountAnswer request with
       | ValueSome answer -> answer
       | ValueNone -> ok "{}"))

/// The reply a landed post stores: the words the composer typed, as
/// the server would echo them.
let landedReplyJson =
  """{"id":"018f4c1e-aaaa-7c3a-9b2d-5e6f7a8b9c0d","short_hash":"f1e2d3c","body":"Fresh from the thread test","body_segments":[],"preview_segments":null,"mentions":[],"parent_id":"018f4c1e-6f8a-7c3a-9b2d-5e6f7a8b9c0d","quoted_commit_id":null,"html_url":"https://dev-null.sh/@octocat/018f4c1e-aaaa-7c3a-9b2d-5e6f7a8b9c0d","created_at":"2026-10-20T04:30:19Z","stars_count":0,"replies_count":0,"status":"approved","is_pinned":false,"pasteis_count":0,"starred":false,"author":{"id":"01a151db-7fee-727b-a7ce-c911a7556242","handle":"octocat","name":"The Octocat","avatar_url":null},"images":[]}"""

/// The replies page once the reply landed: the canned reply plus the
/// fresh one, the page the reload reads.
let landedRepliesPageJson =
  sprintf
    "{\"data\":[%s,%s],\"links\":{},\"meta\":{\"per_page\":20,\"next_cursor\":null,\"prev_cursor\":null}}"
    replyJson
    landedReplyJson

/// The api of the landed-reply test: the thread answers from cans the
/// way the thread api does, but the replies endpoint answers the plain
/// page until the reply post lands, then the page that carries the
/// posted reply — the page the reload must read.
let replyingThreadApi() =
  let posts = ResizeArray<string>()

  FakeApi(fun request ->
    if request.Target.StartsWith "/api/v1/log/" then
      ok logPageJson
    elif request.Method = "POST" && request.Target = "/api/v1/commits" then
      posts.Add request.Target

      ok(sprintf "{\"data\":%s}" landedReplyJson)
    elif
      request.Method = "GET"
      && request.Target.StartsWith(
        "/api/v1/commits/018f4c1e-6f8a-7c3a-9b2d-5e6f7a8b9c0d/replies"
      )
    then
      if posts.Count > 0 then
        ok landedRepliesPageJson
      else
        ok repliesPageJson
    elif
      request.Target.StartsWith
        "/api/v1/commits/018f4c1e-6f8a-7c3a-9b2d-5e6f7a8b9c0d"
    then
      ok threadPageJson
    else
      (match accountAnswer request with
       | ValueSome answer -> answer
       | ValueNone -> ok "{}"))

/// The api of the terms test: the boot log answers, and the terms
/// acceptance answers with the accepted account.
let termsApi() =
  FakeApi(fun request ->
    if request.Method = "PUT" && request.Target = "/api/v1/me/terms" then
      ok meJson
    elif request.Target.StartsWith "/api/v1/log/" then
      ok logPageJson
    else
      (match accountAnswer request with
       | ValueSome answer -> answer
       | ValueNone -> ok "{}"))

/// The account's approved devices, as GET /api/v1/me/devices lists
/// them: this app's own key beside an older laptop.
let devicesJson =
  sprintf
    """{"data":[{"id":"018f4c1e-dev1-7c3a-9b2d-5e6f7a8b9c0d","name":"A Mac laptop","app_name":"DevNull Client","fingerprint":"SHA256:AnotherDeviceFingerprint0123456789012","approved_at":"2026-09-01T00:00:00Z","last_used_at":null},{"id":"018f4c1e-dev0-7c3a-9b2d-5e6f7a8b9c0d","name":"This Fedora desktop","app_name":"DevNull Client","fingerprint":"%s","approved_at":"2026-10-01T00:00:00Z","last_used_at":"2026-10-28T00:00:00Z"}]}"""
    ownFingerprint

/// A long app name that stays inside the wire cap and wraps in the
/// devices column.
let longAppName =
  "DevNull Client with a long descriptive name that cannot fit on one line inside the devices column"

/// The account's approved devices where the laptop row names a long app.
let longAppNameDevicesJson =
  sprintf
    """{"data":[{"id":"018f4c1e-dev0-7c3a-9b2d-5e6f7a8b9c0d","name":"This Fedora desktop","app_name":null,"fingerprint":"%s","approved_at":"2026-10-01T00:00:00Z","last_used_at":"2026-10-28T00:00:00Z"},{"id":"018f4c1e-dev1-7c3a-9b2d-5e6f7a8b9c0d","name":"A Mac laptop","app_name":"%s","fingerprint":"SHA256:AnotherDeviceFingerprint0123456789012","approved_at":"2026-09-01T00:00:00Z","last_used_at":null}]}"""
    ownFingerprint
    longAppName

/// The api of the devices tests: the settings boot answers the account
/// and the device list, and a revoke answers with nothing.
let devicesApi() =
  FakeApi(fun request ->
    if request.Method = "GET" && request.Target = "/api/v1/me/devices" then
      ok devicesJson
    elif
      request.Method = "DELETE"
      && request.Target.StartsWith "/api/v1/me/devices/"
    then
      ok ""
    elif request.Target = "/api/v1/me" then
      ok meJson
    elif request.Target.StartsWith "/api/v1/log/" then
      ok logPageJson
    else
      (match accountAnswer request with
       | ValueSome answer -> answer
       | ValueNone -> ok "{}"))

/// The api of the long app-name state: the laptop row names an app
/// that wraps inside the devices column.
let longAppNameDevicesApi() =
  FakeApi(fun request ->
    if request.Method = "GET" && request.Target = "/api/v1/me/devices" then
      ok longAppNameDevicesJson
    elif request.Target = "/api/v1/me" then
      ok meJson
    elif request.Target.StartsWith "/api/v1/log/" then
      ok logPageJson
    else
      (match accountAnswer request with
       | ValueSome answer -> answer
       | ValueNone -> ok "{}"))

/// The api of the empty devices state: the account and log answer,
/// and the list carries no devices.
let emptyDevicesApi() =
  FakeApi(fun request ->
    if request.Method = "GET" && request.Target = "/api/v1/me/devices" then
      ok """{"data":[]}"""
    elif request.Target = "/api/v1/me" then
      ok meJson
    elif request.Target.StartsWith "/api/v1/log/" then
      ok logPageJson
    else
      (match accountAnswer request with
       | ValueSome answer -> answer
       | ValueNone -> ok "{}"))

/// The api of the empty-log test.
let emptyLogApi() =
  FakeApi(fun request ->
    match accountAnswer request with
    | ValueSome answer -> answer
    | ValueNone -> ok emptyLogPageJson)

/// One commit pinned to a fixed 2020 date, so its day label is stable
/// for decades: "Fri, Apr 3" and "Wed, Apr 1".
let datedCommitJson(id: string, hash: string, body: string, date: string) =
  commitJson
    .Replace(
      "\"id\":\"018f4c1e-6f8a-7c3a-9b2d-5e6f7a8b9c0d\"",
      $"\"id\":\"{id}\""
    )
    .Replace("\"short_hash\":\"b8b9c0d\"", $"\"short_hash\":\"{hash}\"")
    .Replace("\"body\":\"It was DNS.\"", $"\"body\":\"{body}\"")
    .Replace(
      "\"created_at\":\"2026-10-20T04:17:19Z\"",
      $"\"created_at\":\"{date}\""
    )

/// The api of the day-separator test: two commits on two fixed days.
let twoDaysLogApi() =
  let twoDays =
    sprintf
      "{\"data\":[%s,%s],\"links\":{},\"meta\":{\"per_page\":20,\"next_cursor\":null,\"prev_cursor\":null},\"log\":\"latest\",\"is_ranked\":false,\"new_commits_count\":null,\"suggestions\":[]}"
      (datedCommitJson(
        "0a0a0a0a-0000-0000-0000-000000000001",
        "aaa1111",
        "First landing.",
        "2020-04-03T12:00:00Z"
      ))
      (datedCommitJson(
        "0a0a0a0a-0000-0000-0000-000000000002",
        "bbb2222",
        "The week before.",
        "2020-04-01T12:00:00Z"
      ))

  FakeApi(fun request ->
    if request.Target.StartsWith "/api/v1/log/" then
      ok twoDays
    else
      (match accountAnswer request with
       | ValueSome answer -> answer
       | ValueNone -> ok "{}"))

/// The signed-in session of the canned user.
let signedInSession() = {
  Session = sessionOf "octocat"
  KeyFile = devicePrivateKeyPath
}

/// One late commit older than the head but never loaded: the catch-up
/// poll merges it in place.
let lateCommitJson =
  datedCommitJson(
    "0a0a0a0a-0000-0000-0000-000000000000",
    "zzz9999",
    "A late commit.",
    "2020-04-02T12:00:00Z"
  )

/// A poll page carrying only the late commit, with no news count.
let latePageJson =
  sprintf
    "{\"data\":[%s],\"links\":{},\"meta\":{\"per_page\":20,\"next_cursor\":null,\"prev_cursor\":null},\"log\":\"latest\",\"is_ranked\":false,\"new_commits_count\":null,\"suggestions\":[]}"
    lateCommitJson

/// The api of the catch-up capture: the boot log already holds the
/// head and the late commit in place.
let catchUpLogApi() =
  let page =
    sprintf
      "{\"data\":[%s,%s],\"links\":{},\"meta\":{\"per_page\":20,\"next_cursor\":null,\"prev_cursor\":null},\"log\":\"latest\",\"is_ranked\":false,\"new_commits_count\":null,\"suggestions\":[]}"
      (datedCommitJson(
        "0a0a0a0a-0000-0000-0000-000000000001",
        "aaa1111",
        "First landing.",
        "2020-04-03T12:00:00Z"
      ))
      lateCommitJson

  FakeApi(fun request ->
    if request.Target.StartsWith "/api/v1/log/" then
      ok page
    else
      (match accountAnswer request with
       | ValueSome answer -> answer
       | ValueNone -> ok "{}"))

/// One log page carrying a single commit newer than the head.
let newerPageJson =
  sprintf
    "{\"data\":[%s],\"links\":{},\"meta\":{\"per_page\":20,\"next_cursor\":null,\"prev_cursor\":null},\"log\":\"latest\",\"is_ranked\":false,\"new_commits_count\":1,\"suggestions\":[]}"
    (datedCommitJson(
      "0a0a0a0a-0000-0000-0000-000000000003",
      "ccc3333",
      "A newer commit.",
      "2020-04-04T12:00:00Z"
    ))

/// One ranked page: is_ranked true and the days interleaved by rank,
/// the way Trending orders commits.
let rankedLogPageJson =
  sprintf
    "{\"data\":[%s,%s,%s],\"links\":{},\"meta\":{\"per_page\":20,\"next_cursor\":null,\"prev_cursor\":null},\"log\":\"trending\",\"is_ranked\":true,\"new_commits_count\":null,\"suggestions\":[]}"
    (datedCommitJson(
      "0a0a0a0a-0000-0000-0000-000000000011",
      "ttt1111",
      "Ranked one.",
      "2020-04-03T12:00:00Z"
    ))
    (datedCommitJson(
      "0a0a0a0a-0000-0000-0000-000000000012",
      "yyy2222",
      "Ranked two.",
      "2020-04-01T12:00:00Z"
    ))
    (datedCommitJson(
      "0a0a0a0a-0000-0000-0000-000000000013",
      "ttt3333",
      "Ranked three.",
      "2020-04-03T13:00:00Z"
    ))

/// A log page of N distinct commits, so the virtualized feed overflows
/// the viewport plus its cache band and recycles rows while scrolling.
let manyCardsPageJson(cardCount: int) : string =
  let card index =
    commitJson
      .Replace(
        "\"id\":\"018f4c1e-6f8a-7c3a-9b2d-5e6f7a8b9c0d\"",
        $"\"id\":\"018f4c1e-6f8a-7c3a-9b2d-{index:D4}\""
      )
      .Replace(
        "\"short_hash\":\"b8b9c0d\"",
        $"\"short_hash\":\"card{index:D2}\""
      )
      .Replace("\"body\":\"It was DNS.\"", $"\"body\":\"Card {index}.\"")

  sprintf
    "{\"data\":[%s],\"links\":{},\"meta\":{\"per_page\":20,\"next_cursor\":null,\"prev_cursor\":null},\"log\":\"latest\",\"is_ranked\":false,\"suggestions\":[]}"
    (String.concat "," [ for index in 1..cardCount -> card index ])

/// The api of the recycle test: every log read answers the many-cards
/// page.
let manyCardsApi() =
  FakeApi(fun request ->
    if request.Target.StartsWith "/api/v1/log/" then
      ok(manyCardsPageJson 6)
    else
      (match accountAnswer request with
       | ValueSome answer -> answer
       | ValueNone -> ok "{}"))

/// The api of the long recycle test: a feed long enough to virtualize.
let longCardsApi() =
  FakeApi(fun request ->
    if request.Target.StartsWith "/api/v1/log/" then
      ok(manyCardsPageJson 20)
    else
      (match accountAnswer request with
       | ValueSome answer -> answer
       | ValueNone -> ok "{}"))

/// One commit by another user, so a stranger's newer commit can sit
/// above the viewer's own.
let strangerCommitJson(id: string, hash: string, body: string, date: string) =
  datedCommitJson(id, hash, body, date)
    .Replace(
      "\"id\":\"01a151db-7fee-727b-a7ce-c911a7556242\"",
      "\"id\":\"01a151db-7fee-727b-a7ce-c911a7556243\""
    )
    .Replace("\"handle\":\"octocat\"", "\"handle\":\"hubot\"")
    .Replace("\"name\":\"The Octocat\"", "\"name\":\"The Hubot\"")

/// The api of the marker test: a stranger's newer commit above the
/// viewer's older one.
let strangerNewerLogApi() =
  let page =
    sprintf
      "{\"data\":[%s,%s],\"links\":{},\"meta\":{\"per_page\":20,\"next_cursor\":null,\"prev_cursor\":null},\"log\":\"latest\",\"is_ranked\":false,\"new_commits_count\":null,\"suggestions\":[]}"
      (strangerCommitJson(
        "0a0a0a0a-0000-0000-0000-000000000021",
        "new1111",
        "A stranger's landing.",
        "2020-04-03T12:00:00Z"
      ))
      (datedCommitJson(
        "0a0a0a0a-0000-0000-0000-000000000022",
        "old2222",
        "The viewer's older commit.",
        "2020-04-01T12:00:00Z"
      ))

  FakeApi(
    (fun request ->
      if request.Target.StartsWith "/api/v1/log/" then
        ok page
      else
        (match accountAnswer request with
         | ValueSome answer -> answer
         | ValueNone -> ok "{}")),
    (fun _ -> Ok imageBytes)
  )

/// One commit whose author carries an avatar URL, so the rail loads an
/// image over the initial disc.
let avatarCommitJson =
  commitJson.Replace(
    "\"name\":\"The Octocat\",\"avatar_url\":null",
    "\"name\":\"The Octocat\",\"avatar_url\":\"https://dev-null.sh/commit-images/018f4c1e-face-7c3a-9b2d-5e6f7a8b9c0d\""
  )

/// One log page whose single commit's author carries an avatar.
let avatarLogPageJson =
  sprintf
    "{\"data\":[%s],\"links\":{},\"meta\":{\"per_page\":20,\"next_cursor\":null,\"prev_cursor\":null},\"log\":\"latest\",\"is_ranked\":false,\"new_commits_count\":null,\"suggestions\":[]}"
    avatarCommitJson

/// The api of the avatar test: the boot log answers the avatar page.
let avatarLogApi() =
  FakeApi(fun request ->
    if request.Target.StartsWith "/api/v1/log/" then
      ok avatarLogPageJson
    else
      (match accountAnswer request with
       | ValueSome answer -> answer
       | ValueNone -> ok "{}"))

/// One poll option as the API returns it. The server sends null counts
/// and shares until the viewer votes, owns the poll, or the poll closes.
[<Struct>]
type PollOptionShape = {
  Id: string
  Label: string
  Votes: int option
  Voted: bool
  Percentage: int option
}

/// One poll as the API returns it.
[<Struct>]
type PollShape = {
  ClosesAt: DateTimeOffset option
  IsClosed: bool
  HasVoted: bool
  TotalVotes: int option
  Options: PollOptionShape list
}

let pollOptionJson(option: PollOptionShape) : string =
  let count = option.Votes |> Option.map string |> Option.defaultValue "null"

  let share =
    option.Percentage |> Option.map string |> Option.defaultValue "null"

  sprintf
    "{\"id\":\"%s\",\"label\":\"%s\",\"votes_count\":%s,\"voted\":%b,\"percentage\":%s}"
    option.Id
    option.Label
    count
    option.Voted
    share

let pollJson(poll: PollShape) : string =
  let closes =
    match poll.ClosesAt with
    | Some at -> "\"" + at.ToString("o") + "\""
    | None -> "null"

  let total = poll.TotalVotes |> Option.map string |> Option.defaultValue "null"

  let options = poll.Options |> List.map pollOptionJson |> String.concat ","

  sprintf
    "{\"id\":\"018f4c1e-poll-7c3a-9b2d-5e6f7a8b9c0d\",\"closes_at\":%s,\"is_closed\":%b,\"has_voted\":%b,\"total_votes\":%s,\"options\":[%s]}"
    closes
    poll.IsClosed
    poll.HasVoted
    total
    options

/// The moment a canned poll closes: two days and an hour from the test
/// start, so the card shows "2d left" with headroom.
let pollClosesAt = DateTimeOffset.UtcNow.AddDays 2.0 + TimeSpan.FromHours 1.0

/// An open poll the viewer did not vote in: the server hides the counts.
let openPoll: PollShape = {
  ClosesAt = Some pollClosesAt
  IsClosed = false
  HasVoted = false
  TotalVotes = None
  Options = [
    {
      Id = "o1"
      Label = "Yes"
      Votes = None
      Voted = false
      Percentage = None
    }
    {
      Id = "o2"
      Label = "No"
      Votes = None
      Voted = false
      Percentage = None
    }
  ]
}

/// The same poll after the viewer took the first option.
let votedPoll: PollShape = {
  openPoll with
      HasVoted = true
      TotalVotes = Some 4
      Options = [
        {
          Id = "o1"
          Label = "Yes"
          Votes = Some 3
          Voted = true
          Percentage = Some 75
        }
        {
          Id = "o2"
          Label = "No"
          Votes = Some 1
          Voted = false
          Percentage = Some 25
        }
      ]
}

/// One poll that closed with its final counts.
let closedPoll: PollShape = {
  ClosesAt = Some(DateTimeOffset.UtcNow.AddDays -1.0)
  IsClosed = true
  HasVoted = false
  TotalVotes = Some 12
  Options = [
    {
      Id = "o1"
      Label = "Yes"
      Votes = Some 9
      Voted = false
      Percentage = Some 75
    }
    {
      Id = "o2"
      Label = "No"
      Votes = Some 3
      Voted = false
      Percentage = Some 25
    }
  ]
}

/// The viewer's own poll: the server reveals the counts, the card shows
/// the results without a vote.
let ownPoll: PollShape = {
  ClosesAt = Some pollClosesAt
  IsClosed = false
  HasVoted = false
  TotalVotes = Some 0
  Options = [
    {
      Id = "o1"
      Label = "Yes"
      Votes = Some 0
      Voted = false
      Percentage = Some 0
    }
    {
      Id = "o2"
      Label = "No"
      Votes = Some 0
      Voted = false
      Percentage = Some 0
    }
  ]
}

/// A poll whose commit is not approved yet: no clock has started.
let pendingPoll: PollShape = { openPoll with ClosesAt = None }

/// A poll whose close time passed while the page sat open.
let expiredPoll: PollShape = {
  openPoll with
      ClosesAt = Some(DateTimeOffset.UtcNow.AddMinutes -1.0)
}

let withPoll(commit: string, poll: PollShape) : string =
  commit.Replace(
    "\"starred\":false",
    "\"starred\":false,\"poll\":" + pollJson poll
  )

let strangerPollCommit(poll: PollShape) : string =
  withPoll(
    strangerCommitJson(
      "018f4c1e-6f8a-7c3a-9b2d-5e6f7a8b9c0d",
      "b8b9c0d",
      "It was DNS.",
      "2020-04-03T13:00:00Z"
    ),
    poll
  )

let ownPollCommit(poll: PollShape) : string = withPoll(ownCommitJson, poll)

/// The api of a poll page: the boot log answers the commit, and the
/// account answers the shell's aside.
let pollLogApiWith(commit: string) : FakeApi =
  let page =
    sprintf
      "{\"data\":[%s],\"links\":{},\"meta\":{\"per_page\":20,\"next_cursor\":null,\"prev_cursor\":null},\"log\":\"latest\",\"is_ranked\":false,\"new_commits_count\":null,\"suggestions\":[]}"
      commit

  FakeApi(
    (fun request ->
      if request.Target.StartsWith "/api/v1/log/" then
        ok page
      else
        (match accountAnswer request with
         | ValueSome answer -> answer
         | ValueNone -> ok "{}")),
    (fun _ -> Ok imageBytes)
  )

/// The api of the voting test: the boot log answers the open poll, and
/// a vote answers the poll with the viewer's vote in.
let voteApiWith(initialCommit: string, votedCommit: string) : FakeApi =
  let page =
    sprintf
      "{\"data\":[%s],\"links\":{},\"meta\":{\"per_page\":20,\"next_cursor\":null,\"prev_cursor\":null},\"log\":\"latest\",\"is_ranked\":false,\"new_commits_count\":null,\"suggestions\":[]}"
      initialCommit

  FakeApi(fun request ->
    if request.Target.StartsWith "/api/v1/log/" then
      ok page
    elif request.Method = "POST" && request.Target.EndsWith "/poll/votes" then
      ok(sprintf "{\"data\":%s}" votedCommit)
    else
      (match accountAnswer request with
       | ValueSome answer -> answer
       | ValueNone -> ok "{}"))

/// The api of the voting test over a stranger's poll.
let voteApi() =
  voteApiWith(strangerPollCommit openPoll, strangerPollCommit votedPoll)

/// One notification row as the inbox returns it.
let notificationJson =
  sprintf
    """{"id":"01a15752-d17c-7065-b076-99e5bdad596d","type":"replied","subject_id":null,"reason":null,"read_at":null,"created_at":"2026-10-20T04:17:19Z","actor":{"id":"01a151db-7fee-727b-a7ce-c911a7556242","handle":"octocat","name":"The Octocat","avatar_url":null},"actors":[{"id":"01a151db-7fee-727b-a7ce-c911a7556242","handle":"octocat","name":"The Octocat","avatar_url":null}],"group_id":"01a15751-bf69-7261-a486-e524bcb4d8e8","event_count":1,"actors_count":1,"unread_count":0,"commit":%s}"""
    commitJson

/// The inbox page.
let notificationsJson =
  sprintf
    "{\"data\":[%s],\"links\":{},\"meta\":{\"per_page\":20,\"next_cursor\":null,\"prev_cursor\":null},\"filters\":{\"type\":\"all\"},\"read_at\":\"2026-10-20T04:20:00Z\"}"
    notificationJson

/// One grouped row: three starred events by two actors.
let groupedNotificationJson =
  sprintf
    """{"id":"01a15752-aaaa-7065-b076-99e5bdad596d","type":"starred","subject_id":null,"reason":null,"read_at":null,"created_at":"2026-10-20T05:17:19Z","actor":{"id":"01a151db-7fee-727b-a7ce-c911a7556242","handle":"octocat","name":"The Octocat","avatar_url":null},"actors":[{"id":"01a151db-7fee-727b-a7ce-c911a7556242","handle":"octocat","name":"The Octocat","avatar_url":null},{"id":"01a151db-7fee-727b-a7ce-c911a7556243","handle":"hubot","name":"The Hubot","avatar_url":null}],"group_id":"01a15751-bbbb-7261-a486-e524bcb4d8e8","event_count":3,"actors_count":2,"unread_count":0,"commit":%s}"""
    commitJson

/// The grouped inbox: one plain reply and one starred group.
let groupedInboxJson =
  sprintf
    "{\"data\":[%s,%s],\"links\":{},\"meta\":{\"per_page\":20,\"next_cursor\":null,\"prev_cursor\":null},\"filters\":{\"type\":\"all\"},\"read_at\":\"2026-10-20T04:20:00Z\"}"
    notificationJson
    groupedNotificationJson

/// One event inside a group: a starred notification with its own id
/// and commit body.
let groupEventJson(id: string, body: string) =
  let commit =
    commitJson
      .Replace(
        "\"id\":\"018f4c1e-6f8a-7c3a-9b2d-5e6f7a8b9c0d\"",
        $"\"id\":\"{id}\""
      )
      .Replace("\"body\":\"It was DNS.\"", $"\"body\":\"{body}\"")

  sprintf
    """{"id":"%s","type":"starred","subject_id":null,"reason":null,"read_at":null,"created_at":"2026-10-20T05:17:19Z","actor":{"id":"01a151db-7fee-727b-a7ce-c911a7556242","handle":"octocat","name":"The Octocat","avatar_url":null},"actors":[{"id":"01a151db-7fee-727b-a7ce-c911a7556242","handle":"octocat","name":"The Octocat","avatar_url":null}],"group_id":"01a15751-bbbb-7261-a486-e524bcb4d8e8","event_count":1,"actors_count":1,"unread_count":0,"commit":%s}"""
    id
    commit

/// The group's events, as GET /api/v1/notifications/{id}/group
/// returns them.
let groupPageJson =
  sprintf
    "{\"data\":[%s,%s],\"links\":{},\"meta\":{\"per_page\":20,\"next_cursor\":null,\"prev_cursor\":null}}"
    (groupEventJson("018f4c1e-1111-7c3a-9b2d-5e6f7a8b9c0d", "Starred once."))
    (groupEventJson("018f4c1e-2222-7c3a-9b2d-5e6f7a8b9c0d", "Starred again."))

/// The api of the inbox tests: the boot log, the grouped inbox, and
/// the group endpoint all answer from cans.
let groupedInboxApi() =
  FakeApi(fun request ->
    if request.Target.Contains "/group" then
      ok groupPageJson
    elif request.Target.StartsWith "/api/v1/notifications" then
      ok groupedInboxJson
    elif request.Target.StartsWith "/api/v1/log/" then
      ok logPageJson
    else
      (match accountAnswer request with
       | ValueSome answer -> answer
       | ValueNone -> ok "{}"))

/// The scheduled queue's empty page.
let emptyQueueJson =
  """{"data":[],"links":{"first":null,"last":null,"prev":null,"next":null},"meta":{"current_page":1,"from":0,"last_page":1,"path":"","per_page":20,"to":0,"total":0}}"""

/// The workbench host's fake layer: every surface the frame starts reads
/// from a canned answer, so a request count sees the workbench alone.
let workbenchApi() =
  FakeApi(fun request ->
    if request.Target.StartsWith "/api/v1/starred" then
      ok logPageJson
    elif request.Target.EndsWith "/star" then
      ok commitJson
    elif request.Target.StartsWith "/api/v1/scheduled-commits" then
      ok emptyQueueJson
    elif request.Target.StartsWith "/api/v1/notifications" then
      ok groupedInboxJson
    elif request.Target.StartsWith "/api/v1/search/commits" then
      ok(sprintf "{\"data\":[%s]}" commitJson)
    elif request.Target.StartsWith "/api/v1/search/profiles" then
      ok """{"users":[],"organizations":[]}"""
    elif request.Target.StartsWith "/api/v1/log/" then
      ok logPageJson
    elif request.Target.Contains "/replies" then
      ok repliesPageJson
    elif request.Target.StartsWith "/api/v1/commits/" then
      ok threadPageJson
    else
      (match accountAnswer request with
       | ValueSome answer -> answer
       | ValueNone -> ok "{}"))

/// The acme organization as the inbox carries it: the actor shape
/// and the organization context share the organization resource.
let acmeOrgJson =
  """{"type":"organization","handle":"acme","name":"Acme","avatar_url":null,"bio":"The org.","location":"Berlin","website":"https://acme.example","github_url":null,"html_url":"https://dev-null.sh/org/acme","is_followed":false,"can_claim":false,"settings_url":null,"lane":null,"followers_count":7,"admins":[]}"""

/// One org-context reply: the actor is a person, the organization
/// names the context the whose-wording carries.
let orgContextReplyJson =
  sprintf
    """{"id":"01a15752-eeee-7065-b076-99e5bdad596d","type":"replied","subject_id":null,"reason":null,"read_at":null,"created_at":"2026-10-20T04:17:19Z","actor":{"id":"01a151db-7fee-727b-a7ce-c911a7556242","handle":"octocat","name":"The Octocat","avatar_url":null},"organization":%s,"group_id":"01a15751-dddd-7261-a486-e524bcb4d8e8","event_count":1,"actors_count":1,"unread_count":0,"commit":%s}"""
    acmeOrgJson
    commitJson

/// One org-context mention: the organization is mentioned instead
/// of the viewer.
let orgContextMentionJson =
  sprintf
    """{"id":"01a15752-ffff-7065-b076-99e5bdad596d","type":"mentioned","subject_id":null,"reason":null,"read_at":null,"created_at":"2026-10-20T04:17:19Z","actor":{"id":"01a151db-7fee-727b-a7ce-c911a7556242","handle":"octocat","name":"The Octocat","avatar_url":null},"organization":%s,"group_id":"01a15751-eeee-7261-a486-e524bcb4d8e8","event_count":1,"actors_count":1,"unread_count":0,"commit":%s}"""
    acmeOrgJson
    commitJson

/// One reply whose actor is the organization itself.
let orgActorReplyJson =
  sprintf
    """{"id":"01a15752-aaaa-7065-b076-99e5bdad596d","type":"replied","subject_id":null,"reason":null,"read_at":null,"created_at":"2026-10-20T04:17:19Z","actor":%s,"organization":%s,"group_id":"01a15751-ffff-7261-a486-e524bcb4d8e8","event_count":1,"actors_count":1,"unread_count":0,"commit":%s}"""
    acmeOrgJson
    acmeOrgJson
    commitJson

/// The org-context inbox: a reply, a mention, and an org-actor reply.
let orgContextInboxJson =
  sprintf
    "{\"data\":[%s,%s,%s],\"links\":{},\"meta\":{\"per_page\":20,\"next_cursor\":null,\"prev_cursor\":null},\"filters\":{\"type\":\"all\"},\"read_at\":\"2026-10-20T04:20:00Z\"}"
    orgContextReplyJson
    orgContextMentionJson
    orgActorReplyJson

/// The api of the org-context inbox test: the boot log and the
/// org-context inbox answer from cans.
let orgContextInboxApi() =
  FakeApi(fun request ->
    if request.Target.StartsWith "/api/v1/notifications" then
      ok orgContextInboxJson
    elif request.Target.StartsWith "/api/v1/log/" then
      ok logPageJson
    else
      (match accountAnswer request with
       | ValueSome answer -> answer
       | ValueNone -> ok "{}"))

/// The octocat profile whose bio mentions one mapped user, one
/// mapped organization, and one unmapped handle, with the server's
/// lowercase map of the mapped two.
let bioMentionsProfileJson =
  profileJson
    .Replace(
      "\"bio\":\"Builds things.\"",
      "\"bio\":\"Builds with @DevNull and @ACME, plus @stranger-dev.\""
    )
    .Replace(
      "\"lane\":3}",
      "\"lane\":3,\"bio_profiles\":{\"devnull\":\"devnull\",\"acme\":\"acme\"}}"
    )

/// The devnull user, as the mention chip's profile fetch answers it.
let devnullProfileJson =
  profileJson
    .Replace("\"handle\":\"octocat\"", "\"handle\":\"devnull\"")
    .Replace("\"name\":\"The Octocat\"", "\"name\":\"Dev Null\"")

/// The api of the bio mention test: the mention owner's profile
/// carries the map; the mapped user answers as a user, the mapped
/// organization answers only as an organization.
let bioMentionsApi() =
  FakeApi(fun request ->
    if request.Target = "/api/v1/users/octocat" then
      ok bioMentionsProfileJson
    elif request.Target = "/api/v1/users/devnull" then
      ok devnullProfileJson
    elif request.Target = "/api/v1/users/acme" then
      refused(404, "Not found.")
    elif request.Target = "/api/v1/organizations/acme" then
      ok searchOrgJson
    elif request.Target.StartsWith "/api/v1/organizations/acme/mentions" then
      ok
        "{\"data\":[],\"links\":{},\"meta\":{\"per_page\":20,\"next_cursor\":null,\"prev_cursor\":null}}"
    elif request.Target.StartsWith "/api/v1/log/" then
      ok logPageJson
    else
      (match accountAnswer request with
       | ValueSome answer -> answer
       | ValueNone -> ok "{}"))

/// The youtube stream as the wire carries it on a live user.
let liveStreamJson =
  """{"platform":"youtube","url":"https://www.youtube.com/watch?v=NeutralVid1","thumbnail_url":"https://i.ytimg.com/vi/NeutralVid1/hqdefault_live.jpg","ends_at":"2026-10-20T08:17:19Z"}"""

/// The octocat profile while live on that stream.
let liveProfileJson =
  profileJson.Replace(
    "\"lane\":3}",
    "\"lane\":3,\"live\":" + liveStreamJson + "}"
  )

/// One user who is live, as the live-following collection lists it.
let liveUserJson =
  apiUserJson.Replace(
    "\"lane\":3}",
    "\"lane\":3,\"live\":" + liveStreamJson + "}"
  )

/// The live-following collection: one live user.
let liveFollowingJson = sprintf "{\"data\":[%s]}" liveUserJson

/// The api of the live tests: the octocat profile is live, the
/// live-following collection carries one live user, and the boot
/// log answers.
let liveBadgeApi() =
  FakeApi(fun request ->
    if request.Target = "/api/v1/users/octocat" then
      ok liveProfileJson
    elif request.Target = "/api/v1/me/live-following" then
      ok liveFollowingJson
    elif request.Target.StartsWith "/api/v1/log/" then
      ok logPageJson
    else
      (match accountAnswer request with
       | ValueSome answer -> answer
       | ValueNone -> ok "{}"))

/// The api of the go-live test: the octocat profile starts not
/// live, and a landed PUT turns the profile fetch live.
let goLiveApi() =
  let wentLive = ResizeArray<bool>()

  FakeApi(fun request ->
    if request.Method = "PUT" && request.Target = "/api/v1/me/live" then
      wentLive.Add true
      ok meJson
    elif request.Target = "/api/v1/users/octocat" then
      ok(
        if wentLive.Contains true then
          liveProfileJson
        else
          profileJson
      )
    elif request.Target = "/api/v1/me/live-following" then
      ok liveFollowingJson
    elif request.Target.StartsWith "/api/v1/log/" then
      ok logPageJson
    else
      (match accountAnswer request with
       | ValueSome answer -> answer
       | ValueNone -> ok "{}"))

/// The api of the end-stream test: the octocat profile starts live,
/// and a landed DELETE turns the profile fetch not live.
let endLiveApi() =
  let ended = ResizeArray<bool>()

  FakeApi(fun request ->
    if request.Method = "DELETE" && request.Target = "/api/v1/me/live" then
      ended.Add true
      ok meJson
    elif request.Target = "/api/v1/users/octocat" then
      ok(if ended.Contains true then profileJson else liveProfileJson)
    elif request.Target.StartsWith "/api/v1/log/" then
      ok logPageJson
    else
      (match accountAnswer request with
       | ValueSome answer -> answer
       | ValueNone -> ok "{}"))

/// The api of the profile stats test: the boot log and the carrying
/// profile answer from cans.
let statsProfileApi() =
  FakeApi(fun request ->
    if request.Target.StartsWith "/api/v1/log/" then
      ok logPageJson
    elif request.Target = "/api/v1/users/octocat" then
      ok profileWithStatsJson
    else
      (match accountAnswer request with
       | ValueSome answer -> answer
       | ValueNone -> ok "{}"))

/// The api of the account pages: the inbox, the profile, the saved
/// list, and the account all answer from cans.
let accountApi() =
  FakeApi(fun request ->
    if request.Target.StartsWith "/api/v1/notifications" then
      ok notificationsJson
    elif request.Target = "/api/v1/users/octocat" then
      ok profileJson
    elif
      request.Target.StartsWith "/api/v1/users/octocat/commits"
      || request.Target.StartsWith "/api/v1/starred"
    then
      ok(
        sprintf
          "{\"data\":[%s],\"links\":{},\"meta\":{\"per_page\":20,\"next_cursor\":null,\"prev_cursor\":null}}"
          commitJson
      )
    elif request.Target = "/api/v1/me" then
      ok meJson
    elif
      request.Method = "GET"
      && request.Target.StartsWith "/api/v1/commits/"
      && request.Target.Contains "/replies"
    then
      ok repliesPageJson
    elif
      request.Method = "GET" && request.Target.StartsWith "/api/v1/commits/"
    then
      ok threadPageJson
    else
      (match accountAnswer request with
       | ValueSome answer -> answer
       | ValueNone -> ok "{}"))

/// A reply that rides the feed card's preview.
let previewReplyJson =
  """{"id":"018f4c1e-8888-7c3a-9b2d-5e6f7a8b9c0d","short_hash":"e2f3a4b","body":"Preview reply one.","body_segments":[],"preview_segments":null,"mentions":[],"parent_id":"018f4c1e-6f8a-7c3a-9b2d-5e6f7a8b9c0d","quoted_commit_id":null,"html_url":"https://dev-null.sh/@octocat/018f4c1e-8888-7c3a-9b2d-5e6f7a8b9c0d","created_at":"2026-10-20T04:21:19Z","stars_count":0,"replies_count":0,"status":"approved","is_pinned":false,"pasteis_count":0,"starred":false,"author":{"id":"01a151db-7fee-727b-a7ce-c911a7556242","handle":"octocat","name":"The Octocat","avatar_url":null},"images":[]}"""

/// A second preview reply.
let previewReplyTwoJson =
  """{"id":"018f4c1e-8889-7c3a-9b2d-5e6f7a8b9c0d","short_hash":"e2f3a4c","body":"Preview reply two.","body_segments":[],"preview_segments":null,"mentions":[],"parent_id":"018f4c1e-6f8a-7c3a-9b2d-5e6f7a8b9c0d","quoted_commit_id":null,"html_url":"https://dev-null.sh/@octocat/018f4c1e-8889-7c3a-9b2d-5e6f7a8b9c0d","created_at":"2026-10-20T04:22:19Z","stars_count":0,"replies_count":0,"status":"approved","is_pinned":false,"pasteis_count":0,"starred":false,"author":{"id":"01a151db-7fee-727b-a7ce-c911a7556242","handle":"octocat","name":"The Octocat","avatar_url":null},"images":[]}"""

/// One reply the preview walk pulls in.
let expandedReplyJson(body: string, id: string) =
  sprintf
    """{"id":"%s","short_hash":"f4a5b6c","body":"%s","body_segments":[],"preview_segments":null,"mentions":[],"parent_id":"018f4c1e-6f8a-7c3a-9b2d-5e6f7a8b9c0d","quoted_commit_id":null,"html_url":"https://dev-null.sh/@octocat/%s","created_at":"2026-10-20T04:23:19Z","stars_count":0,"replies_count":0,"status":"approved","is_pinned":false,"pasteis_count":0,"starred":false,"author":{"id":"01a151db-7fee-727b-a7ce-c911a7556242","handle":"octocat","name":"The Octocat","avatar_url":null},"images":[]}"""
    id
    body
    id

/// A reply nested under the feed preview's first reply, so the chain
/// nests one step deeper.
let feedNestedReplyJson =
  """{"id":"018f4c1e-6668-7c3a-9b2d-5e6f7a8b9c0d","short_hash":"c3d4e5f","body":"Nested in the feed.","body_segments":[],"preview_segments":null,"mentions":[],"parent_id":"018f4c1e-8888-7c3a-9b2d-5e6f7a8b9c0d","quoted_commit_id":null,"html_url":"https://dev-null.sh/@octocat/018f4c1e-6668-7c3a-9b2d-5e6f7a8b9c0d","created_at":"2026-10-20T04:26:19Z","stars_count":0,"replies_count":0,"status":"approved","is_pinned":false,"pasteis_count":0,"starred":false,"author":{"id":"01a151db-7fee-727b-a7ce-c911a7556242","handle":"octocat","name":"The Octocat","avatar_url":null},"images":[]}"""

/// The preview's first reply, carrying its own nested preview.
let previewReplyNestedJson =
  previewReplyJson.Replace(
    "\"replies_count\":0",
    "\"replies_count\":1,\"reply_preview\":{\"data\":["
    + feedNestedReplyJson
    + "],\"next_cursor\":null}"
  )

/// The first commit carrying a reply preview: two replies shown, three
/// behind the walk.
let previewCommitJson =
  commitJson.Replace(
    "\"replies_count\":3",
    "\"replies_count\":5,\"reply_preview\":{\"data\":["
    + previewReplyNestedJson
    + ","
    + previewReplyTwoJson
    + "],\"next_cursor\":\"next\"}"
  )

/// A reply-less commit as the API really sends it: the preview rides
/// along empty.
let quietCommitJson =
  commitJson
    .Replace(
      "\"id\":\"018f4c1e-6f8a-7c3a-9b2d-5e6f7a8b9c0d\"",
      "\"id\":\"018f4c1e-7770-7c3a-9b2d-5e6f7a8b9c0d\""
    )
    .Replace("\"short_hash\":\"b8b9c0d\"", "\"short_hash\":\"a0b1c2d\"")
    .Replace("\"body\":\"It was DNS.\"", "\"body\":\"Quiet commit.\"")
    .Replace(
      "\"replies_count\":3",
      "\"replies_count\":0,\"reply_preview\":{\"data\":[],\"next_cursor\":null}"
    )

/// The log page: one commit with replies behind its preview, and one
/// reply-less commit whose preview rides empty.
let previewLogPageJson =
  sprintf
    "{\"data\":[%s,%s],\"links\":{},\"meta\":{\"per_page\":20,\"next_cursor\":null,\"prev_cursor\":null},\"log\":\"latest\",\"is_ranked\":false,\"new_commits_count\":null,\"suggestions\":[]}"
    previewCommitJson
    quietCommitJson

/// The newest replies page whole, the answer to the preview walk.
let expandedRepliesPageJson =
  let items =
    [
      previewReplyJson
      previewReplyTwoJson
      expandedReplyJson(
        "Expanded reply one.",
        "018f4c1e-8890-7c3a-9b2d-5e6f7a8b9c0d"
      )
      expandedReplyJson(
        "Expanded reply two.",
        "018f4c1e-8891-7c3a-9b2d-5e6f7a8b9c0d"
      )
      expandedReplyJson(
        "Expanded reply three.",
        "018f4c1e-8892-7c3a-9b2d-5e6f7a8b9c0d"
      )
    ]
    |> String.concat ","

  sprintf
    "{\"data\":[%s],\"links\":{},\"meta\":{\"per_page\":20,\"next_cursor\":null,\"prev_cursor\":null}}"
    items

/// The api of the preview tests: the log carries a commit with a reply
/// preview, and the replies endpoint answers the newest page whole.
let previewLogApi() =
  FakeApi(fun request ->
    if
      request.Method = "GET"
      && request.Target.StartsWith
        "/api/v1/commits/018f4c1e-6f8a-7c3a-9b2d-5e6f7a8b9c0d/replies"
    then
      ok expandedRepliesPageJson
    elif request.Target.StartsWith "/api/v1/log/" then
      ok previewLogPageJson
    else
      (match accountAnswer request with
       | ValueSome answer -> answer
       | ValueNone -> ok "{}"))

/// A nested reply, one depth under the thread's root reply.
let nestedReplyJson =
  """{"id":"018f4c1e-6666-7c3a-9b2d-5e6f7a8b9c0d","short_hash":"a1b2c3d","body":"Nested under the root.","body_segments":[],"preview_segments":null,"mentions":[],"parent_id":"018f4c1e-7777-7c3a-9b2d-5e6f7a8b9c0d","quoted_commit_id":null,"html_url":"https://dev-null.sh/@octocat/018f4c1e-6666-7c3a-9b2d-5e6f7a8b9c0d","created_at":"2026-10-20T04:24:19Z","stars_count":0,"replies_count":0,"status":"approved","is_pinned":false,"pasteis_count":0,"starred":false,"author":{"id":"01a151db-7fee-727b-a7ce-c911a7556242","handle":"octocat","name":"The Octocat","avatar_url":null},"images":[]}"""

/// The reply the node walk pulls in under the root.
let deeperReplyJson =
  """{"id":"018f4c1e-5555-7c3a-9b2d-5e6f7a8b9c0d","short_hash":"b2c3d4e","body":"Deeper reply walked in.","body_segments":[],"preview_segments":null,"mentions":[],"parent_id":"018f4c1e-7777-7c3a-9b2d-5e6f7a8b9c0d","quoted_commit_id":null,"html_url":"https://dev-null.sh/@octocat/018f4c1e-5555-7c3a-9b2d-5e6f7a8b9c0d","created_at":"2026-10-20T04:25:19Z","stars_count":0,"replies_count":0,"status":"approved","is_pinned":false,"pasteis_count":0,"starred":false,"author":{"id":"01a151db-7fee-727b-a7ce-c911a7556242","handle":"octocat","name":"The Octocat","avatar_url":null},"images":[]}"""

/// The thread's root reply nesting a preview of its own.
let threadedReplyJson =
  replyJson.Replace(
    "\"replies_count\":0",
    "\"replies_count\":2,\"reply_preview\":{\"data\":["
    + nestedReplyJson
    + "],\"next_cursor\":null}"
  )

/// The replies page of the thread, its root reply nesting a preview.
let threadedRepliesPageJson =
  sprintf
    "{\"data\":[%s],\"links\":{},\"meta\":{\"per_page\":20,\"next_cursor\":null,\"prev_cursor\":null}}"
    threadedReplyJson

/// The api of the threaded rail tests: the root reply nests a preview,
/// and its own replies endpoint answers the deeper reply.
let threadedApi() =
  FakeApi(fun request ->
    if
      request.Method = "GET"
      && request.Target.StartsWith
        "/api/v1/commits/018f4c1e-7777-7c3a-9b2d-5e6f7a8b9c0d/replies"
    then
      ok(
        sprintf
          "{\"data\":[%s,%s],\"links\":{},\"meta\":{\"per_page\":20,\"next_cursor\":null,\"prev_cursor\":null}}"
          nestedReplyJson
          deeperReplyJson
      )
    elif request.Target.StartsWith "/api/v1/log/" then
      ok logPageJson
    elif
      request.Method = "GET"
      && request.Target.StartsWith
        "/api/v1/commits/018f4c1e-6f8a-7c3a-9b2d-5e6f7a8b9c0d/replies"
    then
      ok threadedRepliesPageJson
    elif
      request.Target.StartsWith
        "/api/v1/commits/018f4c1e-6f8a-7c3a-9b2d-5e6f7a8b9c0d"
    then
      ok threadPageJson
    else
      (match accountAnswer request with
       | ValueSome answer -> answer
       | ValueNone -> ok "{}"))

/// The first commit whose body mentions the author, for the hover
/// card over the handle. It also carries a link preview.
let mentionCommitJson =
  commitJson
    .Replace(
      "\"body\":\"It was DNS.\"",
      "\"body\":\"Thanks @octocat, it was DNS.\""
    )
    .Replace(
      "\"mentions\":[]",
      "\"mentions\":[{\"handle\":\"octocat\",\"offset\":7,\"length\":8,\"kind\":\"user\"}]"
    )
    .Replace(
      "\"quoted_commit_id\":null,",
      "\"quoted_commit_id\":null,\"link_preview\":{\"url\":\"https://example.test/postmortem\",\"title\":\"The postmortem\",\"is_pending\":false},"
    )

/// The log page whose one commit carries a mention.
let mentionLogPageJson =
  sprintf
    "{\"data\":[%s],\"links\":{},\"meta\":{\"per_page\":20,\"next_cursor\":null,\"prev_cursor\":null},\"log\":\"latest\",\"is_ranked\":false,\"new_commits_count\":null,\"suggestions\":[]}"
    mentionCommitJson

/// The api of the mention tests.
let mentionLogApi() =
  FakeApi(fun request ->
    if request.Target.StartsWith "/api/v1/log/" then
      ok mentionLogPageJson
    else
      (match accountAnswer request with
       | ValueSome answer -> answer
       | ValueNone -> ok "{}"))

/// The first commit whose body mentions an organization, so the
/// org-kind mention carries its own page.
let orgMentionCommitJson =
  commitJson
    .Replace(
      "\"body\":\"It was DNS.\"",
      "\"body\":\"Shipped with @devnull, it was DNS.\""
    )
    .Replace(
      "\"mentions\":[]",
      "\"mentions\":[{\"handle\":\"devnull\",\"offset\":13,\"length\":8,\"kind\":\"organization\"}]"
    )

/// The log page whose one commit mentions an organization.
let orgMentionLogPageJson =
  sprintf
    "{\"data\":[%s],\"links\":{},\"meta\":{\"per_page\":20,\"next_cursor\":null,\"prev_cursor\":null},\"log\":\"latest\",\"is_ranked\":false,\"new_commits_count\":null,\"suggestions\":[]}"
    orgMentionCommitJson

/// One public organization profile, as GET /api/v1/organizations/{handle}
/// answers it, inside the data envelope the decoder reads.
let organizationProfileJson =
  """{"data":{"handle":"devnull","name":"DevNull","avatar_url":null,"bio":"A quiet place for loud commits.","location":"The void","website":"https://devnull.example","github_url":"https://github.com/devnull","html_url":"https://dev-null.sh/org/devnull","is_following":false,"can_claim":true,"settings_url":null,"lane":3,"followers_count":12,"admins":[]}}"""

/// The same organization profile with the viewer following it.
let organizationProfileFollowingJson =
  organizationProfileJson.Replace(
    "\"is_following\":false",
    "\"is_following\":true"
  )

/// One organization mentions page with a cursor to its second page.
let organizationMentionsPageJson =
  sprintf
    "{\"data\":[%s],\"links\":{},\"meta\":{\"per_page\":20,\"next_cursor\":\"next\",\"prev_cursor\":null}}"
    orgMentionCommitJson

/// The second organization mentions page, answered to the cursor.
let organizationMentionsNextPageJson =
  sprintf
    "{\"data\":[%s],\"links\":{},\"meta\":{\"per_page\":20,\"next_cursor\":null,\"prev_cursor\":null}}"
    secondCommitJson

/// One organization mentions page with no cursor: the feed's end.
let organizationMentionsEndPageJson =
  sprintf
    "{\"data\":[%s],\"links\":{},\"meta\":{\"per_page\":20,\"next_cursor\":null,\"prev_cursor\":null}}"
    orgMentionCommitJson

/// The organization author, as the wire names it on a commit: the
/// org profile the viewer is a member of, so delete shows.
let orgAuthorJson =
  """{"type":"organization","id":"org-devnull","handle":"devnull","name":"DevNull","avatar_url":null,"bio":"A quiet place for loud commits.","website":"https://devnull.example","github_url":"https://github.com/devnull","html_url":"https://dev-null.sh/org/devnull","is_followed":false,"can_claim":false,"settings_url":null,"lane":3,"followers_count":12,"admins":[{"id":"018f4c1e-6f8a-7c3a-9b2d-5e6f7a8b9c0d","handle":"octocat","name":"The Octocat","avatar_url":null}]}"""

/// The same organization author where the viewer is not a member.
let orgAuthorJsonNoMember =
  """{"type":"organization","id":"org-devnull","handle":"devnull","name":"DevNull","avatar_url":null,"bio":"A quiet place for loud commits.","website":"https://devnull.example","github_url":"https://github.com/devnull","html_url":"https://dev-null.sh/org/devnull","is_followed":false,"can_claim":false,"settings_url":null,"lane":3,"followers_count":12,"admins":[{"id":"01a151db-7fee-727b-a7ce-c911a7556243","handle":"hubot","name":"The Hubot","avatar_url":null}]}"""

/// One commit authored by the organization, viewer a member.
let orgAuthorCommitJson =
  commitJson.Replace(
    "\"author\":{\"id\":\"01a151db-7fee-727b-a7ce-c911a7556242\",\"handle\":\"octocat\",\"name\":\"The Octocat\",\"avatar_url\":null}",
    "\"author\":" + orgAuthorJson
  )

/// One commit authored by the organization, viewer not a member.
let orgAuthorCommitJsonNoMember =
  commitJson.Replace(
    "\"author\":{\"id\":\"01a151db-7fee-727b-a7ce-c911a7556242\",\"handle\":\"octocat\",\"name\":\"The Octocat\",\"avatar_url\":null}",
    "\"author\":" + orgAuthorJsonNoMember
  )

/// The log page carrying the member organization commit.
let orgAuthorLogPageJson =
  sprintf
    "{\"data\":[%s],\"links\":{},\"meta\":{\"per_page\":20,\"next_cursor\":null,\"prev_cursor\":null},\"log\":\"latest\",\"is_ranked\":false,\"new_commits_count\":null,\"suggestions\":[]}"
    orgAuthorCommitJson

/// The log page carrying the non-member organization commit.
let orgAuthorLogPageJsonNoMember =
  sprintf
    "{\"data\":[%s],\"links\":{},\"meta\":{\"per_page\":20,\"next_cursor\":null,\"prev_cursor\":null},\"log\":\"latest\",\"is_ranked\":false,\"new_commits_count\":null,\"suggestions\":[]}"
    orgAuthorCommitJsonNoMember

/// One organization mentions page with no commits.
let organizationMentionsEmptyPageJson =
  """{"data":[],"links":{},"meta":{"per_page":20,"next_cursor":null,"prev_cursor":null}}"""

/// The organization's own commit, with a body the mentions feed never
/// carries so the tabs read apart.
let orgCommitsCommitJson =
  orgAuthorCommitJson.Replace(
    "\"body\":\"It was DNS.\"",
    "\"body\":\"Org commit.\""
  )

/// One organization commits page: the organization's own commits, one
/// of them authored by the organization itself.
let organizationCommitsPageJson =
  sprintf
    "{\"data\":[%s],\"links\":{},\"meta\":{\"per_page\":20,\"next_cursor\":null,\"prev_cursor\":null}}"
    orgCommitsCommitJson

/// The organization answers: its profile, its mentions and their cursor
/// page, when the request names the canned handle.
let organizationAnswer
  (mentions: string, request: HttpRequest)
  : HttpResponse voption =
  if
    (request.Method = "POST" || request.Method = "DELETE")
    && request.Target = "/api/v1/organizations/devnull/follow"
  then
    ValueSome(ok "")
  elif
    request.Method = "POST"
    && request.Target = "/api/v1/organizations/devnull/claim"
  then
    ValueSome(ok "")
  elif request.Target = "/api/v1/organizations/devnull" then
    ValueSome(ok organizationProfileJson)
  elif request.Target.StartsWith "/api/v1/organizations/devnull/mentions" then
    if request.Target.Contains "cursor=next" then
      ValueSome(ok organizationMentionsNextPageJson)
    else
      ValueSome(ok mentions)
  elif request.Target.StartsWith "/api/v1/organizations/devnull/commits" then
    ValueSome(ok organizationCommitsPageJson)
  else
    ValueNone

/// The api of the organization page tests: the given log page boots the
/// shell, and the organization reads answer from the canned fixtures.
let organizationApiWith(logPage: string, mentions: string) =
  FakeApi(fun request ->
    match organizationAnswer(mentions, request) with
    | ValueSome answer -> answer
    | ValueNone when request.Target.StartsWith "/api/v1/log/" -> ok logPage
    | ValueNone ->
      (match accountAnswer request with
       | ValueSome answer -> answer
       | ValueNone -> ok "{}"))

/// The organization api over the ordinary log page.
let organizationApi(mentions: string) =
  organizationApiWith(logPageJson, mentions)

/// The organization api over the log page whose commit mentions the
/// organization.
let organizationMentionLogApi(mentions: string) =
  organizationApiWith(orgMentionLogPageJson, mentions)

/// The organization api whose profile follows the viewer's follow
/// toggle: a follow makes the next profile read answer following, an
/// unfollow makes it answer not following again.
let organizationFollowToggleApi(mentions: string) =
  let followed = ResizeArray<unit>()

  FakeApi(fun request ->
    if
      request.Method = "POST"
      && request.Target = "/api/v1/organizations/devnull/follow"
    then
      followed.Add()
      ok ""
    elif
      request.Method = "DELETE"
      && request.Target = "/api/v1/organizations/devnull/follow"
    then
      followed.Clear()
      ok ""
    elif request.Target = "/api/v1/organizations/devnull" then
      if followed.Count > 0 then
        ok organizationProfileFollowingJson
      else
        ok organizationProfileJson
    else
      (match organizationAnswer(mentions, request) with
       | ValueSome answer -> answer
       | ValueNone when request.Target.StartsWith "/api/v1/log/" ->
         ok orgMentionLogPageJson
       | ValueNone ->
         (match accountAnswer request with
          | ValueSome answer -> answer
          | ValueNone -> ok "{}")))

/// The organization api whose claim the server refuses with its own
/// words.
let organizationClaimRefusedApi(mentions: string) =
  FakeApi(fun request ->
    if
      request.Method = "POST"
      && request.Target = "/api/v1/organizations/devnull/claim"
    then
      refused(409, "@devnull was already claimed by @admin.")
    else
      (match organizationAnswer(mentions, request) with
       | ValueSome answer -> answer
       | ValueNone when request.Target.StartsWith "/api/v1/log/" ->
         ok orgMentionLogPageJson
       | ValueNone ->
         (match accountAnswer request with
          | ValueSome answer -> answer
          | ValueNone -> ok "{}")))

/// The first commit quoting the second one inline, so the quoted card
/// rides under the body.
let quotedCommitJson =
  commitJson.Replace(
    "\"quoted_commit_id\":null,",
    "\"quoted_commit_id\":\"018f4c1e-9999-7c3a-9b2d-5e6f7a8b9c0d\",\"quoted_commit\":"
    + secondCommitJson
    + ","
  )

/// The log page whose one commit quotes the second commit.
let quotedLogPageJson =
  sprintf
    "{\"data\":[%s],\"links\":{},\"meta\":{\"per_page\":20,\"next_cursor\":null,\"prev_cursor\":null},\"log\":\"latest\",\"is_ranked\":false,\"new_commits_count\":null,\"suggestions\":[]}"
    quotedCommitJson

/// The thread of the quoted commit itself.
let quotedThreadPageJson =
  sprintf "{\"data\":%s,\"ancestors\":[]}" secondCommitJson

/// The api of the quoted-card tests: the log carries a commit that
/// quotes the second one, and both commits answer as threads.
let quotedLogApi() =
  FakeApi(fun request ->
    if
      request.Target.StartsWith
        "/api/v1/commits/018f4c1e-9999-7c3a-9b2d-5e6f7a8b9c0d/replies"
    then
      ok
        "{\"data\":[],\"links\":{},\"meta\":{\"per_page\":20,\"next_cursor\":null,\"prev_cursor\":null}}"
    elif
      request.Target.StartsWith
        "/api/v1/commits/018f4c1e-9999-7c3a-9b2d-5e6f7a8b9c0d"
    then
      ok quotedThreadPageJson
    elif request.Target.StartsWith "/api/v1/log/" then
      ok quotedLogPageJson
    else
      (match accountAnswer request with
       | ValueSome answer -> answer
       | ValueNone -> ok "{}"))

///── The org thread and its pins ──
/// The org member who pins, with the same id the remotes fixtures use.
let orgPartnerJson =
  """{"id":"01a151db-7fee-727b-a7ce-c911a7556243","handle":"hubot","name":"The Hubot","avatar_url":null}"""

/// The viewer, as the org thread's member list carries them.
let orgViewerJson =
  """{"id":"018f4c1e-6f8a-7c3a-9b2d-5e6f7a8b9c0d","handle":"octocat","name":"The Octocat","avatar_url":null}"""

/// One org-thread message; `pinnedAt` marks the copies the pinned
/// list carries, which hide their reply reference on the wire.
let orgMessageJson
  (id: int, userId: string, body: string, pinnedAt: string option)
  : string =
  let pinned =
    match pinnedAt with
    | Some at -> $",\"pinned_at\":\"{at}\""
    | None -> ""

  $"""{{"id":{id},"user_id":"{userId}","client_id":"c-{id}","body":"{body}","body_segments":[{{"type":"text","text":"{body}"}}],"mentions":[],"images":[],"reactions":[],"event":null,"subject_id":null,"user":null,"subject":null{pinned},"created_at":"2026-10-20T04:00:00Z"}}"""

/// One org conversation row, as the inbox lists it.
let orgRowJson(id: string, name: string, ahead: int, at: string) : string =
  $"""{{"id":"{id}","kind":"org","name":"{name}","partner":null,"members":null,"last_message":null,"last_message_at":"{at}","ahead":{ahead},"last_incoming_message_id":null,"last_incoming_sender":null,"partner_read_through_id":0,"partner_read_at":null,"is_archived":false,"pinned_at":null,"muted_until_at":null}}"""

/// One org-thread answer carrying its mentions of the signed user.
let orgThreadAnswerJsonWithMentions
  (
    messages: string list,
    role: string,
    pinned: string list option,
    version: int,
    mentions: string list
  ) : string =
  let pinnedJson =
    match pinned with
    | None -> "null"
    | Some pins -> "[" + String.concat "," pins + "]"

  let baseJson =
    $"""{{"data":{{"org":{{"id":"org-1","name":"the org"}},"messages":[{String.concat "," messages}],"has_older":false,"reactions_version":{version},"reaction_changes":[],"pinned":{pinnedJson},"read_through_id":0,"members":[{{"user":{orgPartnerJson},"role":"maintainer","read_through_id":0}},{{"user":{orgViewerJson},"role":"{role}","read_through_id":0}}],"typing":[],"is_archived":false,"pinned_at":null,"muted_until_at":null,"role":"{role}","access":"open"}}}}"""

  if mentions.IsEmpty then
    baseJson
  else
    let withMentions =
      ",\"mentions\":["
      + String.concat "," mentions
      + "],\"mentions_count\":"
      + string mentions.Length

    baseJson.Replace(
      "\"access\":\"open\"}}",
      "\"access\":\"open\"" + withMentions + "}}"
    )

/// One org-thread answer: the messages, the viewer's role, and the
/// pinned list — `None` for the wire's null, the keep-what-you-hold
/// answer.
let orgThreadAnswerJson
  (messages: string list, role: string, pinned: string list option, version: int) : string =
  orgThreadAnswerJsonWithMentions(messages, role, pinned, version, [])

/// The answer of a pin or an unpin: the org's whole pinned list,
/// latest first, with the version the thread polls against.
let pinAnswerJson(pins: string list, version: int) : string =
  $"""{{"pinned":[{String.concat "," pins}],"reactions_version":{version}}}"""

///── The connections lists ──
/// One person row of a connections list, with the viewer's relation
/// on it: `isFollowed` says whether the viewer follows the person,
/// `followsYou` whether the person follows the viewer.
let connectionRowJson
  (
    id: string,
    handle: string,
    name: string,
    bio: string,
    isFollowed: bool,
    followsYou: bool
  ) : string =
  sprintf
    """{"id":"%s","handle":"%s","name":"%s","avatar_url":null,"bio":"%s","lane":3,"is_followed":%b,"follows_you":%b}"""
    id
    handle
    name
    bio
    isFollowed
    followsYou

let doraId = "018f4c1e-d001-7c3a-9b2d-5e6f7a8b9c0d"

let kaiId = "018f4c1e-k001-7c3a-9b2d-5e6f7a8b9c0d"

/// The viewer's own id, the one the session store carries.
let viewerId = "018f4c1e-6f8a-7c3a-9b2d-5e6f7a8b9c0d"

/// The short bio most rows carry.
let shortBio = "Ships small things."

/// dora's bio, long enough to fill the row's two-line cap.
let doraBio =
  "Defaults a lot of things, mostly on purpose, and sometimes before the coffee has had the time to land."

/// One followed organization row of the following list.
let followedOrganizationRowJson
  (handle: string, name: string, bio: string)
  : string =
  sprintf
    """{"handle":"%s","name":"%s","avatar_url":null,"bio":"%s","lane":2,"is_followed":true}"""
    handle
    name
    bio

/// The follower list: dora follows the viewer, kai-kou does not.
let followersPageJson =
  sprintf
    "{\"data\":[%s,%s],\"links\":{},\"meta\":{\"per_page\":30,\"next_cursor\":null,\"prev_cursor\":null}}"
    (connectionRowJson(doraId, "dora", "Dora Default", doraBio, false, true))
    (connectionRowJson(kaiId, "kai-kou", "Kai Kou", shortBio, true, false))

/// The following list: the viewer's own row rides first so the
/// virtualized list realizes it, dora follows the viewer and is not
/// followed back, and kai-kou is followed and does not follow the
/// viewer.
let followingPageJson =
  sprintf
    "{\"data\":[%s,%s,%s],\"links\":{},\"meta\":{\"per_page\":30,\"next_cursor\":null,\"prev_cursor\":null}}"
    (connectionRowJson(
      viewerId,
      "octocat",
      "The Octocat",
      shortBio,
      true,
      false
    ))
    (connectionRowJson(doraId, "dora", "Dora Default", doraBio, false, true))
    (connectionRowJson(kaiId, "kai-kou", "Kai Kou", shortBio, true, false))

/// A follower list with nobody on it.
let emptyFollowersPageJson =
  "{\"data\":[],\"links\":{},\"meta\":{\"per_page\":30,\"next_cursor\":null,\"prev_cursor\":null}}"

/// The followed organizations, page one: one org and a cursor to the
/// next page. The org bio fills the row's two-line cap.
let followedOrganizationsPageJson =
  sprintf
    "{\"data\":[%s],\"links\":{},\"meta\":{\"per_page\":30,\"next_cursor\":\"next\",\"prev_cursor\":null}}"
    (followedOrganizationRowJson(
      "devnull",
      "DevNull",
      "A quiet place for loud commits. Everyone commits here, and nobody stands above the build."
    ))

/// The second organizations page the cursor asks for.
let followedOrganizationsNextPageJson =
  sprintf
    "{\"data\":[%s],\"links\":{},\"meta\":{\"per_page\":30,\"next_cursor\":null,\"prev_cursor\":null}}"
    (followedOrganizationRowJson(
      "octopus",
      "The Octopus",
      "Eight arms, one keyboard."
    ))

/// dora's own profile, so a following row can open her page and her
/// follower list reads as another user's.
let doraProfileJson =
  profileJson.Replace("octocat", "dora").Replace("The Octocat", "Dora Default")

/// The api of the connections tests: the two lists and the followed
/// organizations answer from cans — the organizations page holds a
/// cursor for its show-more — every follow toggle answers settled,
/// and the boot log and the profiles answer as the account api serves
/// them. The list targets sit ahead of accountAnswer's broad users
/// arm, the way its own /commits arm does.
let connectionsApiWith(followers: string) =
  FakeApi(fun request ->
    if request.Target.StartsWith "/api/v1/log/" then
      ok logPageJson
    elif request.Target.Contains "/following/organizations" then
      if request.Target.Contains "cursor=next" then
        ok followedOrganizationsNextPageJson
      else
        ok followedOrganizationsPageJson
    elif request.Target.Contains "/followers" then
      ok followers
    elif request.Target.Contains "/following" then
      ok followingPageJson
    elif request.Target = "/api/v1/users/dora" then
      ok doraProfileJson
    elif
      (request.Method = "POST" || request.Method = "DELETE")
      && request.Target.EndsWith "/follow"
    then
      ok "{}"
    else
      (match accountAnswer request with
       | ValueSome answer -> answer
       | ValueNone -> ok "{}"))

/// The connections api over the populated follower list.
let connectionsApi() = connectionsApiWith(followersPageJson)

/// The connections api whose follower list is empty.
let emptyFollowersApi() =
  connectionsApiWith(emptyFollowersPageJson)

/// Three joined guilds: one over 99 missed commits (renders `99+`),
/// one with a small count, and one at zero (badge hidden).
let joinedGuildsJson =
  """{"data":[{"handle":"rust","name":"Rustaceans","emoji":"🦀","icon_url":null,"missed_commits":142,"read_from":"2026-10-20T04:15:00Z","html_url":"https://dev-null.sh/guilds/rust"},{"handle":"fsharp","name":"F# Crafters","emoji":"λ","icon_url":null,"missed_commits":4,"read_from":"2026-10-20T04:15:00Z","html_url":"https://dev-null.sh/guilds/fsharp"},{"handle":"nix","name":"NixOS","emoji":"❄","icon_url":null,"missed_commits":0,"read_from":"2026-10-20T04:15:00Z","html_url":"https://dev-null.sh/guilds/nix"}]}"""

/// One Following commit surfaced from a joined guild, carrying both
/// `guild` and `joined_guild`.
let joinedGuildCommitJson =
  """{"id":"018f4c1e-7a01-7c3a-9b2d-5e6f7a8b9c0d","short_hash":"a1b2c3d","body":"Zero-cost abstractions still need a profiler.","body_segments":[],"preview_segments":null,"mentions":[],"parent_id":null,"quoted_commit_id":null,"html_url":"https://dev-null.sh/@kai-kou/018f4c1e-7a01-7c3a-9b2d-5e6f7a8b9c0d","created_at":"2026-10-20T04:22:00Z","stars_count":12,"replies_count":2,"status":"approved","is_pinned":false,"pasteis_count":0,"starred":false,"author":{"id":"01a151db-7fee-727b-a7ce-c911a7550002","handle":"kai-kou","name":"Kai","avatar_url":null,"lane":2},"images":[],"guild":{"handle":"rust","name":"Rustaceans","emoji":"🦀","icon_url":null},"joined_guild":"rust"}"""

/// One Following log page with a joined-guild commit above a regular one.
let followingJoinedLogJson =
  sprintf
    "{\"data\":[%s,%s],\"links\":{},\"meta\":{\"per_page\":20,\"next_cursor\":null,\"prev_cursor\":null},\"log\":\"following\",\"is_ranked\":false,\"new_commits_count\":null,\"suggestions\":[]}"
    joinedGuildCommitJson
    commitJson

/// One joined guild board with two unseen commits from other authors
/// above two read commits at or before `read_from`.
let rustGuildBoardJson =
  """{"data":[{"id":"018f4c1e-8001-7c3a-9b2d-5e6f7a8b9c0d","short_hash":"100a001","body":"Borrow checker saved my weekend.","body_segments":[],"preview_segments":null,"mentions":[],"parent_id":null,"quoted_commit_id":null,"html_url":"https://dev-null.sh/@kai-kou/018f4c1e-8001-7c3a-9b2d-5e6f7a8b9c0d","created_at":"2026-10-20T04:25:00Z","stars_count":5,"replies_count":1,"status":"approved","is_pinned":false,"pasteis_count":0,"starred":false,"author":{"id":"01a151db-7fee-727b-a7ce-c911a7550002","handle":"kai-kou","name":"Kai","avatar_url":null,"lane":2},"images":[],"guild":{"handle":"rust","name":"Rustaceans","emoji":"🦀","icon_url":null}},{"id":"018f4c1e-8002-7c3a-9b2d-5e6f7a8b9c0d","short_hash":"100a002","body":"Clippy pedantic caught a subtle bug.","body_segments":[],"preview_segments":null,"mentions":[],"parent_id":null,"quoted_commit_id":null,"html_url":"https://dev-null.sh/@ada/018f4c1e-8002-7c3a-9b2d-5e6f7a8b9c0d","created_at":"2026-10-20T04:20:00Z","stars_count":3,"replies_count":0,"status":"approved","is_pinned":false,"pasteis_count":0,"starred":false,"author":{"id":"01a151db-7fee-727b-a7ce-c911a7550003","handle":"ada","name":"Ada","avatar_url":null,"lane":4},"images":[],"guild":{"handle":"rust","name":"Rustaceans","emoji":"🦀","icon_url":null}},{"id":"018f4c1e-8003-7c3a-9b2d-5e6f7a8b9c0d","short_hash":"100a003","body":"First read commit from yesterday.","body_segments":[],"preview_segments":null,"mentions":[],"parent_id":null,"quoted_commit_id":null,"html_url":"https://dev-null.sh/@octocat/018f4c1e-8003-7c3a-9b2d-5e6f7a8b9c0d","created_at":"2026-10-20T04:10:00Z","stars_count":2,"replies_count":0,"status":"approved","is_pinned":false,"pasteis_count":0,"starred":false,"author":{"id":"01a151db-7fee-727b-a7ce-c911a7556242","handle":"octocat","name":"The Octocat","avatar_url":null,"lane":3},"images":[],"guild":{"handle":"rust","name":"Rustaceans","emoji":"🦀","icon_url":null}},{"id":"018f4c1e-8004-7c3a-9b2d-5e6f7a8b9c0d","short_hash":"100a004","body":"Older board discussion.","body_segments":[],"preview_segments":null,"mentions":[],"parent_id":null,"quoted_commit_id":null,"html_url":"https://dev-null.sh/@kai-kou/018f4c1e-8004-7c3a-9b2d-5e6f7a8b9c0d","created_at":"2026-10-20T04:05:00Z","stars_count":1,"replies_count":0,"status":"approved","is_pinned":false,"pasteis_count":0,"starred":false,"author":{"id":"01a151db-7fee-727b-a7ce-c911a7550002","handle":"kai-kou","name":"Kai","avatar_url":null,"lane":2},"images":[],"guild":{"handle":"rust","name":"Rustaceans","emoji":"🦀","icon_url":null}}],"links":{"next":null},"meta":{"current_page":1,"per_page":30},"guild":{"handle":"rust","name":"Rustaceans","emoji":"🦀","icon_url":null,"description":"Systems programming without the footguns.","member_count":412,"is_joined":true,"is_muted":false,"is_paused":false,"html_url":"https://dev-null.sh/guilds/rust"},"pinned_commit":null,"can_moderate":false}"""

/// The api of the joined-guilds tests: serves joined guilds, the
/// Following log carrying a joined-guild commit, the Rustaceans board,
/// and accepts mark-read PUT calls.
let joinedGuildsApi() =
  FakeApi(fun request ->
    if request.Method = "GET" && request.Target = "/api/v1/me/guilds" then
      ok joinedGuildsJson
    elif
      request.Method = "PUT"
      && request.Target.StartsWith "/api/v1/guilds/"
      && request.Target.EndsWith "/read"
    then
      ok "{}"
    elif
      request.Method = "GET" && request.Target.StartsWith "/api/v1/guilds/rust"
    then
      ok rustGuildBoardJson
    elif
      request.Method = "GET"
      && request.Target.StartsWith "/api/v1/log/following"
    then
      ok followingJoinedLogJson
    elif request.Target.StartsWith "/api/v1/log/" then
      ok logPageJson
    else
      (match accountAnswer request with
       | ValueSome answer -> answer
       | ValueNone -> ok "{}"))

/// One moderator guild board: `can_moderate` on, a pinned commit
/// leading the page, and two unpinned root commits behind it.
let moderatedGuildBoardJson =
  """{"data":[{"id":"018f4c1e-8002-7c3a-9b2d-5e6f7a8b9c0d","short_hash":"100a002","body":"Clippy pedantic caught a subtle bug.","body_segments":[],"preview_segments":null,"mentions":[],"parent_id":null,"quoted_commit_id":null,"html_url":"https://dev-null.sh/@ada/018f4c1e-8002-7c3a-9b2d-5e6f7a8b9c0d","created_at":"2026-10-20T04:20:00Z","stars_count":3,"replies_count":0,"status":"approved","is_pinned":false,"pasteis_count":0,"starred":false,"author":{"id":"01a151db-7fee-727b-a7ce-c911a7550003","handle":"ada","name":"Ada","avatar_url":null,"lane":4},"images":[],"guild":{"handle":"rust","name":"Rustaceans","emoji":"🦀","icon_url":null}},{"id":"018f4c1e-8004-7c3a-9b2d-5e6f7a8b9c0d","short_hash":"100a004","body":"Older board discussion.","body_segments":[],"preview_segments":null,"mentions":[],"parent_id":null,"quoted_commit_id":null,"html_url":"https://dev-null.sh/@kai-kou/018f4c1e-8004-7c3a-9b2d-5e6f7a8b9c0d","created_at":"2026-10-20T04:05:00Z","stars_count":1,"replies_count":0,"status":"approved","is_pinned":false,"pasteis_count":0,"starred":false,"author":{"id":"01a151db-7fee-727b-a7ce-c911a7550002","handle":"kai-kou","name":"Kai","avatar_url":null,"lane":2},"images":[],"guild":{"handle":"rust","name":"Rustaceans","emoji":"🦀","icon_url":null}}],"links":{"next":null},"meta":{"current_page":1,"per_page":30},"guild":{"handle":"rust","name":"Rustaceans","emoji":"🦀","icon_url":null,"description":"Systems programming without the footguns.","member_count":412,"is_joined":true,"is_muted":true,"is_paused":false,"html_url":"https://dev-null.sh/guilds/rust"},"pinned_commit":{"id":"018f4c1e-8001-7c3a-9b2d-5e6f7a8b9c0d","short_hash":"100a001","body":"Borrow checker saved my weekend.","body_segments":[],"preview_segments":null,"mentions":[],"parent_id":null,"quoted_commit_id":null,"html_url":"https://dev-null.sh/@kai-kou/018f4c1e-8001-7c3a-9b2d-5e6f7a8b9c0d","created_at":"2026-10-20T04:25:00Z","stars_count":5,"replies_count":1,"status":"approved","is_pinned":true,"pasteis_count":0,"starred":false,"author":{"id":"01a151db-7fee-727b-a7ce-c911a7550002","handle":"kai-kou","name":"Kai","avatar_url":null,"lane":2},"images":[],"guild":{"handle":"rust","name":"Rustaceans","emoji":"🦀","icon_url":null}},"can_moderate":true}"""

/// The guild members page: the moderator (Kai) leads, two members
/// behind, one more page standing. The viewer's own row carries the
/// session user's id, so no follow button rides it.
let guildMembersPageJson =
  """{"data":[{"id":"01a151db-7fee-727b-a7ce-c911a7550002","handle":"kai-kou","name":"Kai","avatar_url":null,"bio":"Keeper of the borrow checker","lane":2,"is_followed":false,"follows_you":true},{"id":"01a151db-7fee-727b-a7ce-c911a7550003","handle":"ada","name":"Ada","avatar_url":null,"bio":null,"lane":4,"is_followed":false,"follows_you":false},{"id":"018f4c1e-6f8a-7c3a-9b2d-5e6f7a8b9c0d","handle":"octocat","name":"The Octocat","avatar_url":null,"bio":null,"lane":3,"is_followed":true,"follows_you":false}],"links":{"next":"https://dev-null.sh/api/v1/guilds/rust/members?page=2"},"meta":{"current_page":1,"last_page":2,"total":4},"moderator_id":"01a151db-7fee-727b-a7ce-c911a7550002"}"""

/// The second members page: one member, no further page, no moderator.
let guildMembersNextPageJson =
  """{"data":[{"id":"01a151db-7fee-727b-a7ce-c911a7559999","handle":"grace","name":"Grace","avatar_url":null,"bio":null,"lane":1,"is_followed":false,"follows_you":false}],"links":{},"meta":{"current_page":2,"last_page":2,"total":4},"moderator_id":null}"""

/// The api of the guild membership tests: the moderated Rustaceans
/// board (joined and muted), its members pages, and every guild write
/// answering settled.
let guildMembershipApi() =
  FakeApi(fun request ->
    if request.Method = "GET" && request.Target = "/api/v1/me/guilds" then
      ok joinedGuildsJson
    elif
      request.Method = "GET"
      && request.Target.StartsWith "/api/v1/guilds/rust/members"
    then
      if request.Target.Contains "page=2" then
        ok guildMembersNextPageJson
      else
        ok guildMembersPageJson
    elif
      request.Method = "GET" && request.Target.StartsWith "/api/v1/guilds/rust"
    then
      ok moderatedGuildBoardJson
    elif
      (request.Method = "POST" || request.Method = "DELETE")
      && request.Target.StartsWith "/api/v1/guilds/"
    then
      ok "{}"
    elif
      request.Method = "PUT" && request.Target.StartsWith "/api/v1/guilds/"
    then
      ok "{}"
    elif
      (request.Method = "POST" || request.Method = "DELETE")
      && request.Target.StartsWith "/api/v1/users/"
    then
      ok "{}"
    elif
      request.Method = "GET"
      && request.Target.StartsWith "/api/v1/log/following"
    then
      ok followingJoinedLogJson
    elif request.Target.StartsWith "/api/v1/log/" then
      ok logPageJson
    else
      (match accountAnswer request with
       | ValueSome answer -> answer
       | ValueNone -> ok "{}"))

/// One commit whose hashtags name the Rustaceans board and a tag no
/// guild owns: `guild_mentions` carries only the guild that exists.
let guildMentionCommitJson =
  commitJson
    .Replace(
      "\"body\":\"It was DNS.\"",
      "\"body\":\"Pairing on the borrow checker. #rust and #nosuchguild.\""
    )
    .Replace(
      "\"body_segments\":[]",
      "\"body_segments\":[{\"type\":\"text\",\"text\":\"Pairing on the borrow checker. #rust and #nosuchguild.\"}]"
    )
    .Replace(
      "\"status\":\"approved\"",
      "\"status\":\"approved\",\"guild_mentions\":{\"rust\":{\"handle\":\"rust\",\"name\":\"Rustaceans\",\"emoji\":\"🦀\",\"icon_url\":null}}"
    )

/// One log page whose commit carries a matched and an unmatched
/// hashtag.
let guildMentionsLogJson =
  sprintf
    "{\"data\":[%s],\"links\":{},\"meta\":{\"per_page\":20,\"next_cursor\":null,\"prev_cursor\":null},\"log\":\"latest\",\"is_ranked\":false,\"new_commits_count\":null,\"suggestions\":[]}"
    guildMentionCommitJson

/// The Rustaceans guild row the boards serve.
let rustGuildRowJson =
  """{"handle":"rust","name":"Rustaceans","emoji":"🦀","icon_url":null,"description":"Systems programming without the footguns.","member_count":412,"is_joined":true,"is_muted":false,"is_paused":false,"html_url":"https://dev-null.sh/guilds/rust"}"""

/// Ada's board commit: the live parent one board reply answers.
let adaCommitJson =
  """{"id":"018f4c1e-8002-7c3a-9b2d-5e6f7a8b9c0d","short_hash":"100a002","body":"Clippy pedantic caught a subtle bug.","body_segments":[],"preview_segments":null,"mentions":[],"parent_id":null,"quoted_commit_id":null,"html_url":"https://dev-null.sh/@ada/018f4c1e-8002-7c3a-9b2d-5e6f7a8b9c0d","created_at":"2026-10-20T04:20:00Z","stars_count":3,"replies_count":0,"status":"approved","is_pinned":false,"pasteis_count":0,"starred":false,"author":{"id":"01a151db-7fee-727b-a7ce-c911a7550003","handle":"ada","name":"Ada","avatar_url":null,"lane":4},"images":[]}"""

/// One board reply of the viewer, answering Ada's commit. The canned
/// image rides out: the reply stays one text row.
let boardReplyJson =
  commitJson
    .Replace(
      "\"parent_id\":null",
      "\"parent_id\":\"018f4c1e-8001-7c3a-9b2d-5e6f7a8b9c0d\",\"parent\":"
      + adaCommitJson
    )
    .Replace(
      "\"images\":[{\"id\":\"018f4c1e-img0-7c3a-9b2d-5e6f7a8b9c0d\",\"width\":1600,\"height\":900,\"description\":\"a diagram\",\"url\":\"https://dev-null.sh/commit-images/018f4c1e-img0-7c3a-9b2d-5e6f7a8b9c0d\"}]",
      "\"images\":[]"
    )

/// One board reply whose parent the author deleted: the tombstone the
/// wire keeps for replies that still have children.
let deletedParentReplyJson =
  """{"id":"018f4c1e-8005-7c3a-9b2d-5e6f7a8b9c0d","short_hash":"100a005","body":"Asking the deleted thread again.","body_segments":[],"preview_segments":null,"mentions":[],"parent_id":"018f4c1e-8004-7c3a-9b2d-5e6f7a8b9c0d","parent":{"id":"018f4c1e-8004-7c3a-9b2d-5e6f7a8b9c0d","parent_id":null,"deleted_at":"2026-10-20T04:00:00Z","replies_count":1},"quoted_commit_id":null,"html_url":"https://dev-null.sh/@octocat/018f4c1e-8005-7c3a-9b2d-5e6f7a8b9c0d","created_at":"2026-10-20T04:10:00Z","stars_count":0,"replies_count":0,"status":"approved","is_pinned":false,"pasteis_count":0,"starred":false,"author":{"id":"01a151db-7fee-727b-a7ce-c911a7556242","handle":"octocat","name":"The Octocat","avatar_url":null,"lane":3},"images":[]}"""

/// One moderator board page: a top-level commit that takes a pin, one
/// reply with a live parent, and one whose parent stands deleted.
let rustRepliesBoardJson =
  sprintf
    """{"data":[%s,%s,%s],"links":{"next":null},"meta":{"current_page":1,"per_page":30},"guild":%s,"pinned_commit":null,"can_moderate":true}"""
    """{"id":"018f4c1e-8001-7c3a-9b2d-5e6f7a8b9c0d","short_hash":"100a001","body":"Borrow checker saved my weekend.","body_segments":[],"preview_segments":null,"mentions":[],"parent_id":null,"quoted_commit_id":null,"html_url":"https://dev-null.sh/@kai-kou/018f4c1e-8001-7c3a-9b2d-5e6f7a8b9c0d","created_at":"2026-10-20T04:25:00Z","stars_count":5,"replies_count":2,"status":"approved","is_pinned":false,"pasteis_count":0,"starred":false,"author":{"id":"01a151db-7fee-727b-a7ce-c911a7550002","handle":"kai-kou","name":"Kai","avatar_url":null,"lane":2},"images":[],"guild":{"handle":"rust","name":"Rustaceans","emoji":"🦀","icon_url":null}}"""
    boardReplyJson
    deletedParentReplyJson
    rustGuildRowJson

/// The api of the guild mention tests: the log carries the matched and
/// the unmatched hashtag, the Rustaceans board reads, and the search
/// answers empty.
let guildMentionsApi() =
  FakeApi(fun request ->
    if
      request.Method = "GET"
      && request.Target.StartsWith "/api/v1/guilds/rust/members"
    then
      ok guildMembersPageJson
    elif
      request.Method = "GET" && request.Target.StartsWith "/api/v1/guilds/rust"
    then
      ok rustGuildBoardJson
    elif request.Target = "/api/v1/me/guilds" then
      ok joinedGuildsJson
    elif request.Target.StartsWith "/api/v1/log/" then
      ok guildMentionsLogJson
    else
      (match accountAnswer request with
       | ValueSome answer -> answer
       | ValueNone -> ok "{}"))

/// The api of the board reply tests: the moderator Rustaceans board
/// with its replies, the reply's own thread read, and the sidebar's
/// joined guilds.
let guildRepliesApi() =
  FakeApi(fun request ->
    if request.Method = "GET" && request.Target = "/api/v1/me/guilds" then
      ok joinedGuildsJson
    elif
      request.Method = "GET"
      && request.Target.StartsWith "/api/v1/guilds/rust/members"
    then
      ok guildMembersPageJson
    elif
      request.Method = "GET" && request.Target.StartsWith "/api/v1/guilds/rust"
    then
      ok rustRepliesBoardJson
    elif
      request.Method = "GET"
      && request.Target.StartsWith
        "/api/v1/commits/018f4c1e-6f8a-7c3a-9b2d-5e6f7a8b9c0d/replies"
    then
      ok repliesPageJson
    elif
      request.Method = "GET"
      && request.Target.StartsWith
        "/api/v1/commits/018f4c1e-6f8a-7c3a-9b2d-5e6f7a8b9c0d"
    then
      ok threadPageJson
    elif request.Target.StartsWith "/api/v1/log/" then
      ok logPageJson
    else
      (match accountAnswer request with
       | ValueSome answer -> answer
       | ValueNone -> ok "{}"))

/// One commit whose open poll carries a guild mention in its first option.
let guildMentionPollCommitJson =
  let poll =
    sprintf
      """{"id":"018f4c1e-poll-7c3a-9b2d-5e6f7a8b9c0d","closes_at":"%s","is_closed":false,"has_voted":false,"total_votes":null,"options":[{"id":"o1","label":"Pair on #rust","votes_count":null,"voted":false,"percentage":null,"guild_mentions":{"rust":{"handle":"rust","name":"Rustaceans","emoji":"🦀","icon_url":null}}},{"id":"o2","label":"Stay put","votes_count":null,"voted":false,"percentage":null}]}"""
      (pollClosesAt.ToString("o"))

  commitJson.Replace(
    "\"status\":\"approved\"",
    $"\"status\":\"approved\",\"poll\":{poll}"
  )

/// One log page whose commit carries a poll option guild mention.
let guildMentionPollLogJson =
  sprintf
    "{\"data\":[%s],\"links\":{},\"meta\":{\"per_page\":20,\"next_cursor\":null,\"prev_cursor\":null},\"log\":\"latest\",\"is_ranked\":false,\"new_commits_count\":null,\"suggestions\":[]}"
    guildMentionPollCommitJson

/// The api of the poll-option guild mention test.
let guildMentionPollApi() =
  FakeApi(fun request ->
    if
      request.Method = "GET"
      && request.Target.StartsWith "/api/v1/guilds/rust/members"
    then
      ok guildMembersPageJson
    elif
      request.Method = "GET" && request.Target.StartsWith "/api/v1/guilds/rust"
    then
      ok rustGuildBoardJson
    elif request.Target = "/api/v1/me/guilds" then
      ok joinedGuildsJson
    elif request.Target.StartsWith "/api/v1/log/" then
      ok guildMentionPollLogJson
    else
      (match accountAnswer request with
       | ValueSome answer -> answer
       | ValueNone -> ok "{}"))

/// One scheduled queue page whose entry carries a guild mention.
let guildMentionScheduledListJson =
  """{"data":[{"id":"018f5a1e-6f8a-7c3a-9b2d-5e6f7a8b9c0e","body":"Shipping to #rust tomorrow.","body_segments":[{"type":"text","text":"Shipping to #rust tomorrow."}],"preview_segments":null,"poll_options":null,"image_count":0,"scheduled_at":"2026-12-20T05:00:00+00:00","submitted_at":null,"status":"scheduled","guild_mentions":{"rust":{"handle":"rust","name":"Rustaceans","emoji":"🦀","icon_url":null}}}],"links":{},"meta":{"current_page":1,"from":1,"last_page":1,"path":"","per_page":20,"to":1,"total":1}}"""

/// The api of the scheduled-commit guild mention test.
let guildMentionScheduledApi() =
  FakeApi(fun request ->
    if request.Target.StartsWith "/api/v1/scheduled-commits" then
      ok guildMentionScheduledListJson
    elif
      request.Method = "GET"
      && request.Target.StartsWith "/api/v1/guilds/rust/members"
    then
      ok guildMembersPageJson
    elif
      request.Method = "GET" && request.Target.StartsWith "/api/v1/guilds/rust"
    then
      ok rustGuildBoardJson
    elif request.Target = "/api/v1/me/guilds" then
      ok joinedGuildsJson
    elif request.Target.StartsWith "/api/v1/log/" then
      ok logPageJson
    else
      (match accountAnswer request with
       | ValueSome answer -> answer
       | ValueNone -> ok "{}"))

/// One commit whose guild mention carries a custom icon URL.
let guildMentionIconCommitJson =
  commitJson
    .Replace("\"body\":\"It was DNS.\"", "\"body\":\"Pairing on #rust.\"")
    .Replace(
      "\"body_segments\":[]",
      "\"body_segments\":[{\"type\":\"text\",\"text\":\"Pairing on #rust.\"}]"
    )
    .Replace(
      "\"status\":\"approved\"",
      "\"status\":\"approved\",\"guild_mentions\":{\"rust\":{\"handle\":\"rust\",\"name\":\"Rustaceans\",\"emoji\":\"🦀\",\"icon_url\":\"https://dev-null.sh/guild-icons/rust.png\"}}"
    )

/// One log page whose commit carries a guild mention with a custom icon URL.
let guildMentionIconLogJson =
  sprintf
    "{\"data\":[%s],\"links\":{},\"meta\":{\"per_page\":20,\"next_cursor\":null,\"prev_cursor\":null},\"log\":\"latest\",\"is_ranked\":false,\"new_commits_count\":null,\"suggestions\":[]}"
    guildMentionIconCommitJson

/// The api of the guild mention icon test: serves valid PNG bytes for the icon URL.
let guildMentionIconApi() =
  FakeApi(
    (fun request ->
      if request.Target = "/api/v1/me/guilds" then
        ok joinedGuildsJson
      elif request.Target.StartsWith "/api/v1/log/" then
        ok guildMentionIconLogJson
      else
        (match accountAnswer request with
         | ValueSome answer -> answer
         | ValueNone -> ok "{}")),
    fun _ -> Ok imageBytes
  )
