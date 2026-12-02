module DevNull.Client.Errors

open System
open DevNull.Client.Core.ApiTypes
open DevNull.Client.Core.GuildForm
open DevNull.Client.Core.Types
open DevNull.Client.Natives

/// Every failure the commit protocol can produce, one case per leaf member.
type AppError =
  | BodyTooShort of raw: string * length: int
  | BodyTooLong of raw: string * length: int
  | InvalidShortHash of raw: string
  | InvalidCommitReference of raw: string
  | InvalidCommitId of raw: string
  | InvalidLanguageCode of raw: string
  | TooManyImages of count: int
  | ImageTooLarge of fileName: string * size: int
  | UnsupportedImage of fileName: string
  | MalformedNonce of raw: string
  | LookupUnreachable of message: string
  | LookupRefused of status: int * body: string
  | UnexpectedKey of key: string
  | MissingPrivateKey of keyId: string
  | SigningFailed of message: string
  | PostUnreachable of message: string
  | PostRefused of status: int * body: string
  | UnexpectedResponse of body: string
  | TransportFailed of message: string
  | Refused of status: int * code: ErrorCode option * message: string
  | DecodeFailed of failure: DecodeFailure
  | ReportDetailsTooLong of length: int
  | GuildReportDetailsEmpty
  | GuildReportDetailsTooLong of length: int
  | InvalidLaneIndex of index: int
  | InvalidLaneColor of color: string
  | TooFewPollOptions of count: int
  | TooManyPollOptions of count: int
  | PollOptionTooLong of label: string * length: int
  | DuplicatePollOption of label: string
  | PollProhibited of conflict: PollConflict
  | ImageDescriptionTooLong of index: int * length: int
  | TooManyImageDescriptions of count: int
  | MessageBodyTooLong of raw: string * length: int
  | VoiceTooLarge of fileName: string * size: int
  | UnsupportedVoice of fileName: string
  | WrongWaveformCount of count: int
  | WaveformBarOutOfRange of bar: int
  | VoiceProhibited of conflict: VoiceConflict
  | SignInFailed of message: string
  | CaptureFailed of failure: AudioFailure
  | ScheduledInPast of moment: DateTimeOffset
  | ScheduledTooFar of moment: DateTimeOffset
  | TooManyReplyParticipants of count: int
  | GuildNameEmpty
  | GuildNameTooLong of length: int
  | GuildDescriptionEmpty
  | GuildDescriptionTooLong of length: int
  | GuildHandleInvalid of raw: string
  | GuildNameHandleMismatch of hashtag: string
  | GuildEmojiUnknown of emoji: string
  | GuildIconTooLarge of fileName: string * size: int
  | GuildIconDimensionsTooLarge of fileName: string * width: int * height: int
  | GuildIconUnsupported of fileName: string
  | TooManyGuildIcons of count: int

  interface CommitBodyError<AppError> with
    static member BodyTooShort(raw, length) = BodyTooShort(raw, length)
    static member BodyTooLong(raw, length) = BodyTooLong(raw, length)

  interface ShortHashError<AppError> with
    static member InvalidShortHash raw = InvalidShortHash raw

  interface CommitReferenceError<AppError> with
    static member InvalidCommitReference raw = InvalidCommitReference raw

  interface ImageError<AppError> with
    static member TooManyImages count = TooManyImages count
    static member ImageTooLarge(fileName, size) = ImageTooLarge(fileName, size)
    static member UnsupportedImage fileName = UnsupportedImage fileName

    static member DescriptionTooLong(index, length) =
      ImageDescriptionTooLong(index, length)

    static member TooManyDescriptions count = TooManyImageDescriptions count

  interface CommitIdError<AppError> with
    static member InvalidCommitId raw = InvalidCommitId raw

  interface LanguageCodeError<AppError> with
    static member InvalidLanguageCode raw = InvalidLanguageCode raw

  interface NonceError<AppError> with
    static member MalformedNonce raw = MalformedNonce raw

  interface KeyError<AppError> with
    static member LookupUnreachable message = LookupUnreachable message
    static member LookupRefused(status, body) = LookupRefused(status, body)
    static member UnexpectedKey key = UnexpectedKey key

  interface SigningError<AppError> with
    static member SigningFailed message = SigningFailed message

  interface PostingError<AppError> with
    static member PostUnreachable message = PostUnreachable message
    static member PostRefused(status, body) = PostRefused(status, body)
    static member UnexpectedResponse body = UnexpectedResponse body

  interface TransportError<AppError> with
    static member TransportFailed message = TransportFailed message

  interface Rejected<AppError> with
    static member Refused(status, code, message) =
      Refused(status, code, message)

  interface DecodeError<AppError> with
    static member DecodeFailed failure = DecodeFailed failure

  interface ReportDetailsError<AppError> with
    static member ReportDetailsTooLong length = ReportDetailsTooLong length

  interface GuildReportDetailsError<AppError> with
    static member GuildReportDetailsEmpty() = GuildReportDetailsEmpty

    static member GuildReportDetailsTooLong length =
      GuildReportDetailsTooLong length

  interface LaneError<AppError> with
    static member InvalidLaneIndex index = InvalidLaneIndex index
    static member InvalidLaneColor color = InvalidLaneColor color

  interface PollError<AppError> with
    static member TooFewPollOptions count = TooFewPollOptions count
    static member TooManyPollOptions count = TooManyPollOptions count

    static member PollOptionTooLong(label, length) =
      PollOptionTooLong(label, length)

    static member DuplicatePollOption label = DuplicatePollOption label
    static member PollProhibited conflict = PollProhibited conflict

  interface MessageBodyError<AppError> with
    static member MessageBodyTooLong(raw, length) =
      MessageBodyTooLong(raw, length)

  interface VoiceError<AppError> with
    static member VoiceTooLarge(fileName, size) = VoiceTooLarge(fileName, size)
    static member UnsupportedVoice fileName = UnsupportedVoice fileName
    static member WrongWaveformCount count = WrongWaveformCount count
    static member WaveformBarOutOfRange bar = WaveformBarOutOfRange bar
    static member VoiceProhibited conflict = VoiceProhibited conflict

  interface ScheduledError<AppError> with
    static member ScheduledInPast moment = ScheduledInPast moment
    static member ScheduledTooFar moment = ScheduledTooFar moment

  interface ReplyParticipantsError<AppError> with
    static member TooManyReplyParticipants count =
      TooManyReplyParticipants count

  interface GuildFormError<AppError> with
    static member GuildNameEmpty() = GuildNameEmpty
    static member GuildNameTooLong length = GuildNameTooLong length

    static member GuildDescriptionEmpty() = GuildDescriptionEmpty

    static member GuildDescriptionTooLong length =
      GuildDescriptionTooLong length

    static member GuildHandleInvalid raw = GuildHandleInvalid raw

    static member GuildNameHandleMismatch hashtag =
      GuildNameHandleMismatch hashtag

    static member GuildEmojiUnknown emoji = GuildEmojiUnknown emoji

    static member GuildIconTooLarge(fileName, size) =
      GuildIconTooLarge(fileName, size)

    static member GuildIconDimensionsTooLarge(fileName, width, height) =
      GuildIconDimensionsTooLarge(fileName, width, height)

    static member GuildIconUnsupported fileName = GuildIconUnsupported fileName

    static member TooManyGuildIcons count = TooManyGuildIcons count

/// Caps server-provided text for the log: a refusal carries the
/// server's body, and the log needs the reason, not the whole payload.
let bounded (limit: int) (text: string) : string =
  let trimmed = text.Trim()

  if trimmed.Length <= limit then
    trimmed
  else
    trimmed.Substring(0, limit) + "…"

/// One line of plain text per failure, for the app.
let describe error =
  let refused (what: string) (status: int, body: string) =
    $"dev-null.sh refused the {what} (HTTP {status}): {body.Trim()}"

  match error with
  | BodyTooShort(_, length) ->
    $"The commit body needs at least 1 character, got {length}."
  | BodyTooLong(_, length) ->
    $"The commit body allows at most 4000 characters, got {length}."
  | InvalidShortHash raw -> $"{raw} is not a commit hash."
  | InvalidCommitReference raw -> $"{raw} is not a commit hash, id, or link."
  | InvalidCommitId raw -> $"{raw} is not a commit id."
  | InvalidLanguageCode raw -> $"{raw} is not a language code."
  | TooManyImages count -> $"A commit allows at most 3 images, got {count}."
  | ImageTooLarge(fileName, size) ->
    $"{fileName} is larger than 10 MB, got {size} bytes."
  | UnsupportedImage fileName ->
    $"{fileName} is not a JPEG, PNG, or WebP image."
  | MalformedNonce _ -> "The generated nonce is malformed."
  | LookupUnreachable message ->
    $"Could not reach dev-null.sh for the key lookup: {message.Trim()}"
  | LookupRefused(status, body) -> refused "key lookup" (status, body)
  | UnexpectedKey key -> $"Unexpected answer from the key lookup: {key}"
  | MissingPrivateKey keyId ->
    $"The ssh key the lookup matched has no private file under ~/.ssh: {keyId}"
  | SigningFailed message -> $"ssh-keygen failed: {message.Trim()}"
  | PostUnreachable message ->
    $"Could not reach dev-null.sh for the commit: {message.Trim()}"
  | PostRefused(status, body) -> refused "commit" (status, body)
  | UnexpectedResponse body ->
    $"Unexpected answer from dev-null.sh: {body.Trim()}"
  | TransportFailed message -> $"Could not reach dev-null.sh: {message.Trim()}"
  | Refused(status, None, message) ->
    $"dev-null.sh refused the request (HTTP {status}): {message.Trim()}"
  | Refused(status, Some code, message) ->
    $"dev-null.sh refused the request (HTTP {status}, {ErrorCodes.wire code}): {message.Trim()}"
  | DecodeFailed failure ->
    $"Unexpected answer from dev-null.sh at {failure.Path}: {failure.Message}"
  | ReportDetailsTooLong length ->
    $"Report details allow at most 500 characters, got {length}."
  | GuildReportDetailsEmpty -> "Report details cannot be empty."
  | GuildReportDetailsTooLong length ->
    $"Report details allow at most 500 characters, got {length}."
  | InvalidLaneIndex index -> $"Lane index {index} is not between 0 and 5."
  | InvalidLaneColor color -> $"{color} is not a lowercase six-digit hex color."
  | TooFewPollOptions count -> $"A poll needs at least 2 options, got {count}."
  | TooManyPollOptions count -> $"A poll allows at most 4 options, got {count}."
  | PollOptionTooLong(label, length) ->
    $"{label} is longer than the 50 characters a poll option allows, got {length}."
  | DuplicatePollOption label -> $"{label} repeats an earlier poll option."
  | PollProhibited PollOnReply -> "A poll cannot answer another commit."
  | PollProhibited PollOnQuote -> "A poll cannot quote another commit."
  | PollProhibited PollWithImages -> "A poll cannot carry images."
  | ImageDescriptionTooLong(index, length) ->
    $"Image {index + 1}'s description is longer than the 1000 characters allowed, got {length}."
  | TooManyImageDescriptions count ->
    $"There are more descriptions ({count}) than images."
  | MessageBodyTooLong(_, length) ->
    $"A message allows at most 2000 characters, got {length}."
  | VoiceTooLarge(fileName, size) ->
    $"A voice note allows at most 1950 KB; {fileName} is {size} bytes."
  | UnsupportedVoice fileName ->
    $"{fileName} is not an Opus WebM or WAV recording."
  | WrongWaveformCount count ->
    $"A voice note carries 48 loudness bars, got {count}."
  | WaveformBarOutOfRange bar ->
    $"A loudness bar is between 0 and 100, got {bar}."
  | VoiceProhibited VoiceWithBody ->
    "A voice note cannot ride beside a message body."
  | VoiceProhibited VoiceWithImages -> "A voice note cannot ride beside images."
  | SignInFailed message -> message
  | ScheduledInPast _ -> "The scheduled moment must be later than now."
  | ScheduledTooFar _ -> "The scheduled moment allows at most 30 days ahead."
  | TooManyReplyParticipants _ ->
    "A reply may include at most 100 participants across selected recipients and explicit mentions."
  | GuildNameEmpty -> "The display name cannot be empty."
  | GuildNameTooLong _ -> "The name must not be greater than 60 characters."
  | GuildDescriptionEmpty -> "The description cannot be empty."
  | GuildDescriptionTooLong _ ->
    "The description must not be greater than 500 characters."
  | GuildHandleInvalid _ ->
    "Use a display name whose hashtag starts with a letter and contains only letters, numbers and underscores."
  | GuildNameHandleMismatch _ -> "Guild display name doesn't match hashtag"
  | GuildEmojiUnknown emoji -> $"{emoji} is not an emoji the catalog carries."
  | GuildIconTooLarge(fileName, size) ->
    $"The icon is larger than 2 MB; {fileName} is {size} bytes."
  | GuildIconDimensionsTooLarge(fileName, width, height) ->
    $"The icon must be at most {GuildIcons.MaxPixels}×{GuildIcons.MaxPixels} pixels; {fileName} is {width}×{height}."
  | GuildIconUnsupported fileName ->
    $"{fileName} is not a JPEG, PNG, or WebP image."
  | TooManyGuildIcons count -> $"A guild takes at most 1 icon, got {count}."
  | CaptureFailed NoDevice -> "No microphone was found."
  | CaptureFailed Denied -> "The microphone is not allowed to this app."
  | CaptureFailed Busy -> "The microphone is busy with another app."
  | CaptureFailed(AudioFailed message) -> message
