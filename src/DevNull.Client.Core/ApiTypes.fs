module DevNull.Client.Core.ApiTypes

#nowarn "3535"

open System
open System.Text.Json
open System.Text.Json.Nodes
open System.Text.RegularExpressions
open JDeck

type CurrentUser = {
  Id: string
  Handle: string
  Name: string
  AvatarUrl: string option
}

type Lane =
  | LaneIndex of index: int
  | LaneColor of color: string

/// Which platform a stream runs on, as the wire names it.
type LivePlatform =
  | YouTube
  | Twitch

/// One stream a user is live on: the platform, the stream page, the
/// poster's address while the stream runs, and when it ends.
type LiveStream = {
  Platform: LivePlatform
  Url: string
  ThumbnailUrl: string option
  EndsAt: DateTimeOffset
}

type User = {
  Id: string
  Handle: string
  Name: string
  AvatarUrl: string option
  Bio: string option
  Lane: Lane option
  CommitsCount: int option
  FollowersCount: int option
  FollowingCount: int option
  FollowedByFollowingCount: int option
  IsFollowed: bool option
  FollowsYou: bool option
  Live: LiveStream option
}

/// One organization the wire names: the profile a mention suggestion
/// or a search answer carries, its identity lines and counts, and the
/// viewer's follow state the search answer reports.
type Organization = {
  Handle: string
  Name: string
  AvatarUrl: string option
  Bio: string option
  Website: string option
  GithubUrl: string option
  HtmlUrl: string option
  Lane: Lane option
  FollowersCount: int option
  IsFollowed: bool
}

/// One organization a followed-organizations page lists: the row the
/// site's connections page carries, with the viewer's follow state on
/// every row. The counts and the admins the server loads elsewhere
/// stay unread here.
type FollowedOrganization = {
  Handle: string
  Name: string
  AvatarUrl: string option
  Bio: string option
  Lane: Lane option
  IsFollowed: bool
}

/// One issue or pull request a `#number` reference can name: the card
/// the site's own suggestion carries.
type Issue = {
  Number: int
  Title: string
  Url: string
}

/// One mention answer: the people to mention — at most six, the people
/// the viewer follows first — and the organizations beside them, at
/// most three and only once the query has letters.
type MentionResults = {
  Users: User list
  Organizations: Organization list
}

/// One profile search answer: the people and the organizations the
/// term matched.
type ProfileMatches = {
  Users: User list
  Organizations: Organization list
}

/// One language commits may be translated into, as the settings list it:
/// the code the server takes, its English name, and its own name.
type TranslationLanguage = {
  Code: string
  Name: string
  NativeName: string
}

/// Where the person's times show, as the server keeps it: the device's
/// own zone, or a chosen zone that may also show on the profile.
type TimezoneSetting =
  | FollowDevice
  | ZoneOf of id: string * showLocalTime: bool

type Image = {
  Id: string
  Width: int
  Height: int
  Description: string option
  Url: string
}

type CommitStatus =
  | Approved
  | Pending
  | Rejected
  | UnknownStatus of raw: string

module CommitStatuses =

  let parse(raw: string) =
    match raw with
    | "approved" -> Approved
    | "pending" -> Pending
    | "rejected" -> Rejected
    | raw -> UnknownStatus raw

  let wire(status: CommitStatus) =
    match status with
    | Approved -> "approved"
    | Pending -> "pending"
    | Rejected -> "rejected"
    | UnknownStatus raw -> raw

type Segment =
  | TextSegment of text: string
  | CodeSegment of code: string
  | BlockSegment of
    language: string option *
    filename: string option *
    html: string

/// What one mention names. An unknown kind stays raw.
type MentionKind =
  | UserMention
  | OrganizationMention
  | UnknownMention of raw: string

type Mention = {
  Handle: string
  Offset: int
  Length: int
  Kind: MentionKind
}

type GuildSummary = {
  Handle: string
  Name: string
  Emoji: string
  IconUrl: string option
}

/// One body as a translation carries it: the segments a page shows.
type TranslatedBody = {
  BodySegments: Segment list
  PreviewSegments: Segment list option
  GuildMentions: Map<string, GuildSummary>
}

/// One commit in the language the person asked for, as the site shows it.
type CommitTranslation = {
  /// The language this translation is in.
  Language: string
  /// The language the commit was written in, when the site knows it.
  SourceLanguage: string option
  /// The source language's English name, for the notice.
  SourceName: string option
  /// True when the commit is in another language than the one asked for.
  Available: bool
  /// The translated body, or none while the site still works on it.
  Translated: TranslatedBody option
}

/// One translation as the server answered it: the value a page shows, and
/// the server's own JSON for the disk tier.
[<Struct>]
type TranslationPayload = {
  Translation: CommitTranslation option
  Json: string
}

type Embed = {
  Provider: string
  Kind: string
  Src: string
  AspectRatio: string option
  Height: int option
  Poster: string option
}

type LinkPreview = {
  Url: string
  Title: string option
  Description: string option
  ImageUrl: string option
  SiteName: string option
  IsPending: bool
  Embed: Embed option
}

type PollOption = {
  Id: string
  Label: string
  VotesCount: int option
  Voted: bool
  Percentage: int option
  GuildMentions: Map<string, GuildSummary>
}

type Poll = {
  Id: string
  ClosesAt: DateTimeOffset option
  IsClosed: bool
  HasVoted: bool
  TotalVotes: int option
  Options: PollOption list
}

type Tombstone = {
  Id: string
  ParentId: string option
  DeletedAt: DateTimeOffset
  RepliesCount: int option
}

type OrganizationProfile = {
  Handle: string
  Name: string
  AvatarUrl: string option
  Bio: string option
  Location: string option
  Website: string option
  GithubUrl: string option
  HtmlUrl: string
  IsFollowing: bool
  CanClaim: bool
  SettingsUrl: string option
  Lane: Lane option
  FollowersCount: int option
  Admins: User list
}

/// One commit's author: a person, or an organization the wire types.
/// The organization branch carries the profile the organization read
/// decodes.
type Author =
  | Person of User
  | Organization of OrganizationProfile

module Author =

  let id(author: Author) =
    match author with
    | Person user -> user.Id
    | Organization org -> org.Handle

  let handle(author: Author) =
    match author with
    | Person user -> user.Handle
    | Organization org -> org.Handle

  let name(author: Author) =
    match author with
    | Person user -> user.Name
    | Organization org -> org.Name

  let avatarUrl(author: Author) =
    match author with
    | Person user -> user.AvatarUrl
    | Organization org -> org.AvatarUrl

  let lane(author: Author) =
    match author with
    | Person user -> user.Lane
    | Organization org -> org.Lane

  let isOrganization(author: Author) =
    match author with
    | Person _ -> false
    | Organization _ -> true

  let user(author: Author) =
    match author with
    | Person user -> Some user
    | Organization _ -> None

  let organization(author: Author) =
    match author with
    | Person _ -> None
    | Organization org -> Some org

  /// Whether the viewer owns the commit: the author's own, or an
  /// organization the viewer belongs to — any role — matched by
  /// handle, the only join the commit author carries. The server's
  /// rule; the admins-only check it replaces is gone.
  let isOwned(author, viewerId: string, orgHandles: string list) =
    id author = viewerId
    || (isOrganization author && List.contains (handle author) orgHandles)

type Guild = {
  Handle: string
  Name: string
  Emoji: string
  IconUrl: string option
  Description: string option
  MemberCount: int
  IsJoined: bool
  IsMuted: bool
  IsPaused: bool
  HtmlUrl: string
}

type GuildsPage = {
  Items: Guild list
  CurrentPage: int
  LastPage: int
  Total: int
}

type GuildMembersPage = {
  Items: User list
  ModeratorId: string option
  CurrentPage: int
  LastPage: int
  Total: int
}

/// What one guild create or edit answers: the guild published at once,
/// or the server's own words for a change that waits for review.
type GuildOutcome =
  | Published of Guild
  | PendingReview of message: string

type JoinedGuild = {
  Handle: string
  Name: string
  Emoji: string
  IconUrl: string option
  MissedCommits: int
  ReadFrom: DateTimeOffset
  HtmlUrl: string
}

type Commit = {
  Id: string
  ShortHash: string
  Body: string
  BodySegments: Segment list
  PreviewSegments: Segment list option
  Mentions: Mention list
  ParentId: string option
  Parent: CommitNode option
  HtmlUrl: string
  CreatedAt: DateTimeOffset
  StarsCount: int option
  RepliesCount: int option
  Status: CommitStatus
  Author: Author
  Images: Image list
  Starred: bool option
  IsPinned: bool
  PasteisCount: int
  QuotedCommitId: string option
  QuotedCommit: CommitNode option
  Poll: Poll option
  LinkPreview: LinkPreview option
  ReplyPreview: ReplyPreview option
  /// The commit in the person's own language, when translations are on.
  Translation: CommitTranslation option
  Guild: GuildSummary option
  JoinedGuild: string option
  GuildMentions: Map<string, GuildSummary>
}

and CommitNode =
  | LiveCommit of Commit
  | Tombstone of Tombstone

and ReplyPreview = {
  Data: CommitNode list
  NextCursor: string option
}

/// One person a reply may reach, as the thread read's
/// reply_participants carry them.
type ReplyParticipant = { Id: string; Handle: string }

type CommitPage = {
  Commit: Commit
  Ancestors: CommitNode list
  /// The parent's mentioned users minus the viewer and its author; an
  /// older answer without the field answers none.
  ReplyParticipants: ReplyParticipant list
}

type PageLinks = {
  First: string option
  Last: string option
  Prev: string option
  Next: string option
}

type Page<'value> = {
  Items: 'value list
  Links: PageLinks
  Path: string option
  NextCursor: string option
  PrevCursor: string option
  PerPage: int
}

type GuildBoard = {
  Items: CommitNode list
  CurrentPage: int
  PerPage: int
  HasMore: bool
  Guild: Guild
  PinnedCommit: CommitNode option
  CanModerate: bool
}

type Profile = {
  User: User
  Bio: string option
  Company: string option
  Location: string option
  Website: string option
  GithubUrl: string
  HtmlUrl: string
  FeedUrl: string
  CreatedAt: DateTimeOffset
  CommitsCount: int option
  FollowersCount: int option
  FollowingCount: int option
  Lane: Lane option
  /// The bio and company mentions with a page here, by lowercase
  /// handle, so their chips link internally instead of to GitHub.
  BioProfiles: Map<string, string>
}

type ActivityBucket = { Date: string; Count: int }

type Activity = {
  Scale: string
  Buckets: ActivityBucket list
}

type Streaks = { Longest: int; Current: int }

type XpItem = { Count: int; Multiplier: int; Xp: int }

type XpBreakdown = {
  Commits: XpItem
  Streak: XpItem
  StarsReceived: XpItem
  Replies: XpItem
  StarsGiven: XpItem
  Luddite: XpItem
}

type Rank = {
  Rank: string
  Level: int
  MinXp: int
  Description: string
  Achieved: bool
}

type Badge = {
  Id: string
  Name: string
  Description: string
  Icon: string
  Unlocked: bool
  Progress: int
  Target: int
}

type Achievements = {
  Level: int
  Rank: string
  Xp: int
  NextLevelXp: int option
  LevelProgress: int
  XpBreakdown: XpBreakdown
  Ranks: Rank list
  Badges: Badge list
}

type ProfileDetails = {
  Profile: Profile
  IsFollowing: bool
  FollowsYou: bool
  IsMuting: bool
  PasteisReceived: int
  Activity: Activity option
  Streaks: Streaks option
  Achievements: Achievements option
  PinnedCommit: CommitNode option
}

type LogKind =
  | Following
  | Latest
  | Trending

module LogKinds =

  let tryParse(raw: string) =
    match raw with
    | "following" -> Some Following
    | "latest" -> Some Latest
    | "trending" -> Some Trending
    | _ -> None

  let wire(log: LogKind) =
    match log with
    | Following -> "following"
    | Latest -> "latest"
    | Trending -> "trending"

type LogPage = {
  Page: Page<CommitNode>
  Log: LogKind
  IsRanked: bool
  NewCommitsCount: int option
  Suggestions: CommitNode list
}

type ReportReason =
  | Spam
  | Harassment
  | Unsafe
  | Other

module ReportReasons =

  let wire(reason: ReportReason) =
    match reason with
    | Spam -> "spam"
    | Harassment -> "harassment"
    | Unsafe -> "unsafe"
    | Other -> "other"

type LaneChoice =
  | Automatic
  | Palette of index: int
  | Custom of color: string

type LaneError<'e> =
  static abstract InvalidLaneIndex: index: int -> 'e
  static abstract InvalidLaneColor: color: string -> 'e

module LaneChoices =

  let validate<'e when LaneError<'e>>
    (choice: LaneChoice)
    : Result<LaneChoice, 'e> =
    match choice with
    | Automatic -> Ok choice
    | Palette index when index >= 0 && index <= 5 -> Ok choice
    | Palette index -> Error('e.InvalidLaneIndex index)
    | Custom color when Regex.IsMatch(color, "^#[0-9a-f]{6}$") -> Ok choice
    | Custom color -> Error('e.InvalidLaneColor color)

type PollDuration =
  | OneHour
  | OneDay
  | ThreeDays
  | SevenDays

module PollDurations =

  let wire(duration: PollDuration) =
    match duration with
    | OneHour -> 60
    | OneDay -> 1440
    | ThreeDays -> 4320
    | SevenDays -> 10080

type PollConflict =
  | PollOnReply
  | PollOnQuote
  | PollWithImages

type PollError<'e> =
  static abstract TooFewPollOptions: count: int -> 'e
  static abstract TooManyPollOptions: count: int -> 'e
  static abstract PollOptionTooLong: label: string * length: int -> 'e
  static abstract DuplicatePollOption: label: string -> 'e
  static abstract PollProhibited: conflict: PollConflict -> 'e

type PollSpec = {
  Options: string list
  Duration: PollDuration
}

module PollSpecs =

  let maxOptionLength = 50

  let parse<'e when PollError<'e>>
    (options: string list, duration: PollDuration)
    : Result<PollSpec, 'e> =
    let count = List.length options

    if count < 2 then
      Error('e.TooFewPollOptions count)
    elif count > 4 then
      Error('e.TooManyPollOptions count)
    else
      // The server refuses options that repeat ignoring case; the first
      // of a repeated pair names the duplicate.
      let rec duplicate(seen: Set<string>) =
        function
        | [] -> None
        | (label: string) :: rest ->
          let folded = label.ToLowerInvariant()

          if Set.contains folded seen then
            Some label
          else
            duplicate (Set.add folded seen) rest

      match duplicate Set.empty options with
      | Some label -> Error('e.DuplicatePollOption label)
      | None ->
        match
          options |> List.tryFind(fun label -> label.Length > maxOptionLength)
        with
        | Some label -> Error('e.PollOptionTooLong(label, label.Length))
        | None ->
          Ok {
            Options = options
            Duration = duration
          }

  let options(spec: PollSpec) = spec.Options

  let duration(spec: PollSpec) = spec.Duration

type LinkCard =
  | FirstLink
  | NoCard
  | CardOf of url: string

type ScheduledStatus =
  | StillScheduled
  | SubmittedAs of status: CommitStatus
  | CommitDeleted

module ScheduledStatuses =

  let parse(raw: string) =
    match raw with
    | "scheduled" -> StillScheduled
    | "deleted" -> CommitDeleted
    | status -> SubmittedAs(CommitStatuses.parse status)

type ScheduledCommit = {
  Id: string
  Body: string option
  BodySegments: Segment list
  PreviewSegments: Segment list option
  PollOptions: string list option
  ImageCount: int
  ScheduledAt: DateTimeOffset
  SubmittedAt: DateTimeOffset option
  Status: ScheduledStatus
  GuildMentions: Map<string, GuildSummary>
}

type ScheduledPage = {
  Items: ScheduledCommit list
  CurrentPage: int
  LastPage: int
  Total: int
}

type ScheduledMoment = { Moment: DateTimeOffset }

type ScheduledError<'e> =
  static abstract ScheduledInPast: moment: DateTimeOffset -> 'e
  static abstract ScheduledTooFar: moment: DateTimeOffset -> 'e

module ScheduledMoments =

  let maxDays = 30

  let parse<'e when ScheduledError<'e>>
    (now: DateTimeOffset, moment: DateTimeOffset)
    : Result<ScheduledMoment, 'e> =
    if moment <= now then
      Error('e.ScheduledInPast moment)
    elif moment > now.AddDays(float maxDays) then
      Error('e.ScheduledTooFar moment)
    else
      Ok { Moment = moment }

  let moment(scheduled: ScheduledMoment) = scheduled.Moment

  let wire(scheduled: ScheduledMoment) =
    scheduled.Moment.ToString("yyyy-MM-dd'T'HH:mm:sszzz")

type PastelResult = {
  Commit: Commit
  PasteisRemaining: int
  PasteisResetsAt: DateTimeOffset
  AuthorPasteisReceived: int
}

type MuteResult = { User: User; IsMuting: bool }

type BlockResult = { User: User; IsBlocking: bool }

/// What one notification says happened, as the wire names it. An
/// unknown kind stays raw.
type NotificationKind =
  | Followed
  | Replied
  | Quoted
  | Starred
  | Mentioned
  | LeveledUp
  | Approved
  | Rejected
  | FirstCommit
  | UnknownKind of raw: string

module NotificationKinds =

  let parse(raw: string) =
    match raw with
    | "followed" -> Followed
    | "replied" -> Replied
    | "quoted" -> Quoted
    | "starred" -> Starred
    | "mentioned" -> Mentioned
    | "leveled_up" -> LeveledUp
    | "approved" -> Approved
    | "rejected" -> Rejected
    | "first_commit" -> FirstCommit
    | raw -> UnknownKind raw

  let wire(kind: NotificationKind) =
    match kind with
    | Followed -> "followed"
    | Replied -> "replied"
    | Quoted -> "quoted"
    | Starred -> "starred"
    | Mentioned -> "mentioned"
    | LeveledUp -> "leveled_up"
    | Approved -> "approved"
    | Rejected -> "rejected"
    | FirstCommit -> "first_commit"
    | UnknownKind raw -> raw

type Notification = {
  Id: string
  Type: NotificationKind
  SubjectId: string option
  Reason: string option
  ReadAt: DateTimeOffset option
  CreatedAt: DateTimeOffset
  Actor: Author
  Actors: Author list
  Organization: OrganizationProfile option
  GroupId: string
  EventCount: int
  ActorsCount: int
  UnreadCount: int
  Commit: CommitNode option
}

type NotificationPage = {
  Page: Page<Notification>
  FilterType: string
  ReadAt: DateTimeOffset
}

type ErrorCode =
  | InvalidSignature
  | DeviceNotApproved
  | InvalidGrant
  | UserBlocked
  | UserUnavailable
  | OwnCommit
  | CommitUnavailable
  | PasteisExhausted
  | RateLimited
  | GitHubSyncFailed
  | TimedOut
  | Banned
  | CommitRulesRequired
  | GuildPaused
  | Unknown of raw: string

module ErrorCodes =

  let parse(raw: string) =
    match raw with
    | "invalid_signature" -> InvalidSignature
    | "device_not_approved" -> DeviceNotApproved
    | "invalid_grant" -> InvalidGrant
    | "user_blocked" -> UserBlocked
    | "user_unavailable" -> UserUnavailable
    | "own_commit" -> OwnCommit
    | "commit_unavailable" -> CommitUnavailable
    | "pasteis_exhausted" -> PasteisExhausted
    | "rate_limited" -> RateLimited
    | "github_sync_failed" -> GitHubSyncFailed
    | "timed_out" -> TimedOut
    | "banned" -> Banned
    | "commit_rules_required" -> CommitRulesRequired
    | "guild_paused" -> GuildPaused
    | raw -> Unknown raw

  let wire(code: ErrorCode) =
    match code with
    | InvalidSignature -> "invalid_signature"
    | DeviceNotApproved -> "device_not_approved"
    | InvalidGrant -> "invalid_grant"
    | UserBlocked -> "user_blocked"
    | UserUnavailable -> "user_unavailable"
    | OwnCommit -> "own_commit"
    | CommitUnavailable -> "commit_unavailable"
    | PasteisExhausted -> "pasteis_exhausted"
    | RateLimited -> "rate_limited"
    | GitHubSyncFailed -> "github_sync_failed"
    | TimedOut -> "timed_out"
    | Banned -> "banned"
    | CommitRulesRequired -> "commit_rules_required"
    | GuildPaused -> "guild_paused"
    | Unknown raw -> raw

/// One JSON value the decoder could not read.
type DecodeFailure = { Path: string; Message: string }

/// The message and code of one refused request. A body that carries no
/// code leaves the option empty.
type Failure = {
  Message: string
  Code: ErrorCode option
}

/// Which inbox tab one page reads.
type InboxTab =
  | TabOpen
  | TabFetched
  | TabStashed

/// How long one mute lasts, as the server takes it.
type MuteDuration =
  | MuteHour
  | MuteTomorrow
  | MuteWeek
  | MuteForever
  | MuteOff

/// Who the server lets push to the user. An unknown value stays raw.
type RemotesFrom =
  | FromFollowing
  | FromEveryone
  | UnknownRemotesFrom of raw: string

/// One conversation's kind. An unknown kind stays raw.
type ConversationKind =
  | Direct
  | Org
  | UnknownKind of raw: string

/// How far the server lets a push go. An unknown value stays raw.
type PushAccess =
  | PushOpen
  | PushRequest
  | PushWaiting
  | PushRestricted
  | PushClosed
  | UnknownAccess of raw: string

/// One member's role in an org. An unknown role stays raw.
type OrgRole =
  | Maintainer
  | Contributor
  | UnknownRole of raw: string

module OrgRoles =

  let wire(role: OrgRole) =
    match role with
    | Maintainer -> "maintainer"
    | Contributor -> "contributor"
    | UnknownRole raw -> raw

/// One membership's role in an org, as the signed API reports it.
/// An unknown word stays raw.
type MembershipRole =
  | Admin
  | Member
  | UnknownMembershipRole of raw: string

module MembershipRoles =

  let parse(raw: string) =
    match raw with
    | "admin" -> Admin
    | "member" -> Member
    | raw -> UnknownMembershipRole raw

  let wire(role: MembershipRole) =
    match role with
    | Admin -> "admin"
    | Member -> "member"
    | UnknownMembershipRole raw -> raw

/// The event one message records: an org's own changes and a ping. An
/// unknown event stays raw.
type OrgEvent =
  | Created
  | Added
  | Removed
  | Left
  | Renamed
  | Promoted
  | Demoted
  | Inherited
  | Ping
  | UnknownEvent of raw: string

module InboxTabs =

  let wire(tab: InboxTab) =
    match tab with
    | TabOpen -> "open"
    | TabFetched -> "fetched"
    | TabStashed -> "stashed"

module MuteDurations =

  let wire(duration: MuteDuration) =
    match duration with
    | MuteHour -> "hour"
    | MuteTomorrow -> "tomorrow"
    | MuteWeek -> "week"
    | MuteForever -> "forever"
    | MuteOff -> "off"

module RemotesFroms =

  let parse(raw: string) =
    match raw with
    | "following" -> FromFollowing
    | "everyone" -> FromEveryone
    | raw -> UnknownRemotesFrom raw

  let wire(from: RemotesFrom) =
    match from with
    | FromFollowing -> "following"
    | FromEveryone -> "everyone"
    | UnknownRemotesFrom raw -> raw

type Reaction = { UserId: string; Emoji: string }

type ReactionUse = { Emoji: string; Count: int }

type ReactionChange = {
  MessageId: int
  Reactions: Reaction list
}

type VoiceClip = {
  Id: string
  DurationMs: int
  Waveform: int list
  Url: string
}

type MessageParent = {
  Id: int
  UserId: string
  Body: string
  ImagesCount: int
  HasVoice: bool
}

type Message = {
  Id: int
  UserId: string
  ClientId: string
  Body: string
  BodySegments: Segment list
  Mentions: Mention list
  ReplyToId: int option
  ReplyTo: MessageParent option
  LinkPreview: LinkPreview option
  Images: Image list
  Voice: VoiceClip option
  Reactions: Reaction list
  Event: OrgEvent option
  SubjectId: string option
  User: User option
  Subject: User option
  PinnedAt: DateTimeOffset option
  CreatedAt: DateTimeOffset
  GuildMentions: Map<string, GuildSummary>
}

type OrgMember = { User: User; Role: OrgRole option }

type Conversation = {
  Id: string
  Kind: ConversationKind
  Name: string option
  Partner: User option
  Members: OrgMember list option
  LastMessage: Message option
  LastMessageAt: DateTimeOffset option
  Ahead: int
  LastIncomingMessageId: int option
  LastIncomingSender: string option
  PartnerReadThroughId: int
  PartnerReadAt: DateTimeOffset option
  IsArchived: bool
  PinnedAt: DateTimeOffset option
  MutedUntilAt: DateTimeOffset option
}

type Inbox = {
  Conversations: Conversation list
  HasMore: bool
  UnreadCount: int
  RequestsCount: int
  Pins: Map<string, DateTimeOffset option>
}

type ThreadMember = {
  User: User
  Role: OrgRole option
  ReadThroughId: int
}

type Thread = {
  Partner: User
  Messages: Message list
  HasOlder: bool
  ReactionsVersion: int
  ReactionChanges: ReactionChange list
  ReadThroughId: int
  PartnerReadThroughId: int
  PartnerReadAt: DateTimeOffset option
  PartnerTyping: bool
  IsArchived: bool
  PinnedAt: DateTimeOffset option
  MutedUntilAt: DateTimeOffset option
  Access: PushAccess
}

type OrgRef = { Id: string; Name: string option }

type OrgThread = {
  Org: OrgRef
  Messages: Message list
  HasOlder: bool
  ReactionsVersion: int
  ReactionChanges: ReactionChange list
  Pinned: Message list option
  ReadThroughId: int
  Members: ThreadMember list
  Typing: string list
  IsArchived: bool
  PinnedAt: DateTimeOffset option
  MutedUntilAt: DateTimeOffset option
  Role: OrgRole option
  Access: PushAccess
  Mentions: Message list
  MentionsCount: int
}

type RemoteCandidate = { User: User; Reason: string option }

type PinResult = { PinnedAt: DateTimeOffset option }

type ThreadMuteResult = { MutedUntilAt: DateTimeOffset option }

type CreatedOrg = { Id: string }

type CommitPreview = {
  Body: string
  BodySegments: Segment list
  PreviewSegments: Segment list option
  Mentions: Mention list
  GuildMentions: Map<string, GuildSummary>
}

/// The signed-in user's remotes settings, as GET /api/v1/me reports
/// them while remotes are on.
type MeRemotes = {
  From: RemotesFrom
  PullReceipts: bool
  Requests: bool
  Everyone: bool
  UnreadCount: int
}

/// One organization the signed-in account belongs to: its profile
/// identity lines and the viewer's role in it. The follow state, the
/// follower count, and the admins stay unread here.
type MeOrganization = {
  Id: string
  Handle: string
  Name: string
  AvatarUrl: string option
  Bio: string option
  Location: string option
  Website: string option
  GithubUrl: string option
  HtmlUrl: string
  Lane: Lane option
  Role: MembershipRole
}

/// One redeemed device: the user, the unread notifications in the
/// envelope, whether the user shows pastel controls at all, the terms
/// state the app asks on, and the direct-message settings while they
/// are on.
type DeviceSession = {
  User: CurrentUser
  DeviceFingerprint: string
  UnreadNotificationsCount: int
  PasteisMode: bool
  /// Whether translated bodies show by themselves, from the settings read.
  AutomaticTranslation: bool
  TermsVersion: string
  TermsAccepted: bool option
  Remotes: MeRemotes option
  /// The organizations the account may post as, oldest membership
  /// first. Empty with no membership.
  Organizations: MeOrganization list
}

/// What the settings read carries: where times show, the language commits
/// are translated into, whether translations show by themselves, and the
/// languages the person may pick from.
type UserSettings = {
  Timezone: TimezoneSetting
  TranslationLanguage: TranslationLanguage option
  AutomaticTranslation: bool
  Languages: TranslationLanguage list
}

/// The signed-in account, as GET /api/v1/me returns it.
type Me = {
  Profile: Profile
  PasteisMode: bool
  PasteisRemaining: int
  PasteisResetsAt: DateTimeOffset
  PasteisReceived: int
  PreferredLane: Lane option
  AutomaticLane: int
  SponsorsUrl: string option
  GithubSyncedAt: DateTimeOffset option
  TermsVersion: string
  TermsAcceptedAt: DateTimeOffset option
  TermsAccepted: bool
  UnreadNotificationsCount: int
  Remotes: MeRemotes option
  Organizations: MeOrganization list
}

let inline failure path message = { Path = path; Message = message }

let toDecodeFailure(error: JDeck.DecodeError) : DecodeFailure =
  let path =
    match error.property, error.index with
    | Some property, Some index -> $"{property}[{index}]"
    | Some property, None -> property
    | None, Some index -> $"[{index}]"
    | None, None -> "$"

  { Path = path; Message = error.message }

let parseBody
  (body: string)
  (decoder: JDeck.Decoder<'value>)
  : Result<'value, DecodeFailure> =
  try
    JDeck.Decoding.fromString(body, decoder) |> Result.mapError toDecodeFailure
  with
  // JDeck answers a mistyped field with an exception — a list field
  // handed an object throws InvalidOperationException, a malformed
  // number a JsonException — and a payload that cannot be read is a
  // decode failure, never a faulted command.
  | :? JsonException as ex -> Error(failure "$" ex.Message)
  | :? InvalidOperationException as ex -> Error(failure "$" ex.Message)

let inline optionalDecoder
  (decoder: JDeck.Decoder<'value>)
  (element: JsonElement)
  : Result<'value option, JDeck.DecodeError> =
  JDeck.Decode.Decode.oneOf
    [
      fun el -> JDeck.Decode.Optional.unit el |> Result.map(fun _ -> None)
      fun el -> decoder el |> Result.map Some
    ]
    element

let inline optionalListDecoder
  (decoder: JDeck.Decoder<'value>)
  (element: JsonElement)
  : Result<'value list option, JDeck.DecodeError> =
  optionalDecoder (JDeck.Decode.Decode.list(fun _ item -> decoder item)) element

let laneDecoder(element: JsonElement) : Result<Lane, JDeck.DecodeError> =
  JDeck.Decode.Decode.oneOf
    [
      fun el -> Required.int el |> Result.map LaneIndex
      fun el -> Required.string el |> Result.map LaneColor
    ]
    element

let statusDecoder
  (element: JsonElement)
  : Result<CommitStatus, JDeck.DecodeError> =
  Required.string element |> Result.map CommitStatuses.parse

let logKindDecoder(element: JsonElement) : Result<LogKind, JDeck.DecodeError> =
  Required.string element
  |> Result.bind(fun raw ->
    match LogKinds.tryParse raw with
    | Some log -> Ok log
    | None ->
      JDeck.DecodeError.ofError<LogKind>(
        element.Clone(),
        $"Unknown log '{raw}'."
      )
      |> Error)

module LivePlatforms =

  let wire(platform: LivePlatform) =
    match platform with
    | YouTube -> "youtube"
    | Twitch -> "twitch"

  let parse(raw: string) : LivePlatform option =
    match raw with
    | "youtube" -> Some YouTube
    | "twitch" -> Some Twitch
    | _ -> None

  // The hosts a YouTube stream link may wear; the same list the
  // server's embed check uses.
  let youtubeHosts = [
    "youtube.com"
    "www.youtube.com"
    "m.youtube.com"
    "music.youtube.com"
  ]

  // The hosts a Twitch channel link may wear.
  let twitchHosts = [ "twitch.tv"; "www.twitch.tv"; "m.twitch.tv" ]

  // The channel paths Twitch serves as pages of its own.
  let twitchReserved = [
    "directory"
    "downloads"
    "drops"
    "friends"
    "inventory"
    "jobs"
    "login"
    "messages"
    "p"
    "prime"
    "search"
    "settings"
    "signup"
    "store"
    "subscriptions"
    "turbo"
    "videos"
    "wallet"
  ]

  let videoIdPattern = Regex(@"^[A-Za-z0-9_-]{11}$")

  let playlistPattern = Regex(@"^[A-Za-z0-9_-]+$")

  // The "k=v&..." of a link, each side URL decoded, as the server
  // reads it.
  let queryOf(query: string) : Map<string, string> =
    query.Split('&')
    |> Array.choose(fun (pair: string) ->
      let parts = pair.Split('=', 2)

      match parts with
      | [| key; value |] ->
        Some(Uri.UnescapeDataString(key), Uri.UnescapeDataString(value))
      | _ -> None)
    |> Map.ofArray

  // Whether the link plays one YouTube video: the server's embed
  // answer decides, so the short host, the watch page, the playlist
  // page, and the embed, live, and shorts paths are the only links.
  let isYouTubeLink(uri: Uri) : bool =
    let host = uri.Host.ToLowerInvariant()
    let path = uri.AbsolutePath.TrimEnd('/')
    let query = uri.Query.TrimStart('?') |> queryOf

    if host = "youtu.be" then
      videoIdPattern.IsMatch(path.TrimStart('/'))
    elif List.contains host youtubeHosts then
      match path with
      | "/watch" -> query.TryFind "v" |> Option.exists videoIdPattern.IsMatch
      | "/playlist" ->
        query.TryFind "list" |> Option.exists playlistPattern.IsMatch
      | _ ->
        let parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries)

        parts.Length = 2
        && List.contains parts[0] [ "embed"; "live"; "shorts" ]
        && videoIdPattern.IsMatch parts[1]
    else
      false

  // Whether the link points at a Twitch channel: the hosts above and
  // one 3-to-25 word path that is not a page of Twitch's own.
  let isTwitchChannel(uri: Uri) : bool =
    let host = uri.Host.ToLowerInvariant()
    let path = uri.AbsolutePath.TrimEnd('/')

    if not(List.contains host twitchHosts) then
      false
    else
      let parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries)

      if parts.Length <> 1 then
        false
      else
        let channel = parts[0].ToLowerInvariant()

        channel.Length >= 3
        && channel.Length <= 25
        && channel
           |> Seq.forall(fun c ->
             c >= 'a' && c <= 'z' || c >= '0' && c <= '9' || c = '_')
        && not(List.contains channel twitchReserved)

  // The platform a stream link points to, if any: the same
  // acceptance the server's drivers use.
  let forUrl(url: string) : LivePlatform option =
    match Uri.TryCreate(url, UriKind.Absolute) with
    | true, uri ->
      match Option.ofObj uri with
      | None -> None
      | Some parsed ->
        if isYouTubeLink parsed then Some YouTube
        elif isTwitchChannel parsed then Some Twitch
        else None
    | false, _ -> None

  // The longest a stream may show as live, in hours.
  let maxHours = 12

  // The hour count a stream lasts: the dialog's slider already
  // cannot leave 1 to 12, and the parse refuses the rest.
  let tryParseHours(hours: int) : int option =
    if hours >= 1 && hours <= maxHours then Some hours else None

let liveStreamDecoder(element: JsonElement) = decode {
  let! platform =
    Required.Property.get ("platform", Required.string) element
    |> Result.bind(fun raw ->
      match LivePlatforms.parse raw with
      | Some platform -> Ok platform
      | None ->
        JDeck.DecodeError.ofError<LivePlatform>(
          element.Clone(),
          $"Unknown live platform '{raw}'."
        )
        |> Error)

  let! url = Required.Property.get ("url", Required.string) element

  let! thumbnailUrl =
    Optional.Property.get ("thumbnail_url", Optional.string) element
    |> Result.map Option.flatten

  let! endsAt =
    Required.Property.get ("ends_at", Required.dateTimeOffset) element

  return {
    Platform = platform
    Url = url
    ThumbnailUrl = thumbnailUrl
    EndsAt = endsAt
  }
}

let userDecoder(element: JsonElement) = decode {
  let! id = Required.Property.get ("id", Required.string) element
  let! handle = Required.Property.get ("handle", Required.string) element
  let! name = Required.Property.get ("name", Required.string) element

  let! avatarUrl =
    Optional.Property.get ("avatar_url", Optional.string) element
    |> Result.map Option.flatten

  let! bio =
    Optional.Property.get ("bio", Optional.string) element
    |> Result.map Option.flatten

  let! lane =
    Optional.Property.get ("lane", optionalDecoder laneDecoder) element
    |> Result.map Option.flatten

  let! commitsCount =
    Optional.Property.get ("commits_count", Optional.int) element
    |> Result.map Option.flatten

  let! followersCount =
    Optional.Property.get ("followers_count", Optional.int) element
    |> Result.map Option.flatten

  let! followingCount =
    Optional.Property.get ("following_count", Optional.int) element
    |> Result.map Option.flatten

  let! followedByFollowingCount =
    Optional.Property.get ("followed_by_following_count", Optional.int) element
    |> Result.map Option.flatten

  let! isFollowed =
    Optional.Property.get ("is_followed", Optional.boolean) element
    |> Result.map Option.flatten

  let! followsYou =
    Optional.Property.get ("follows_you", Optional.boolean) element
    |> Result.map Option.flatten

  let! live =
    Optional.Property.get ("live", optionalDecoder liveStreamDecoder) element
    |> Result.map Option.flatten

  return {
    Id = id
    Handle = handle
    Name = name
    AvatarUrl = avatarUrl
    Bio = bio
    Lane = lane
    CommitsCount = commitsCount
    FollowersCount = followersCount
    FollowingCount = followingCount
    FollowedByFollowingCount = followedByFollowingCount
    IsFollowed = isFollowed
    FollowsYou = followsYou
    Live = live
  }
}

let followedOrganizationDecoder(element: JsonElement) = decode {
  let! handle = Required.Property.get ("handle", Required.string) element
  let! name = Required.Property.get ("name", Required.string) element

  let! avatarUrl =
    Optional.Property.get ("avatar_url", Optional.string) element
    |> Result.map Option.flatten

  let! bio =
    Optional.Property.get ("bio", Optional.string) element
    |> Result.map Option.flatten

  let! lane =
    Optional.Property.get ("lane", optionalDecoder laneDecoder) element
    |> Result.map Option.flatten

  let! isFollowed =
    Required.Property.get ("is_followed", Required.boolean) element

  return {
    Handle = handle
    Name = name
    AvatarUrl = avatarUrl
    Bio = bio
    Lane = lane
    IsFollowed = isFollowed
  }
}

let imageDecoder(element: JsonElement) = decode {
  let! id = Required.Property.get ("id", Required.string) element
  let! width = Required.Property.get ("width", Required.int) element
  let! height = Required.Property.get ("height", Required.int) element

  let! description =
    Optional.Property.get ("description", Optional.string) element
    |> Result.map Option.flatten

  let! url = Required.Property.get ("url", Required.string) element

  return {
    Id = id
    Width = width
    Height = height
    Description = description
    Url = url
  }
}

let segmentDecoder(element: JsonElement) : Result<Segment, JDeck.DecodeError> =
  match Required.Property.get ("type", Required.string) element with
  | Error error -> Error error
  | Ok "text" -> decode {
      let! text = Required.Property.get ("text", Required.string) element
      return TextSegment text
    }
  | Ok "code" -> decode {
      let! code = Required.Property.get ("code", Required.string) element
      return CodeSegment code
    }
  | Ok "block" -> decode {
      let! language =
        Optional.Property.get ("language", Optional.string) element
        |> Result.map Option.flatten

      let! filename =
        Optional.Property.get ("filename", Optional.string) element
        |> Result.map Option.flatten

      let! html = Required.Property.get ("html", Required.string) element
      return BlockSegment(language, filename, html)
    }
  | Ok other ->
    JDeck.DecodeError.ofError<Segment>(
      element.Clone(),
      $"Unknown segment type '{other}'."
    )
    |> Error

let mentionKindDecoder
  (element: JsonElement)
  : Result<MentionKind, JDeck.DecodeError> =
  Required.string element
  |> Result.map(fun raw ->
    match raw with
    | "user" -> UserMention
    | "organization" -> OrganizationMention
    | raw -> UnknownMention raw)

let mentionDecoder(element: JsonElement) = decode {
  let! handle = Required.Property.get ("handle", Required.string) element
  let! offset = Required.Property.get ("offset", Required.int) element
  let! length = Required.Property.get ("length", Required.int) element
  let! kind = Required.Property.get ("kind", mentionKindDecoder) element

  return {
    Handle = handle
    Offset = offset
    Length = length
    Kind = kind
  }
}

let guildSummaryDecoder
  (element: JsonElement)
  : Result<GuildSummary, JDeck.DecodeError> = decode {
  let! handle = Required.Property.get ("handle", Required.string) element
  let! name = Required.Property.get ("name", Required.string) element

  let! emoji =
    Optional.Property.get ("emoji", Optional.string) element
    |> Result.map(Option.flatten >> Option.defaultValue "")

  let! iconUrl =
    Optional.Property.get ("icon_url", Optional.string) element
    |> Result.map Option.flatten

  return {
    Handle = handle
    Name = name
    Emoji = emoji
    IconUrl = iconUrl
  }
}

// The guilds one body's hashtags name, keyed by lowercase handle.
// Empty sets arrive as an empty array, an empty object, or null;
// unreadable values yield an empty map rather than failing the
// enclosing commit, message, poll, preview, or scheduled item.
let guildMentionsDecoder
  (element: JsonElement)
  : Result<Map<string, GuildSummary>, JDeck.DecodeError> =
  match element.ValueKind with
  | JsonValueKind.Object ->
    element.EnumerateObject()
    |> Seq.choose(fun property ->
      match guildSummaryDecoder property.Value with
      | Ok summary -> Some(property.Name, summary)
      | Error _ -> None)
    |> Map.ofSeq
    |> Ok
  | _ -> Ok Map.empty

let translatedBodyDecoder(element: JsonElement) = decode {
  let! bodySegments =
    Required.Property.list ("body_segments", segmentDecoder) element

  let! previewSegments =
    Optional.Property.get
      ("preview_segments", optionalListDecoder segmentDecoder)
      element
    |> Result.map Option.flatten

  let! guildMentions =
    Optional.Property.get ("guild_mentions", guildMentionsDecoder) element
    |> Result.map(Option.defaultValue Map.empty)

  return {
    BodySegments = bodySegments
    PreviewSegments = previewSegments
    GuildMentions = guildMentions
  }
}

let commitTranslationDecoder(element: JsonElement) = decode {
  let! language = Required.Property.get ("language", Required.string) element

  let! sourceLanguage =
    Optional.Property.get ("source_language", Optional.string) element
    |> Result.map Option.flatten

  let! sourceName =
    Optional.Property.get ("source_name", Optional.string) element
    |> Result.map Option.flatten

  let! available = Required.Property.get ("available", Required.boolean) element

  let! translated =
    Optional.Property.get
      ("translated", optionalDecoder translatedBodyDecoder)
      element
    |> Result.map Option.flatten

  return {
    Language = language
    SourceLanguage = sourceLanguage
    SourceName = sourceName
    Available = available
    Translated = translated
  }
}

let translationLanguageDecoder(element: JsonElement) = decode {
  let! code = Required.Property.get ("code", Required.string) element
  let! name = Required.Property.get ("name", Required.string) element

  let! nativeName =
    Required.Property.get ("native_name", Required.string) element

  return {
    Code = code
    Name = name
    NativeName = nativeName
  }
}

let userSettingsDecoder(element: JsonElement) = decode {
  let! timezone = Required.Property.get ("timezone", Optional.string) element

  let! showLocalTime =
    Required.Property.get ("show_local_time", Required.boolean) element

  let! translationLanguage =
    Optional.Property.get ("translation_language", Optional.string) element
    |> Result.map Option.flatten

  let! automaticTranslation =
    Required.Property.get ("automatic_translation", Required.boolean) element

  let! languages =
    Required.Property.list
      ("translation_languages", translationLanguageDecoder)
      element

  return {
    Timezone =
      match timezone with
      | Some id -> ZoneOf(id, showLocalTime)
      | None -> FollowDevice
    TranslationLanguage =
      translationLanguage
      |> Option.map(fun code ->
        languages
        |> List.tryFind(fun language -> language.Code = code)
        |> Option.defaultValue {
          Code = code
          Name = code
          NativeName = code
        })
    AutomaticTranslation = automaticTranslation
    Languages = languages
  }
}

let embedDecoder(element: JsonElement) = decode {
  let! provider = Required.Property.get ("provider", Required.string) element
  let! kind = Required.Property.get ("kind", Required.string) element
  let! src = Required.Property.get ("src", Required.string) element

  let! aspectRatio =
    Optional.Property.get ("aspect_ratio", Optional.string) element
    |> Result.map Option.flatten

  let! height =
    Optional.Property.get ("height", Optional.int) element
    |> Result.map Option.flatten

  let! poster =
    Optional.Property.get ("poster", Optional.string) element
    |> Result.map Option.flatten

  return {
    Provider = provider
    Kind = kind
    Src = src
    AspectRatio = aspectRatio
    Height = height
    Poster = poster
  }
}

let linkPreviewDecoder(element: JsonElement) = decode {
  let! url = Required.Property.get ("url", Required.string) element

  let! title =
    Optional.Property.get ("title", Optional.string) element
    |> Result.map Option.flatten

  let! description =
    Optional.Property.get ("description", Optional.string) element
    |> Result.map Option.flatten

  let! imageUrl =
    Optional.Property.get ("image_url", Optional.string) element
    |> Result.map Option.flatten

  let! siteName =
    Optional.Property.get ("site_name", Optional.string) element
    |> Result.map Option.flatten

  let! isPending =
    Required.Property.get ("is_pending", Required.boolean) element

  let! embed =
    Optional.Property.get ("embed", optionalDecoder embedDecoder) element
    |> Result.map Option.flatten

  return {
    Url = url
    Title = title
    Description = description
    ImageUrl = imageUrl
    SiteName = siteName
    IsPending = isPending
    Embed = embed
  }
}

let pollOptionDecoder(element: JsonElement) = decode {
  let! id = Required.Property.get ("id", Required.string) element
  let! label = Required.Property.get ("label", Required.string) element

  let! votesCount =
    Optional.Property.get ("votes_count", Optional.int) element
    |> Result.map Option.flatten

  let! voted = Required.Property.get ("voted", Required.boolean) element

  let! percentage =
    Optional.Property.get ("percentage", Optional.int) element
    |> Result.map Option.flatten

  let! guildMentions =
    Optional.Property.get ("guild_mentions", guildMentionsDecoder) element
    |> Result.map(Option.defaultValue Map.empty)

  return {
    Id = id
    Label = label
    VotesCount = votesCount
    Voted = voted
    Percentage = percentage
    GuildMentions = guildMentions
  }
}

let pollDecoder(element: JsonElement) = decode {
  let! id = Required.Property.get ("id", Required.string) element

  let! closesAt =
    Optional.Property.get ("closes_at", Optional.dateTimeOffset) element
    |> Result.map Option.flatten

  let! isClosed = Required.Property.get ("is_closed", Required.boolean) element

  let! hasVoted = Required.Property.get ("has_voted", Required.boolean) element

  let! totalVotes =
    Optional.Property.get ("total_votes", Optional.int) element
    |> Result.map Option.flatten

  let! options = Required.Property.list ("options", pollOptionDecoder) element

  return {
    Id = id
    ClosesAt = closesAt
    IsClosed = isClosed
    HasVoted = hasVoted
    TotalVotes = totalVotes
    Options = options
  }
}

let activityBucketDecoder(element: JsonElement) = decode {
  let! date = Required.Property.get ("date", Required.string) element
  let! count = Required.Property.get ("count", Required.int) element
  return { Date = date; Count = count }
}

let activityDecoder(element: JsonElement) = decode {
  let! scale = Required.Property.get ("scale", Required.string) element

  let! buckets =
    Required.Property.list ("buckets", activityBucketDecoder) element

  return { Scale = scale; Buckets = buckets }
}

let streaksDecoder(element: JsonElement) = decode {
  let! longest = Required.Property.get ("longest", Required.int) element
  let! current = Required.Property.get ("current", Required.int) element
  return { Longest = longest; Current = current }
}

let xpItemDecoder(element: JsonElement) = decode {
  let! count = Required.Property.get ("count", Required.int) element
  let! multiplier = Required.Property.get ("multiplier", Required.int) element
  let! xp = Required.Property.get ("xp", Required.int) element

  return {
    Count = count
    Multiplier = multiplier
    Xp = xp
  }
}

let xpBreakdownDecoder(element: JsonElement) = decode {
  let! commits = Required.Property.get ("commits", xpItemDecoder) element
  let! streak = Required.Property.get ("streak", xpItemDecoder) element

  let! starsReceived =
    Required.Property.get ("stars_received", xpItemDecoder) element

  let! replies = Required.Property.get ("replies", xpItemDecoder) element

  let! starsGiven = Required.Property.get ("stars_given", xpItemDecoder) element

  let! luddite = Required.Property.get ("luddite", xpItemDecoder) element

  return {
    Commits = commits
    Streak = streak
    StarsReceived = starsReceived
    Replies = replies
    StarsGiven = starsGiven
    Luddite = luddite
  }
}

let rankDecoder(element: JsonElement) = decode {
  let! rank = Required.Property.get ("rank", Required.string) element
  let! level = Required.Property.get ("level", Required.int) element
  let! minXp = Required.Property.get ("min_xp", Required.int) element

  let! description =
    Required.Property.get ("description", Required.string) element

  let! achieved = Required.Property.get ("achieved", Required.boolean) element

  return {
    Rank = rank
    Level = level
    MinXp = minXp
    Description = description
    Achieved = achieved
  }
}

let badgeDecoder(element: JsonElement) = decode {
  let! id = Required.Property.get ("id", Required.string) element
  let! name = Required.Property.get ("name", Required.string) element

  let! description =
    Required.Property.get ("description", Required.string) element

  let! icon = Required.Property.get ("icon", Required.string) element
  let! unlocked = Required.Property.get ("unlocked", Required.boolean) element
  let! progress = Required.Property.get ("progress", Required.int) element
  let! target = Required.Property.get ("target", Required.int) element

  return {
    Id = id
    Name = name
    Description = description
    Icon = icon
    Unlocked = unlocked
    Progress = progress
    Target = target
  }
}

let achievementsDecoder(element: JsonElement) = decode {
  let! level = Required.Property.get ("level", Required.int) element
  let! rank = Required.Property.get ("rank", Required.string) element
  let! xp = Required.Property.get ("xp", Required.int) element

  let! nextLevelXp =
    Optional.Property.get ("next_level_xp", Optional.int) element
    |> Result.map Option.flatten

  let! levelProgress =
    Required.Property.get ("level_progress", Required.int) element

  let! xpBreakdown =
    Required.Property.get ("xp_breakdown", xpBreakdownDecoder) element

  let! ranks = Required.Property.list ("ranks", rankDecoder) element
  let! badges = Required.Property.list ("badges", badgeDecoder) element

  return {
    Level = level
    Rank = rank
    Xp = xp
    NextLevelXp = nextLevelXp
    LevelProgress = levelProgress
    XpBreakdown = xpBreakdown
    Ranks = ranks
    Badges = badges
  }
}

let profileDecoder(element: JsonElement) = decode {
  let! user = userDecoder element

  let! bio =
    Optional.Property.get ("bio", Optional.string) element
    |> Result.map Option.flatten

  let! company =
    Optional.Property.get ("company", Optional.string) element
    |> Result.map Option.flatten

  let! location =
    Optional.Property.get ("location", Optional.string) element
    |> Result.map Option.flatten

  let! website =
    Optional.Property.get ("website", Optional.string) element
    |> Result.map Option.flatten

  let! githubUrl = Required.Property.get ("github_url", Required.string) element
  let! htmlUrl = Required.Property.get ("html_url", Required.string) element
  let! feedUrl = Required.Property.get ("feed_url", Required.string) element

  let! createdAt =
    Required.Property.get ("created_at", Required.dateTimeOffset) element

  let! commitsCount =
    Optional.Property.get ("commits_count", Optional.int) element
    |> Result.map Option.flatten

  let! followersCount =
    Optional.Property.get ("followers_count", Optional.int) element
    |> Result.map Option.flatten

  let! followingCount =
    Optional.Property.get ("following_count", Optional.int) element
    |> Result.map Option.flatten

  let! lane =
    Optional.Property.get ("lane", optionalDecoder laneDecoder) element
    |> Result.map Option.flatten

  // Which bio mentions have a page here, by lowercase handle, as the
  // user read sends them. A missing or malformed map is no map.
  let! bioProfiles =
    match Optional.Property.map ("bio_profiles", Optional.string) element with
    | Ok(Some profiles) ->
      profiles
      |> Map.toList
      |> List.choose(fun (handle, value) ->
        value |> Option.map(fun target -> handle, target))
      |> Map.ofList
      |> Ok
    | _ -> Ok Map.empty

  return {
    User = user
    Bio = bio
    Company = company
    Location = location
    Website = website
    GithubUrl = githubUrl
    HtmlUrl = htmlUrl
    FeedUrl = feedUrl
    CreatedAt = createdAt
    CommitsCount = commitsCount
    FollowersCount = followersCount
    FollowingCount = followingCount
    Lane = lane
    BioProfiles = bioProfiles
  }
}

let tombstoneDecoder(element: JsonElement) = decode {
  let! id = Required.Property.get ("id", Required.string) element

  let! parentId = Required.Property.get ("parent_id", Optional.string) element

  let! deletedAt =
    Required.Property.get ("deleted_at", Required.dateTimeOffset) element

  let! repliesCount =
    Optional.Property.get ("replies_count", Optional.int) element
    |> Result.map Option.flatten

  return {
    Id = id
    ParentId = parentId
    DeletedAt = deletedAt
    RepliesCount = repliesCount
  }
}

let organizationProfileDecoder(element: JsonElement) = decode {
  let! handle = Required.Property.get ("handle", Required.string) element
  let! name = Required.Property.get ("name", Required.string) element

  let! avatarUrl =
    Optional.Property.get ("avatar_url", Optional.string) element
    |> Result.map Option.flatten

  let! bio =
    Optional.Property.get ("bio", Optional.string) element
    |> Result.map Option.flatten

  let! location =
    Optional.Property.get ("location", Optional.string) element
    |> Result.map Option.flatten

  let! website =
    Optional.Property.get ("website", Optional.string) element
    |> Result.map Option.flatten

  let! githubUrl =
    Optional.Property.get ("github_url", Optional.string) element
    |> Result.map Option.flatten

  let! htmlUrl = Required.Property.get ("html_url", Required.string) element

  let! isFollowing =
    Optional.Property.get ("is_following", Optional.boolean) element
    |> Result.map Option.flatten

  let! canClaim =
    Optional.Property.get ("can_claim", Optional.boolean) element
    |> Result.map Option.flatten

  let! settingsUrl =
    Optional.Property.get ("settings_url", Optional.string) element
    |> Result.map Option.flatten

  let! lane =
    Optional.Property.get ("lane", optionalDecoder laneDecoder) element
    |> Result.map Option.flatten

  let! followersCount =
    Optional.Property.get ("followers_count", Optional.int) element
    |> Result.map Option.flatten

  let! admins =
    Optional.Property.get ("admins", optionalListDecoder userDecoder) element
    |> Result.map Option.flatten

  return {
    Handle = handle
    Name = name
    AvatarUrl = avatarUrl
    Bio = bio
    Location = location
    Website = website
    GithubUrl = githubUrl
    HtmlUrl = htmlUrl
    IsFollowing = Option.defaultValue false isFollowing
    CanClaim = Option.defaultValue false canClaim
    SettingsUrl = settingsUrl
    Lane = lane
    FollowersCount = followersCount
    Admins = Option.defaultValue [] admins
  }
}


let guildDecoder(element: JsonElement) : Result<Guild, JDeck.DecodeError> =
  decode {
    let! handle = Required.Property.get ("handle", Required.string) element
    let! name = Required.Property.get ("name", Required.string) element
    let! emoji = Required.Property.get ("emoji", Required.string) element

    let! iconUrl =
      Optional.Property.get ("icon_url", Optional.string) element
      |> Result.map Option.flatten

    let! description =
      Optional.Property.get ("description", Optional.string) element
      |> Result.map Option.flatten

    let! memberCount =
      Required.Property.get ("member_count", Required.int) element

    let! isJoined =
      Optional.Property.get ("is_joined", Optional.boolean) element
      |> Result.map Option.flatten

    let! isMuted =
      Optional.Property.get ("is_muted", Optional.boolean) element
      |> Result.map Option.flatten

    let! isPaused =
      Optional.Property.get ("is_paused", Optional.boolean) element
      |> Result.map Option.flatten

    let! htmlUrl = Required.Property.get ("html_url", Required.string) element

    return {
      Handle = handle
      Name = name
      Emoji = emoji
      IconUrl = iconUrl
      Description = description
      MemberCount = memberCount
      IsJoined = Option.defaultValue false isJoined
      IsMuted = Option.defaultValue false isMuted
      IsPaused = Option.defaultValue false isPaused
      HtmlUrl = htmlUrl
    }
  }

let joinedGuildDecoder
  (element: JsonElement)
  : Result<JoinedGuild, JDeck.DecodeError> = decode {
  let! handle = Required.Property.get ("handle", Required.string) element
  let! name = Required.Property.get ("name", Required.string) element

  let! emoji =
    Optional.Property.get ("emoji", Optional.string) element
    |> Result.map(Option.flatten >> Option.defaultValue "")

  let! iconUrl =
    Optional.Property.get ("icon_url", Optional.string) element
    |> Result.map Option.flatten

  let! missedCommits =
    Optional.Property.get ("missed_commits", Optional.int) element
    |> Result.map(Option.flatten >> Option.defaultValue 0)

  let! readFrom =
    Required.Property.get ("read_from", Required.dateTimeOffset) element

  let! htmlUrl =
    Optional.Property.get ("html_url", Optional.string) element
    |> Result.map(Option.flatten >> Option.defaultValue "")

  return {
    Handle = handle
    Name = name
    Emoji = emoji
    IconUrl = iconUrl
    MissedCommits = missedCommits
    ReadFrom = readFrom
    HtmlUrl = htmlUrl
  }
}

let authorDecoder(element: JsonElement) = decode {
  let! kind =
    Optional.Property.get ("type", Optional.string) element
    |> Result.map Option.flatten

  let author =
    match kind with
    | Some "organization" ->
      organizationProfileDecoder element |> Result.map Organization
    | _ -> userDecoder element |> Result.map Person

  return! author
}

let rec commitDecoder
  (element: JsonElement)
  : Result<Commit, JDeck.DecodeError> = decode {
  let! id = Required.Property.get ("id", Required.string) element
  let! shortHash = Required.Property.get ("short_hash", Required.string) element
  let! body = Required.Property.get ("body", Required.string) element

  let! bodySegments =
    Required.Property.list ("body_segments", segmentDecoder) element

  let! previewSegments =
    Optional.Property.get
      ("preview_segments", optionalListDecoder segmentDecoder)
      element
    |> Result.map Option.flatten

  let! mentions = Required.Property.list ("mentions", mentionDecoder) element

  let! parentId = Required.Property.get ("parent_id", Optional.string) element

  let! parent =
    Optional.Property.get ("parent", optionalDecoder commitNodeDecoder) element
    |> Result.map Option.flatten

  let! htmlUrl = Required.Property.get ("html_url", Required.string) element

  let! createdAt =
    Required.Property.get ("created_at", Required.dateTimeOffset) element

  let! starsCount =
    Optional.Property.get ("stars_count", Optional.int) element
    |> Result.map Option.flatten

  let! repliesCount =
    Optional.Property.get ("replies_count", Optional.int) element
    |> Result.map Option.flatten

  let! status = Required.Property.get ("status", statusDecoder) element
  let! author = Required.Property.get ("author", authorDecoder) element

  let! images =
    Optional.Property.get ("images", optionalListDecoder imageDecoder) element
    |> Result.map Option.flatten

  let! starred =
    Optional.Property.get ("starred", Optional.boolean) element
    |> Result.map Option.flatten

  let! isPinned = Required.Property.get ("is_pinned", Required.boolean) element

  let! pasteisCount =
    Required.Property.get ("pasteis_count", Required.int) element

  let! quotedCommitId =
    Required.Property.get ("quoted_commit_id", Optional.string) element

  let! quotedCommit =
    Optional.Property.get
      ("quoted_commit", optionalDecoder commitNodeDecoder)
      element
    |> Result.map Option.flatten

  let! poll =
    Optional.Property.get ("poll", optionalDecoder pollDecoder) element
    |> Result.map Option.flatten

  let! linkPreview =
    Optional.Property.get
      ("link_preview", optionalDecoder linkPreviewDecoder)
      element
    |> Result.map Option.flatten

  let! replyPreview =
    Optional.Property.get
      ("reply_preview", optionalDecoder replyPreviewDecoder)
      element
    |> Result.map Option.flatten

  let! translation =
    Optional.Property.get
      ("translation", optionalDecoder commitTranslationDecoder)
      element
    |> Result.map Option.flatten

  let! guild =
    Optional.Property.get ("guild", optionalDecoder guildSummaryDecoder) element
    |> Result.map Option.flatten

  let! joinedGuild =
    Optional.Property.get ("joined_guild", Optional.string) element
    |> Result.map Option.flatten

  let! guildMentions =
    Optional.Property.get ("guild_mentions", guildMentionsDecoder) element
    |> Result.map(Option.defaultValue Map.empty)

  return {
    Id = id
    ShortHash = shortHash
    Body = body
    BodySegments = bodySegments
    PreviewSegments = previewSegments
    Mentions = mentions
    ParentId = parentId
    Parent = parent
    HtmlUrl = htmlUrl
    CreatedAt = createdAt
    StarsCount = starsCount
    RepliesCount = repliesCount
    Status = status
    Author = author
    Images = Option.defaultValue [] images
    Starred = starred
    IsPinned = isPinned
    PasteisCount = pasteisCount
    QuotedCommitId = quotedCommitId
    QuotedCommit = quotedCommit
    Poll = poll
    LinkPreview = linkPreview
    ReplyPreview = replyPreview
    Translation = translation
    Guild = guild
    JoinedGuild = joinedGuild
    GuildMentions = guildMentions
  }
}

and replyPreviewDecoder
  (element: JsonElement)
  : Result<ReplyPreview, JDeck.DecodeError> = decode {
  let! data = Required.Property.list ("data", commitNodeDecoder) element

  let! nextCursor =
    Required.Property.get ("next_cursor", Optional.string) element

  return { Data = data; NextCursor = nextCursor }
}

and commitNodeDecoder
  (element: JsonElement)
  : Result<CommitNode, JDeck.DecodeError> =
  match Optional.Property.get ("deleted_at", Optional.string) element with
  | Ok(Some(Some _)) -> tombstoneDecoder element |> Result.map Tombstone
  | _ -> commitDecoder element |> Result.map LiveCommit

let pageLinksDecoder(element: JsonElement) = decode {
  let! first =
    Optional.Property.get ("first", Optional.string) element
    |> Result.map Option.flatten

  let! last =
    Optional.Property.get ("last", Optional.string) element
    |> Result.map Option.flatten

  let! prev =
    Optional.Property.get ("prev", Optional.string) element
    |> Result.map Option.flatten

  let! next =
    Optional.Property.get ("next", Optional.string) element
    |> Result.map Option.flatten

  return {
    First = first
    Last = last
    Prev = prev
    Next = next
  }
}

type PageMeta = {
  Path: string option
  NextCursor: string option
  PrevCursor: string option
  PerPage: int
}

let pageMetaDecoder(element: JsonElement) = decode {
  let! path =
    Optional.Property.get ("path", Optional.string) element
    |> Result.map Option.flatten

  let! nextCursor =
    Required.Property.get ("next_cursor", Optional.string) element

  let! prevCursor =
    Required.Property.get ("prev_cursor", Optional.string) element

  let! perPage = Required.Property.get ("per_page", Required.int) element

  return {
    Path = path
    NextCursor = nextCursor
    PrevCursor = prevCursor
    PerPage = perPage
  }
}

let pageDecoder (itemDecoder: Decoder<'value>) (element: JsonElement) = decode {
  let! items = Required.Property.list ("data", itemDecoder) element

  let! links =
    Optional.Property.get ("links", optionalDecoder pageLinksDecoder) element
    |> Result.map Option.flatten

  let! meta = Required.Property.get ("meta", pageMetaDecoder) element

  return {
    Items = items
    Links =
      Option.defaultValue
        {
          First = None
          Last = None
          Prev = None
          Next = None
        }
        links
    Path = meta.Path
    NextCursor = meta.NextCursor
    PrevCursor = meta.PrevCursor
    PerPage = meta.PerPage
  }
}

let replyParticipantDecoder(element: JsonElement) = decode {
  let! id = Required.Property.get ("id", Required.string) element
  let! handle = Required.Property.get ("handle", Required.string) element

  return { Id = id; Handle = handle }
}

let commitPageDecoder(element: JsonElement) = decode {
  let! commit = Required.Property.get ("data", commitDecoder) element

  let! ancestors =
    Optional.Property.get
      ("ancestors", optionalListDecoder commitNodeDecoder)
      element
    |> Result.map Option.flatten

  let! replyParticipants =
    Optional.Property.get
      ("reply_participants", optionalListDecoder replyParticipantDecoder)
      element
    |> Result.map Option.flatten

  return {
    Commit = commit
    Ancestors = Option.defaultValue [] ancestors
    ReplyParticipants = Option.defaultValue [] replyParticipants
  }
}

let profileDetailsDecoder(element: JsonElement) = decode {
  let! profile = Required.Property.get ("data", profileDecoder) element

  let! isFollowing =
    Optional.Property.get ("is_following", Optional.boolean) element
    |> Result.map Option.flatten

  let! followsYou =
    Optional.Property.get ("follows_you", Optional.boolean) element
    |> Result.map Option.flatten

  let! isMuting =
    Optional.Property.get ("is_muting", Optional.boolean) element
    |> Result.map Option.flatten

  let! pasteisReceived =
    Optional.Property.get ("pasteis_received", Optional.int) element
    |> Result.map Option.flatten

  let! activity =
    Optional.Property.get ("activity", optionalDecoder activityDecoder) element
    |> Result.map Option.flatten

  let! streaks =
    Optional.Property.get ("streaks", optionalDecoder streaksDecoder) element
    |> Result.map Option.flatten

  let! achievements =
    Optional.Property.get
      ("achievements", optionalDecoder achievementsDecoder)
      element
    |> Result.map Option.flatten

  let! pinnedCommit =
    Optional.Property.get
      ("pinned_commit", optionalDecoder commitNodeDecoder)
      element
    |> Result.map Option.flatten

  return {
    Profile = profile
    IsFollowing = Option.defaultValue false isFollowing
    FollowsYou = Option.defaultValue false followsYou
    IsMuting = Option.defaultValue false isMuting
    PasteisReceived = Option.defaultValue 0 pasteisReceived
    Activity = activity
    Streaks = streaks
    Achievements = achievements
    PinnedCommit = pinnedCommit
  }
}

let meRemotesDecoder(element: JsonElement) = decode {
  let! from = Required.Property.get ("from", Required.string) element

  let! pullReceipts =
    Required.Property.get ("pull_receipts", Required.boolean) element

  let! requests = Required.Property.get ("requests", Required.boolean) element
  let! everyone = Required.Property.get ("everyone", Required.boolean) element

  let! unreadCount =
    Required.Property.get ("unread_count", Required.int) element

  return {
    From = RemotesFroms.parse from
    PullReceipts = pullReceipts
    Requests = requests
    Everyone = everyone
    UnreadCount = unreadCount
  }
}

type CurrentUserData = {
  Profile: Profile
  PasteisMode: bool
  PasteisRemaining: int
  PasteisResetsAt: DateTimeOffset
  PasteisReceived: int
  PreferredLane: Lane option
  AutomaticLane: int
  SponsorsUrl: string option
  GithubSyncedAt: DateTimeOffset option
  TermsVersion: string
  TermsAcceptedAt: DateTimeOffset option
  TermsAccepted: bool
  Remotes: MeRemotes option
  Organizations: MeOrganization list
}

let meOrganizationDecoder(element: JsonElement) = decode {
  let! id = Required.Property.get ("id", Required.string) element
  let! handle = Required.Property.get ("handle", Required.string) element
  let! name = Required.Property.get ("name", Required.string) element

  let! avatarUrl =
    Optional.Property.get ("avatar_url", Optional.string) element
    |> Result.map Option.flatten

  let! bio =
    Optional.Property.get ("bio", Optional.string) element
    |> Result.map Option.flatten

  let! location =
    Optional.Property.get ("location", Optional.string) element
    |> Result.map Option.flatten

  let! website =
    Optional.Property.get ("website", Optional.string) element
    |> Result.map Option.flatten

  let! githubUrl =
    Optional.Property.get ("github_url", Optional.string) element
    |> Result.map Option.flatten

  let! htmlUrl = Required.Property.get ("html_url", Required.string) element

  let! lane =
    Optional.Property.get ("lane", optionalDecoder laneDecoder) element
    |> Result.map Option.flatten

  let! role =
    Required.Property.get ("role", Required.string) element
    |> Result.map MembershipRoles.parse

  return {
    Id = id
    Handle = handle
    Name = name
    AvatarUrl = avatarUrl
    Bio = bio
    Location = location
    Website = website
    GithubUrl = githubUrl
    HtmlUrl = htmlUrl
    Lane = lane
    Role = role
  }
}

let currentUserDataDecoder(element: JsonElement) = decode {
  let! profile = profileDecoder element

  let! pasteisMode =
    Required.Property.get ("pasteis_mode", Required.boolean) element

  let! pasteisRemaining =
    Required.Property.get ("pasteis_remaining", Required.int) element

  let! pasteisResetsAt =
    Required.Property.get ("pasteis_resets_at", Required.dateTimeOffset) element

  let! pasteisReceived =
    Required.Property.get ("pasteis_received", Required.int) element

  let! preferredLane =
    Optional.Property.get
      ("preferred_lane", optionalDecoder laneDecoder)
      element
    |> Result.map Option.flatten

  let! automaticLane =
    Required.Property.get ("automatic_lane", Required.int) element

  let! sponsorsUrl =
    Optional.Property.get ("sponsors_url", Optional.string) element
    |> Result.map Option.flatten

  let! githubSyncedAt =
    Optional.Property.get ("github_synced_at", Optional.dateTimeOffset) element
    |> Result.map Option.flatten

  let! termsVersion =
    Required.Property.get ("terms_version", Required.string) element

  let! termsAcceptedAt =
    Optional.Property.get ("terms_accepted_at", Optional.dateTimeOffset) element
    |> Result.map Option.flatten

  let! termsAccepted =
    Required.Property.get ("terms_accepted", Required.boolean) element

  let! remotes =
    Required.Property.get ("remotes", optionalDecoder meRemotesDecoder) element

  // The membership rows ride every signed answer, oldest first; an
  // answer from before they rode carries none.
  let! organizations =
    Optional.Property.get
      ("organizations", optionalListDecoder meOrganizationDecoder)
      element
    |> Result.map(Option.flatten >> Option.defaultValue [])

  return {
    Profile = profile
    PasteisMode = pasteisMode
    PasteisRemaining = pasteisRemaining
    PasteisResetsAt = pasteisResetsAt
    PasteisReceived = pasteisReceived
    PreferredLane = preferredLane
    AutomaticLane = automaticLane
    SponsorsUrl = sponsorsUrl
    GithubSyncedAt = githubSyncedAt
    TermsVersion = termsVersion
    TermsAcceptedAt = termsAcceptedAt
    TermsAccepted = termsAccepted
    Remotes = remotes
    Organizations = organizations
  }
}

let meDecoder(element: JsonElement) = decode {
  let! data = Required.Property.get ("data", currentUserDataDecoder) element

  let! unread =
    Required.Property.get ("unread_notifications_count", Required.int) element

  return {
    Profile = data.Profile
    PasteisMode = data.PasteisMode
    PasteisRemaining = data.PasteisRemaining
    PasteisResetsAt = data.PasteisResetsAt
    PasteisReceived = data.PasteisReceived
    PreferredLane = data.PreferredLane
    AutomaticLane = data.AutomaticLane
    SponsorsUrl = data.SponsorsUrl
    GithubSyncedAt = data.GithubSyncedAt
    TermsVersion = data.TermsVersion
    TermsAcceptedAt = data.TermsAcceptedAt
    TermsAccepted = data.TermsAccepted
    UnreadNotificationsCount = unread
    Remotes = data.Remotes
    Organizations = data.Organizations
  }
}

let logPageDecoder(element: JsonElement) = decode {
  let! page = pageDecoder commitNodeDecoder element
  let! log = Required.Property.get ("log", logKindDecoder) element

  let! isRanked = Required.Property.get ("is_ranked", Required.boolean) element

  let! newCommits =
    Optional.Property.get ("new_commits_count", Optional.int) element
    |> Result.map Option.flatten

  let! suggestions =
    Optional.Property.get
      ("suggestions", optionalListDecoder commitNodeDecoder)
      element
    |> Result.map Option.flatten

  return {
    Page = page
    Log = log
    IsRanked = isRanked
    NewCommitsCount = newCommits
    Suggestions = Option.defaultValue [] suggestions
  }
}

let pastelResultDecoder(element: JsonElement) = decode {
  let! commit = Required.Property.get ("data", commitDecoder) element

  let! remaining =
    Required.Property.get ("pasteis_remaining", Required.int) element

  let! resetsAt =
    Required.Property.get ("pasteis_resets_at", Required.dateTimeOffset) element

  let! received =
    Required.Property.get ("author_pasteis_received", Required.int) element

  return {
    Commit = commit
    PasteisRemaining = remaining
    PasteisResetsAt = resetsAt
    AuthorPasteisReceived = received
  }
}

let muteResultDecoder(element: JsonElement) = decode {
  let! user = Required.Property.get ("data", userDecoder) element

  let! isMuting = Required.Property.get ("is_muting", Required.boolean) element

  return { User = user; IsMuting = isMuting }
}

let blockResultDecoder(element: JsonElement) = decode {
  let! user = Required.Property.get ("data", userDecoder) element

  let! isBlocking =
    Required.Property.get ("is_blocking", Required.boolean) element

  return { User = user; IsBlocking = isBlocking }
}

// The followed users who are live right now: a plain collection,
// not a cursor page.
let liveFollowingDecoder(element: JsonElement) = decode {
  let! users = Required.Property.list ("data", userDecoder) element

  return users
}

let notificationDecoder(element: JsonElement) = decode {
  let! id = Required.Property.get ("id", Required.string) element

  let! notificationType =
    Required.Property.get ("type", Required.string) element
    |> Result.map NotificationKinds.parse

  let! subjectId =
    Optional.Property.get ("subject_id", Optional.string) element
    |> Result.map Option.flatten

  let! reason =
    Optional.Property.get ("reason", Optional.string) element
    |> Result.map Option.flatten

  let! readAt =
    Optional.Property.get ("read_at", Optional.dateTimeOffset) element
    |> Result.map Option.flatten

  let! createdAt =
    Required.Property.get ("created_at", Required.dateTimeOffset) element

  let! actor = Required.Property.get ("actor", authorDecoder) element

  let! actors =
    Optional.Property.get ("actors", optionalListDecoder authorDecoder) element
    |> Result.map Option.flatten

  let! organization =
    Optional.Property.get
      ("organization", optionalDecoder organizationProfileDecoder)
      element
    |> Result.map Option.flatten

  let! groupId = Required.Property.get ("group_id", Required.string) element
  let! eventCount = Required.Property.get ("event_count", Required.int) element

  let! actorsCount =
    Required.Property.get ("actors_count", Required.int) element

  let! unreadCount =
    Required.Property.get ("unread_count", Required.int) element

  let! commit =
    Optional.Property.get ("commit", optionalDecoder commitNodeDecoder) element
    |> Result.map Option.flatten

  return {
    Id = id
    Type = notificationType
    SubjectId = subjectId
    Reason = reason
    ReadAt = readAt
    CreatedAt = createdAt
    Actor = actor
    Actors = Option.defaultValue [] actors
    Organization = organization
    GroupId = groupId
    EventCount = eventCount
    ActorsCount = actorsCount
    UnreadCount = unreadCount
    Commit = commit
  }
}

let notificationPageDecoder(element: JsonElement) = decode {
  let! page = pageDecoder notificationDecoder element

  let! filterType =
    Required.Property.get
      ("filters", Required.Property.get("type", Required.string))
      element

  let! readAt =
    Required.Property.get ("read_at", Required.dateTimeOffset) element

  return {
    Page = page
    FilterType = filterType
    ReadAt = readAt
  }
}

let apiFailureDecoder(element: JsonElement) = decode {
  let! message = Required.Property.get ("message", Required.string) element

  let! code =
    Optional.Property.get ("code", Optional.string) element
    |> Result.map Option.flatten

  return {
    Message = message
    Code = code |> Option.map ErrorCodes.parse
  }
}

let conversationKindDecoder
  (element: JsonElement)
  : Result<ConversationKind, JDeck.DecodeError> =
  Required.string element
  |> Result.map(fun raw ->
    match raw with
    | "direct" -> Direct
    | "org" -> Org
    | raw -> UnknownKind raw)

let pushAccessDecoder
  (element: JsonElement)
  : Result<PushAccess, JDeck.DecodeError> =
  Required.string element
  |> Result.map(fun raw ->
    match raw with
    | "open" -> PushOpen
    | "request" -> PushRequest
    | "waiting" -> PushWaiting
    | "restricted" -> PushRestricted
    | "closed" -> PushClosed
    | raw -> UnknownAccess raw)

let orgRoleOf(raw: string) =
  match raw with
  | "maintainer" -> Maintainer
  | "contributor" -> Contributor
  | raw -> UnknownRole raw

let orgEventOf(raw: string) =
  match raw with
  | "created" -> Created
  | "added" -> Added
  | "removed" -> Removed
  | "left" -> Left
  | "renamed" -> Renamed
  | "promoted" -> Promoted
  | "demoted" -> Demoted
  | "inherited" -> Inherited
  | "ping" -> Ping
  | raw -> UnknownEvent raw

/// Reads a member's role, which an org may leave null.
let orgRoleDecoder
  (element: JsonElement)
  : Result<OrgRole option, JDeck.DecodeError> =
  Optional.string element |> Result.map(Option.map orgRoleOf)

let orgEventDecoder
  (element: JsonElement)
  : Result<OrgEvent, JDeck.DecodeError> =
  Required.string element |> Result.map orgEventOf

let reactionDecoder(element: JsonElement) = decode {
  let! userId = Required.Property.get ("user_id", Required.string) element
  let! emoji = Required.Property.get ("emoji", Required.string) element
  return { UserId = userId; Emoji = emoji }
}

let reactionUseDecoder(element: JsonElement) = decode {
  let! emoji = Required.Property.get ("emoji", Required.string) element
  let! count = Required.Property.get ("count", Required.int) element
  return { Emoji = emoji; Count = count }
}

let reactionChangeDecoder(element: JsonElement) = decode {
  let! messageId = Required.Property.get ("id", Required.int) element
  let! reactions = Required.Property.list ("reactions", reactionDecoder) element

  return {
    MessageId = messageId
    Reactions = reactions
  }
}

let voiceClipDecoder(element: JsonElement) = decode {
  let! id = Required.Property.get ("id", Required.string) element
  let! durationMs = Required.Property.get ("duration_ms", Required.int) element
  let! waveform = Required.Property.list ("waveform", Required.int) element
  let! url = Required.Property.get ("url", Required.string) element

  return {
    Id = id
    DurationMs = durationMs
    Waveform = waveform
    Url = url
  }
}

let messageParentDecoder(element: JsonElement) = decode {
  let! id = Required.Property.get ("id", Required.int) element
  let! userId = Required.Property.get ("user_id", Required.string) element
  let! body = Required.Property.get ("body", Required.string) element

  let! imagesCount =
    Required.Property.get ("images_count", Required.int) element

  let! hasVoice = Required.Property.get ("has_voice", Required.boolean) element

  return {
    Id = id
    UserId = userId
    Body = body
    ImagesCount = imagesCount
    HasVoice = hasVoice
  }
}

let messageDecoder(element: JsonElement) = decode {
  let! id = Required.Property.get ("id", Required.int) element
  let! userId = Required.Property.get ("user_id", Required.string) element
  let! clientId = Required.Property.get ("client_id", Required.string) element
  let! body = Required.Property.get ("body", Required.string) element

  let! bodySegments =
    Required.Property.list ("body_segments", segmentDecoder) element

  let! mentions = Required.Property.list ("mentions", mentionDecoder) element

  // The server leaves `reply_to_id` out entirely wherever the model
  // hides it, as pinned messages do.
  let! replyToId =
    Optional.Property.get ("reply_to_id", Optional.int) element
    |> Result.map Option.flatten

  let! replyTo =
    Optional.Property.get
      ("reply_to", optionalDecoder messageParentDecoder)
      element
    |> Result.map Option.flatten

  let! linkPreview =
    Optional.Property.get
      ("link_preview", optionalDecoder linkPreviewDecoder)
      element
    |> Result.map Option.flatten

  let! images =
    Optional.Property.get ("images", optionalListDecoder imageDecoder) element
    |> Result.map Option.flatten

  let! voice =
    Optional.Property.get ("voice", optionalDecoder voiceClipDecoder) element
    |> Result.map Option.flatten

  let! reactions =
    Optional.Property.get
      ("reactions", optionalListDecoder reactionDecoder)
      element
    |> Result.map Option.flatten

  let! event =
    Required.Property.get ("event", Optional.string) element
    |> Result.map(Option.map orgEventOf)

  let! subjectId = Required.Property.get ("subject_id", Optional.string) element

  let! user =
    Optional.Property.get ("user", optionalDecoder userDecoder) element
    |> Result.map Option.flatten

  let! subject =
    Optional.Property.get ("subject", optionalDecoder userDecoder) element
    |> Result.map Option.flatten

  // The wire keeps `pinned_at` off, or null, while the message is not
  // pinned.
  let! pinnedAt =
    Optional.Property.get ("pinned_at", Optional.dateTimeOffset) element
    |> Result.map Option.flatten

  let! createdAt =
    Required.Property.get ("created_at", Required.dateTimeOffset) element

  let! guildMentions =
    Optional.Property.get ("guild_mentions", guildMentionsDecoder) element
    |> Result.map(Option.defaultValue Map.empty)

  return {
    Id = id
    UserId = userId
    ClientId = clientId
    Body = body
    BodySegments = bodySegments
    Mentions = mentions
    ReplyToId = replyToId
    ReplyTo = replyTo
    LinkPreview = linkPreview
    Images = Option.defaultValue [] images
    Voice = voice
    Reactions = Option.defaultValue [] reactions
    Event = event
    SubjectId = subjectId
    User = user
    Subject = subject
    PinnedAt = pinnedAt
    CreatedAt = createdAt
    GuildMentions = guildMentions
  }
}

let orgMemberDecoder(element: JsonElement) = decode {
  let! user = Required.Property.get ("user", userDecoder) element
  let! role = Required.Property.get ("role", orgRoleDecoder) element
  return { User = user; Role = role }
}

let conversationDecoder(element: JsonElement) = decode {
  let! id = Required.Property.get ("id", Required.string) element
  let! kind = Required.Property.get ("kind", conversationKindDecoder) element
  let! name = Required.Property.get ("name", Optional.string) element

  let! partner =
    Required.Property.get ("partner", optionalDecoder userDecoder) element

  let! members =
    Required.Property.get
      ("members", optionalListDecoder orgMemberDecoder)
      element

  let! lastMessage =
    Required.Property.get
      ("last_message", optionalDecoder messageDecoder)
      element

  let! lastMessageAt =
    Required.Property.get ("last_message_at", Optional.dateTimeOffset) element

  let! ahead = Required.Property.get ("ahead", Required.int) element

  let! lastIncomingMessageId =
    Required.Property.get ("last_incoming_message_id", Optional.int) element

  let! lastIncomingSender =
    Required.Property.get ("last_incoming_sender", Optional.string) element

  let! partnerReadThroughId =
    Required.Property.get ("partner_read_through_id", Required.int) element

  let! partnerReadAt =
    Required.Property.get ("partner_read_at", Optional.dateTimeOffset) element

  let! isArchived =
    Required.Property.get ("is_archived", Required.boolean) element

  let! pinnedAt =
    Required.Property.get ("pinned_at", Optional.dateTimeOffset) element

  let! mutedUntilAt =
    Required.Property.get ("muted_until_at", Optional.dateTimeOffset) element

  return {
    Id = id
    Kind = kind
    Name = name
    Partner = partner
    Members = members
    LastMessage = lastMessage
    LastMessageAt = lastMessageAt
    Ahead = ahead
    LastIncomingMessageId = lastIncomingMessageId
    LastIncomingSender = lastIncomingSender
    PartnerReadThroughId = partnerReadThroughId
    PartnerReadAt = partnerReadAt
    IsArchived = isArchived
    PinnedAt = pinnedAt
    MutedUntilAt = mutedUntilAt
  }
}

let pinsDecoder(element: JsonElement) : Map<string, DateTimeOffset option> =
  match element.TryGetProperty "pins" with
  | false, _ -> Map.empty
  | true, pins when pins.ValueKind = JsonValueKind.Object ->
    [
      for property in pins.EnumerateObject() do
        match property.Value.ValueKind with
        | JsonValueKind.String ->
          property.Name, Some(property.Value.GetDateTimeOffset())
        | _ -> property.Name, None
    ]
    |> Map.ofList
  | true, _ -> Map.empty

let inboxDecoder(element: JsonElement) = decode {
  let! conversations =
    Required.Property.list ("data", conversationDecoder) element

  let! hasMore = Required.Property.get ("has_more", Required.boolean) element

  let! unreadCount =
    Required.Property.get ("unread_count", Required.int) element

  let! requestsCount =
    Required.Property.get ("requests_count", Required.int) element

  return {
    Conversations = conversations
    HasMore = hasMore
    UnreadCount = unreadCount
    RequestsCount = requestsCount
    Pins = pinsDecoder element
  }
}

let threadMemberDecoder(element: JsonElement) = decode {
  let! user = Required.Property.get ("user", userDecoder) element
  let! role = Required.Property.get ("role", orgRoleDecoder) element

  let! readThroughId =
    Required.Property.get ("read_through_id", Required.int) element

  return {
    User = user
    Role = role
    ReadThroughId = readThroughId
  }
}

let threadDataDecoder(element: JsonElement) = decode {
  let! partner = Required.Property.get ("partner", userDecoder) element
  let! messages = Required.Property.list ("messages", messageDecoder) element
  let! hasOlder = Required.Property.get ("has_older", Required.boolean) element

  let! reactionsVersion =
    Required.Property.get ("reactions_version", Required.int) element

  let! reactionChanges =
    Required.Property.list ("reaction_changes", reactionChangeDecoder) element

  let! readThroughId =
    Required.Property.get ("read_through_id", Required.int) element

  let! partnerReadThroughId =
    Required.Property.get ("partner_read_through_id", Required.int) element

  let! partnerReadAt =
    Required.Property.get ("partner_read_at", Optional.dateTimeOffset) element

  let! partnerTyping =
    Required.Property.get ("partner_typing", Required.boolean) element

  let! isArchived =
    Required.Property.get ("is_archived", Required.boolean) element

  let! pinnedAt =
    Required.Property.get ("pinned_at", Optional.dateTimeOffset) element

  let! mutedUntilAt =
    Required.Property.get ("muted_until_at", Optional.dateTimeOffset) element

  let! access = Required.Property.get ("access", pushAccessDecoder) element

  return {
    Partner = partner
    Messages = messages
    HasOlder = hasOlder
    ReactionsVersion = reactionsVersion
    ReactionChanges = reactionChanges
    ReadThroughId = readThroughId
    PartnerReadThroughId = partnerReadThroughId
    PartnerReadAt = partnerReadAt
    PartnerTyping = partnerTyping
    IsArchived = isArchived
    PinnedAt = pinnedAt
    MutedUntilAt = mutedUntilAt
    Access = access
  }
}

let orgRefDecoder(element: JsonElement) = decode {
  let! id = Required.Property.get ("id", Required.string) element
  let! name = Required.Property.get ("name", Optional.string) element
  return { Id = id; Name = name }
}

let orgThreadDataDecoder(element: JsonElement) = decode {
  let! org = Required.Property.get ("org", orgRefDecoder) element
  let! messages = Required.Property.list ("messages", messageDecoder) element
  let! hasOlder = Required.Property.get ("has_older", Required.boolean) element

  let! reactionsVersion =
    Required.Property.get ("reactions_version", Required.int) element

  let! reactionChanges =
    Required.Property.list ("reaction_changes", reactionChangeDecoder) element

  // The pinned list rides as a list, or as null when nothing changed
  // since the version the request sent: null keeps what the caller
  // holds.
  let! pinned =
    Optional.Property.get ("pinned", optionalListDecoder messageDecoder) element
    |> Result.map Option.flatten

  let! readThroughId =
    Required.Property.get ("read_through_id", Required.int) element

  let! members = Required.Property.list ("members", threadMemberDecoder) element
  let! typing = Required.Property.list ("typing", Required.string) element

  let! isArchived =
    Required.Property.get ("is_archived", Required.boolean) element

  let! pinnedAt =
    Required.Property.get ("pinned_at", Optional.dateTimeOffset) element

  let! mutedUntilAt =
    Required.Property.get ("muted_until_at", Optional.dateTimeOffset) element

  let! role =
    Required.Property.get ("role", Optional.string) element
    |> Result.map(Option.map orgRoleOf)

  let! access = Required.Property.get ("access", pushAccessDecoder) element

  let! mentions =
    Optional.Property.get
      ("mentions", optionalListDecoder messageDecoder)
      element
    |> Result.map Option.flatten

  let! mentionsCount =
    Optional.Property.get ("mentions_count", Optional.int) element
    |> Result.map Option.flatten

  let mentionList = Option.defaultValue [] mentions

  return {
    Org = org
    Messages = messages
    HasOlder = hasOlder
    ReactionsVersion = reactionsVersion
    ReactionChanges = reactionChanges
    Pinned = pinned
    ReadThroughId = readThroughId
    Members = members
    Typing = typing
    IsArchived = isArchived
    PinnedAt = pinnedAt
    MutedUntilAt = mutedUntilAt
    Role = role
    Access = access
    Mentions = mentionList
    MentionsCount = mentionsCount |> Option.defaultValue mentionList.Length
  }
}

let remoteCandidateDecoder(element: JsonElement) = decode {
  let! user = Required.Property.get ("user", userDecoder) element
  let! reason = Required.Property.get ("reason", Optional.string) element
  return { User = user; Reason = reason }
}

let reactionUsesDecoder(element: JsonElement) = decode {
  let! usage = Required.Property.list ("usage", reactionUseDecoder) element
  return usage
}

let reactionsDecoder(element: JsonElement) = decode {
  let! reactions = Required.Property.list ("reactions", reactionDecoder) element
  return reactions
}

let pinResultDecoder(element: JsonElement) = decode {
  let! pinnedAt =
    Required.Property.get ("pinned_at", Optional.dateTimeOffset) element

  return { PinnedAt = pinnedAt }
}

/// The answer of a message pin or unpin: the org's whole pinned list,
/// latest first, with the version the thread polls against.
type MessagePinResult = {
  Pinned: Message list
  ReactionsVersion: int
}

let messagePinResultDecoder(element: JsonElement) = decode {
  let! pinned = Required.Property.list ("pinned", messageDecoder) element

  let! reactionsVersion =
    Required.Property.get ("reactions_version", Required.int) element

  // `Pinned` and `ReactionsVersion` name OrgThread's fields too, so the
  // record says its type.
  return {
    Pinned = pinned
    ReactionsVersion = reactionsVersion
  }
}

let threadMuteResultDecoder(element: JsonElement) = decode {
  let! mutedUntilAt =
    Required.Property.get ("muted_until_at", Optional.dateTimeOffset) element

  return { MutedUntilAt = mutedUntilAt }
}

let createdOrgDecoder(element: JsonElement) = decode {
  let! id =
    Required.Property.get
      ("org", Required.Property.get("id", Required.string))
      element

  return { Id = id }
}

let messageLinkPreviewDecoder(element: JsonElement) = decode {
  let! linkPreview =
    Required.Property.get
      ("link_preview", optionalDecoder linkPreviewDecoder)
      element

  return linkPreview
}

let commitPreviewDataDecoder(element: JsonElement) = decode {
  let! body = Required.Property.get ("body", Required.string) element

  let! bodySegments =
    Required.Property.list ("body_segments", segmentDecoder) element

  let! previewSegments =
    Optional.Property.get
      ("preview_segments", optionalListDecoder segmentDecoder)
      element
    |> Result.map Option.flatten

  let! mentions = Required.Property.list ("mentions", mentionDecoder) element

  let! guildMentions =
    Optional.Property.get ("guild_mentions", guildMentionsDecoder) element
    |> Result.map(Option.defaultValue Map.empty)

  return {
    Body = body
    BodySegments = bodySegments
    PreviewSegments = previewSegments
    Mentions = mentions
    GuildMentions = guildMentions
  }
}

let scheduledCommitDecoder(element: JsonElement) = decode {
  let! id = Required.Property.get ("id", Required.string) element

  let! body =
    Optional.Property.get ("body", Optional.string) element
    |> Result.map Option.flatten

  let! bodySegments =
    Required.Property.list ("body_segments", segmentDecoder) element

  let! previewSegments =
    Optional.Property.get
      ("preview_segments", optionalListDecoder segmentDecoder)
      element
    |> Result.map Option.flatten

  let! pollOptions =
    Optional.Property.get
      ("poll_options", optionalListDecoder Required.string)
      element
    |> Result.map Option.flatten

  let! imageCount = Required.Property.get ("image_count", Required.int) element

  let! scheduledAt =
    Required.Property.get ("scheduled_at", Required.dateTimeOffset) element

  let! submittedAt =
    Optional.Property.get ("submitted_at", Optional.dateTimeOffset) element
    |> Result.map Option.flatten

  let! status =
    Required.Property.get ("status", Required.string) element
    |> Result.map ScheduledStatuses.parse

  let! guildMentions =
    Optional.Property.get ("guild_mentions", guildMentionsDecoder) element
    |> Result.map(Option.defaultValue Map.empty)

  return {
    Id = id
    Body = body
    BodySegments = bodySegments
    PreviewSegments = previewSegments
    PollOptions = pollOptions
    ImageCount = imageCount
    ScheduledAt = scheduledAt
    SubmittedAt = submittedAt
    Status = status
    GuildMentions = guildMentions
  }
}

type OffsetMeta = {
  CurrentPage: int
  LastPage: int
  Total: int
}

let offsetMetaDecoder(element: JsonElement) = decode {
  let! currentPage =
    Required.Property.get ("current_page", Required.int) element

  let! lastPage = Required.Property.get ("last_page", Required.int) element
  let! total = Required.Property.get ("total", Required.int) element

  return {
    CurrentPage = currentPage
    LastPage = lastPage
    Total = total
  }
}

let scheduledPageDecoder(element: JsonElement) = decode {
  let! items = Required.Property.list ("data", scheduledCommitDecoder) element
  let! meta = Required.Property.get ("meta", offsetMetaDecoder) element

  return {
    Items = items
    CurrentPage = meta.CurrentPage
    LastPage = meta.LastPage
    Total = meta.Total
  }
}

let guildsPageDecoder
  (element: JsonElement)
  : Result<GuildsPage, JDeck.DecodeError> = decode {
  let! items = Required.Property.list ("data", guildDecoder) element
  let! meta = Required.Property.get ("meta", offsetMetaDecoder) element

  return {
    Items = items
    CurrentPage = meta.CurrentPage
    LastPage = meta.LastPage
    Total = meta.Total
  }
}

let guildMembersPageDecoder
  (element: JsonElement)
  : Result<GuildMembersPage, JDeck.DecodeError> = decode {
  let! items = Required.Property.list ("data", userDecoder) element

  let! moderatorId =
    Optional.Property.get ("moderator_id", Optional.string) element
    |> Result.map Option.flatten

  let! meta = Required.Property.get ("meta", offsetMetaDecoder) element

  return {
    Items = items
    ModeratorId = moderatorId
    CurrentPage = meta.CurrentPage
    LastPage = meta.LastPage
    Total = meta.Total
  }
}

// The board is a simple paginator: its meta carries no cursors and no
// totals, so the cursor page decoder cannot read it. The next link is
// the only more-pages signal.
type BoardMeta = { CurrentPage: int; PerPage: int }

let boardMetaDecoder(element: JsonElement) = decode {
  let! currentPage =
    Required.Property.get ("current_page", Required.int) element

  let! perPage = Required.Property.get ("per_page", Required.int) element

  return {
    CurrentPage = currentPage
    PerPage = perPage
  }
}

let guildBoardDecoder
  (element: JsonElement)
  : Result<GuildBoard, JDeck.DecodeError> = decode {
  let! items = Required.Property.list ("data", commitNodeDecoder) element

  let! links =
    Optional.Property.get ("links", optionalDecoder pageLinksDecoder) element
    |> Result.map Option.flatten

  let! meta = Required.Property.get ("meta", boardMetaDecoder) element
  let! guild = Required.Property.get ("guild", guildDecoder) element

  let! pinnedCommit =
    Optional.Property.get
      ("pinned_commit", optionalDecoder commitNodeDecoder)
      element
    |> Result.map Option.flatten

  let! canModerate =
    Required.Property.get ("can_moderate", Required.boolean) element

  return {
    Items = items
    CurrentPage = meta.CurrentPage
    PerPage = meta.PerPage
    HasMore = links |> Option.bind _.Next |> Option.isSome
    Guild = guild
    PinnedCommit = pinnedCommit
    CanModerate = canModerate
  }
}

let inline decodeMe(body: string) : Result<Me, DecodeFailure> =
  parseBody body meDecoder

let inline decodeFailure(body: string) : Result<Failure, DecodeFailure> =
  parseBody body apiFailureDecoder

let inline decodeCreatedCommit(body: string) : Result<Commit, DecodeFailure> =
  parseBody body (Required.Property.get("data", commitDecoder))

let inline decodeCommitPage(body: string) : Result<CommitPage, DecodeFailure> =
  parseBody body commitPageDecoder

let inline decodeCommitList
  (body: string)
  : Result<Page<CommitNode>, DecodeFailure> =
  parseBody body (pageDecoder commitNodeDecoder)

let inline decodeRelatedCommits
  (body: string)
  : Result<CommitNode list, DecodeFailure> =
  parseBody body (Required.Property.list("data", commitNodeDecoder))

let inline decodeFoundUsers(body: string) : Result<User list, DecodeFailure> =
  parseBody body (Required.Property.list("data", userDecoder))

let inline decodeUserList(body: string) : Result<Page<User>, DecodeFailure> =
  parseBody body (pageDecoder userDecoder)

let inline decodeFollowedOrganizationList
  (body: string)
  : Result<Page<FollowedOrganization>, DecodeFailure> =
  parseBody body (pageDecoder followedOrganizationDecoder)

let inline decodeNotificationList
  (body: string)
  : Result<Page<Notification>, DecodeFailure> =
  parseBody body (pageDecoder notificationDecoder)

let inline decodeNotificationPage
  (body: string)
  : Result<NotificationPage, DecodeFailure> =
  parseBody body notificationPageDecoder

let inline decodeProfileDetails
  (body: string)
  : Result<ProfileDetails, DecodeFailure> =
  parseBody body profileDetailsDecoder

let inline decodeLogPage(body: string) : Result<LogPage, DecodeFailure> =
  parseBody body logPageDecoder

let inline decodePastelResult
  (body: string)
  : Result<PastelResult, DecodeFailure> =
  parseBody body pastelResultDecoder

let inline decodeMuteResult(body: string) : Result<MuteResult, DecodeFailure> =
  parseBody body muteResultDecoder

let inline decodeBlockResult
  (body: string)
  : Result<BlockResult, DecodeFailure> =
  parseBody body blockResultDecoder

let inline decodeInbox(body: string) : Result<Inbox, DecodeFailure> =
  parseBody body inboxDecoder

let inline decodeThread(body: string) : Result<Thread, DecodeFailure> =
  parseBody body (Required.Property.get("data", threadDataDecoder))

let inline decodeOrgThread(body: string) : Result<OrgThread, DecodeFailure> =
  parseBody body (Required.Property.get("data", orgThreadDataDecoder))

let inline decodeMessage(body: string) : Result<Message, DecodeFailure> =
  parseBody body (Required.Property.get("data", messageDecoder))

let inline decodePinResult(body: string) : Result<PinResult, DecodeFailure> =
  parseBody body pinResultDecoder

let inline decodeThreadMuteResult
  (body: string)
  : Result<ThreadMuteResult, DecodeFailure> =
  parseBody body threadMuteResultDecoder

let inline decodeCreatedOrg(body: string) : Result<CreatedOrg, DecodeFailure> =
  parseBody body createdOrgDecoder

let inline decodeReactionUses
  (body: string)
  : Result<ReactionUse list, DecodeFailure> =
  parseBody body reactionUsesDecoder

let inline decodeReactions
  (body: string)
  : Result<Reaction list, DecodeFailure> =
  parseBody body reactionsDecoder

let inline decodeRemoteCandidates
  (body: string)
  : Result<RemoteCandidate list, DecodeFailure> =
  parseBody body (Required.Property.list("candidates", remoteCandidateDecoder))

let inline decodeMessageLinkPreview
  (body: string)
  : Result<LinkPreview option, DecodeFailure> =
  parseBody body messageLinkPreviewDecoder

let inline decodeCommitPreview
  (body: string)
  : Result<CommitPreview, DecodeFailure> =
  parseBody body (Required.Property.get("data", commitPreviewDataDecoder))

let inline decodeScheduledPage
  (body: string)
  : Result<ScheduledPage, DecodeFailure> =
  parseBody body scheduledPageDecoder

let inline decodeScheduledCommit
  (body: string)
  : Result<ScheduledCommit, DecodeFailure> =
  parseBody body (Required.Property.get("data", scheduledCommitDecoder))

let inline decodeGuildsPage(body: string) : Result<GuildsPage, DecodeFailure> =
  parseBody body guildsPageDecoder

let inline decodeGuildBoard(body: string) : Result<GuildBoard, DecodeFailure> =
  parseBody body guildBoardDecoder

let inline decodeJoinedGuilds
  (body: string)
  : Result<JoinedGuild list, DecodeFailure> =
  parseBody body (Required.Property.list("data", joinedGuildDecoder))

let inline decodeGuildMembersPage
  (body: string)
  : Result<GuildMembersPage, DecodeFailure> =
  parseBody body guildMembersPageDecoder

module GuildOutcomes =

  /// Reads one guild create or edit answer by its status code: a 200 or
  /// a 201 carries the published guild in `data`, a 202 carries the
  /// server's review message alone.
  let decode(status: int, body: string) : Result<GuildOutcome, DecodeFailure> =
    if status = 202 then
      parseBody body (Required.Property.get("message", Required.string))
      |> Result.map PendingReview
    else
      parseBody body (Required.Property.get("data", guildDecoder))
      |> Result.map Published

module Me =
  let decode(body: string) = decodeMe body

  let decodeOrganizations
    (element: JsonElement)
    : Result<MeOrganization list, DecodeFailure> =
    Optional.Property.get
      ("organizations", optionalListDecoder meOrganizationDecoder)
      element
    |> Result.map(Option.flatten >> Option.defaultValue [])
    |> Result.mapError toDecodeFailure

  let encodeOrganization(org: MeOrganization) : JsonNode =
    let nullable encoder value =
      value |> Option.map encoder |> Option.defaultWith Encode.Null

    Json.object [
      "id", Encode.string org.Id
      "handle", Encode.string org.Handle
      "name", Encode.string org.Name
      "avatar_url", nullable Encode.string org.AvatarUrl
      "bio", nullable Encode.string org.Bio
      "location", nullable Encode.string org.Location
      "website", nullable Encode.string org.Website
      "github_url", nullable Encode.string org.GithubUrl
      "html_url", Encode.string org.HtmlUrl
      "lane",
      (match org.Lane with
       | Some(LaneIndex index) -> Encode.int index
       | Some(LaneColor color) -> Encode.string color
       | None -> Encode.Null())
      "role", Encode.string(MembershipRoles.wire org.Role)
    ]

  let decodeLiveFollowing(body: string) : Result<User list, DecodeFailure> =
    parseBody body liveFollowingDecoder

module UserSettings =
  let decode(body: string) =
    parseBody body (Required.Property.get("data", userSettingsDecoder))

module CommitTranslation =
  let decode(body: string) =
    parseBody
      body
      (Optional.Property.get(
        "translation",
        optionalDecoder commitTranslationDecoder
       )
       >> Result.map Option.flatten)

/// One device the account approved, as GET /api/v1/me/devices lists
/// them: never the key itself, only its fingerprint.
type Device = {
  Id: string
  Name: string
  AppName: string option
  Fingerprint: string
  ApprovedAt: DateTimeOffset
  LastUsedAt: DateTimeOffset option
}

let deviceDecoder(element: JsonElement) = decode {
  let! id = Required.Property.get ("id", Required.string) element

  let! name = Required.Property.get ("name", Required.string) element

  let! appName =
    Optional.Property.get ("app_name", Optional.string) element
    |> Result.map Option.flatten

  let! fingerprint =
    Required.Property.get ("fingerprint", Required.string) element

  let! approvedAt =
    Required.Property.get ("approved_at", Required.dateTimeOffset) element

  let! lastUsedAt =
    Optional.Property.get ("last_used_at", Optional.dateTimeOffset) element
    |> Result.map Option.flatten

  return {
    Id = id
    Name = name
    AppName = appName
    Fingerprint = fingerprint
    ApprovedAt = approvedAt
    LastUsedAt = lastUsedAt
  }
}

module Devices =
  let decode(body: string) =
    parseBody body (Required.Property.list("data", deviceDecoder))

module Failure =
  let decode(body: string) = decodeFailure body

module Commit =
  let decodeCreated(body: string) = decodeCreatedCommit body

module CommitPage =
  let decode(body: string) = decodeCommitPage body

module ReplyParticipant =
  let decode(body: string) = parseBody body replyParticipantDecoder

module CommitNode =
  let decodePage(body: string) = decodeCommitList body

module RelatedCommits =
  let decode(body: string) = decodeRelatedCommits body

let organizationDecoder(element: JsonElement) = decode {
  let! handle = Required.Property.get ("handle", Required.string) element
  let! name = Required.Property.get ("name", Required.string) element

  let! avatarUrl =
    Optional.Property.get ("avatar_url", Optional.string) element
    |> Result.map Option.flatten

  let! bio =
    Optional.Property.get ("bio", Optional.string) element
    |> Result.map Option.flatten

  let! website =
    Optional.Property.get ("website", Optional.string) element
    |> Result.map Option.flatten

  let! githubUrl =
    Optional.Property.get ("github_url", Optional.string) element
    |> Result.map Option.flatten

  let! htmlUrl =
    Optional.Property.get ("html_url", Optional.string) element
    |> Result.map Option.flatten

  let! lane =
    Optional.Property.get ("lane", optionalDecoder laneDecoder) element
    |> Result.map Option.flatten

  let! followersCount =
    Optional.Property.get ("followers_count", Optional.int) element
    |> Result.map Option.flatten

  // The mention answer carries no follow flag; an absent one reads as
  // not followed, and the search answer's own flag always lands.
  let! isFollowed =
    Optional.Property.get ("is_followed", Optional.boolean) element
    |> Result.map(Option.flatten >> Option.defaultValue false)

  return {
    Handle = handle
    Name = name
    AvatarUrl = avatarUrl
    Bio = bio
    Website = website
    GithubUrl = githubUrl
    HtmlUrl = htmlUrl
    Lane = lane
    FollowersCount = followersCount
    IsFollowed = isFollowed
  }
}

let issueDecoder(element: JsonElement) = decode {
  let! number = Required.Property.get ("number", Required.int) element
  let! title = Required.Property.get ("title", Required.string) element
  let! url = Required.Property.get ("url", Required.string) element

  return {
    Number = number
    Title = title
    Url = url
  }
}

let decodeMentionResults(body: string) : Result<MentionResults, DecodeFailure> =
  parseBody body (fun element -> decode {
    let! users = Required.Property.list ("data", userDecoder) element

    let! organizations =
      Required.Property.list ("organizations", organizationDecoder) element

    return {
      Users = users
      Organizations = organizations
    }
  })

let decodeIssueAnswer(body: string) =
  parseBody
    body
    (Optional.Property.get("issue", optionalDecoder issueDecoder)
     >> Result.map Option.flatten)

module MentionSuggestions =
  let decode(body: string) = decodeMentionResults body

module IssueSuggestions =
  let decode(body: string) = decodeIssueAnswer body

module SearchProfiles =
  // The raw `{users, organizations}` object: no data envelope around
  // it.
  let decode(body: string) : Result<ProfileMatches, DecodeFailure> =
    parseBody body (fun element -> decode {
      let! users = Required.Property.list ("users", userDecoder) element

      let! organizations =
        Required.Property.list ("organizations", organizationDecoder) element

      return {
        Users = users
        Organizations = organizations
      }
    })

module SuggestedUsers =
  let decode(body: string) = decodeFoundUsers body

module SearchCommits =
  // The same plain `{data: [...]}` collection the related list answers.
  let decode(body: string) = decodeRelatedCommits body

/// The server's own term rules, so the app hears them before the server
/// does: a people term is its trimmed words without the leading `@`, and
/// a commit term under three characters is never embedded — the server
/// would refuse it, so the caller is told to search nothing.
module SearchTerms =
  /// The people term to send, or none when nothing is left to match.
  let peopleTerm(raw: string) : string voption =
    let trimmed = raw.Trim()

    let withoutAt =
      if trimmed.StartsWith("@", StringComparison.Ordinal) then
        trimmed.Substring 1
      else
        trimmed

    if withoutAt = "" then ValueNone else ValueSome withoutAt

  /// The commit term to send, or none while it is under the server's
  /// minimum or over its maximum: a shorter one is never embedded, so
  /// the app is told rather than sent nothing.
  let commitTerm(raw: string) : string voption =
    let trimmed = raw.Trim()

    if String.length trimmed < 3 || String.length trimmed > 100 then
      ValueNone
    else
      ValueSome trimmed

  let guildTerm(raw: string) : string voption =
    let trimmed = raw.Trim()

    let withoutHash =
      if trimmed.StartsWith("#", StringComparison.Ordinal) then
        trimmed.Substring 1
      else
        trimmed

    if withoutHash = "" then
      ValueNone
    else
      ValueSome withoutHash

module User =
  let decodePage(body: string) = decodeUserList body

module FollowedOrganization =
  let decodePage(body: string) = decodeFollowedOrganizationList body

module ProfileDetails =
  let decode(body: string) = decodeProfileDetails body

module LogPage =
  let decode(body: string) = decodeLogPage body

module PastelResult =
  let decode(body: string) = decodePastelResult body

module MuteResult =
  let decode(body: string) = decodeMuteResult body

module BlockResult =
  let decode(body: string) = decodeBlockResult body

module NotificationPage =
  let decode(body: string) = decodeNotificationPage body

module Notification =
  let decodePage(body: string) = decodeNotificationList body

module Inbox =
  let decode(body: string) = decodeInbox body

module Thread =
  let decode(body: string) = decodeThread body

module OrgThread =
  let decode(body: string) = decodeOrgThread body

module Message =
  let decode(body: string) = decodeMessage body

module PinResult =
  let decode(body: string) = decodePinResult body

module MessagePinResult =
  let decode(body: string) = parseBody body messagePinResultDecoder

module ThreadMuteResult =
  let decode(body: string) = decodeThreadMuteResult body

module CreatedOrg =
  let decode(body: string) = decodeCreatedOrg body

module ReactionUses =
  let decode(body: string) = decodeReactionUses body

module Reactions =
  let decode(body: string) = decodeReactions body

module RemoteCandidates =
  let decode(body: string) = decodeRemoteCandidates body

module MessageLinkPreview =
  let decode(body: string) = decodeMessageLinkPreview body

module CommitPreview =
  let decode(body: string) = decodeCommitPreview body

module ScheduledCommits =
  let decodePage(body: string) = decodeScheduledPage body

  let decode(body: string) = decodeScheduledCommit body

module OrganizationProfile =
  let decode(body: string) =
    parseBody body (Required.Property.get("data", organizationProfileDecoder))

module Guilds =
  let decodePage(body: string) = decodeGuildsPage body

  let decodeBoard(body: string) = decodeGuildBoard body

  let decodeJoined(body: string) = decodeJoinedGuilds body

  let decodeMembers(body: string) = decodeGuildMembersPage body

type TransportError<'e> =
  static abstract TransportFailed: message: string -> 'e

type Rejected<'e> =
  static abstract Refused:
    status: int * code: ErrorCode option * message: string -> 'e

type DecodeError<'e> =
  static abstract DecodeFailed: failure: DecodeFailure -> 'e
