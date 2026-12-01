module DevNull.Client.Core.ApiTypes

#nowarn "3535"

open System

/// The signed-in user, as POST /api/v1/devices returns them.
type CurrentUser = {
  Id: string
  Handle: string
  Name: string
  AvatarUrl: string option
}

/// A lane as the API reports it: a palette index or a custom color.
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

/// A user as the signed API shows them on a commit or in a list.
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

/// The reads and writes a stream platform shares: the wire word, the
/// acceptance of a stream link (the server's own host and path
/// rules), and the hours a stream may last.
module LivePlatforms =
  /// The wire word for a platform.
  val wire: platform: LivePlatform -> string

  /// The platform a wire word names, if it names one.
  val parse: raw: string -> LivePlatform option

  /// The platform a stream link points to, if any.
  val forUrl: url: string -> LivePlatform option

  /// The longest a stream may show as live, in hours.
  val maxHours: int

  /// The hour count a stream lasts: the dialog's slider already
  /// cannot leave the range, and the parse refuses the rest.
  val tryParseHours: hours: int -> int option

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

/// One public organization profile, as the organization read answers
/// it: its identity lines, its page address, the viewer's follow state,
/// whether it can still be claimed, its lane, its follower count, and
/// its admins, the first admin first.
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

/// The guild context a commit carries: what the wire's `guild` object
/// holds. The icon address is signed for the viewer and stays the same
/// for the day, so a cache keyed by it holds.
type GuildSummary = {
  Handle: string
  Name: string
  Emoji: string
  IconUrl: string option
}

/// One guild as the directory returns it, with the viewer's state.
/// A guild without a moderator is paused.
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

/// One page of the guild directory: offset pagination, twenty-four a
/// page, ordered by member count then handle.
type GuildsPage = {
  Items: Guild list
  CurrentPage: int
  LastPage: int
  Total: int
}

/// One page of a guild's members: offset pagination with the current
/// moderator's user id when the guild is not paused.
type GuildMembersPage = {
  Items: User list
  ModeratorId: string option
  CurrentPage: int
  LastPage: int
  Total: int
}

/// One joined guild as the signed-in user's guild list returns it,
/// with its missed commit count and read watermark.
type JoinedGuild = {
  Handle: string
  Name: string
  Emoji: string
  IconUrl: string option
  MissedCommits: int
  ReadFrom: DateTimeOffset
  HtmlUrl: string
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

/// One image on a commit, as the signed API returns it.
type Image = {
  Id: string
  Width: int
  Height: int
  Description: string option
  Url: string
}

/// The status the server gives a commit.
type CommitStatus =
  | Approved
  | Pending
  | Rejected
  | UnknownStatus of raw: string

module CommitStatuses =
  /// Reads the wire status. An unknown status stays raw.
  val parse: raw: string -> CommitStatus

  /// The wire status.
  val wire: status: CommitStatus -> string

/// One piece of a commit body. A block carries the language the
/// fence names and the title the fence names, when the server sends
/// one; the title wins over the language on the header line.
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

/// One mention position in a commit body.
type Mention = {
  Handle: string
  Offset: int
  Length: int
  Kind: MentionKind
}

/// One body as a translation carries it: the segments a page shows.
type TranslatedBody = {
  BodySegments: Segment list
  PreviewSegments: Segment list option
  /// The guilds the body's hashtags name, by lowercase handle.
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
  /// True when the commit is in another language than the one asked for,
  /// so there is something to translate.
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

/// One embed inside a link preview.
type Embed = {
  Provider: string
  Kind: string
  Src: string
  AspectRatio: string option
  Height: int option
  Poster: string option
}

/// One link preview.
type LinkPreview = {
  Url: string
  Title: string option
  Description: string option
  ImageUrl: string option
  SiteName: string option
  IsPending: bool
  Embed: Embed option
}

/// One poll option.
type PollOption = {
  Id: string
  Label: string
  VotesCount: int option
  Voted: bool
  Percentage: int option
  /// The guilds the label's hashtags name, by lowercase handle.
  GuildMentions: Map<string, GuildSummary>
}

/// One poll.
type Poll = {
  Id: string
  ClosesAt: DateTimeOffset option
  IsClosed: bool
  HasVoted: bool
  TotalVotes: int option
  Options: PollOption list
}

/// A deleted commit that still has replies.
type Tombstone = {
  Id: string
  ParentId: string option
  DeletedAt: DateTimeOffset
  RepliesCount: int option
}

/// One commit's author: a person, or an organization the wire types.
/// The organization branch carries the profile the organization read
/// decodes.
type Author =
  | Person of User
  | Organization of OrganizationProfile

module Author =
  /// The id the own-commit checks compare against the viewer; for an
  /// organization it is the organization handle, which never equals a
  /// user id.
  val id: author: Author -> string

  /// The handle readers see: the person's handle or the organization
  /// handle.
  val handle: author: Author -> string

  val name: author: Author -> string

  val avatarUrl: author: Author -> string option

  val lane: author: Author -> Lane option

  val isOrganization: author: Author -> bool

  /// The person branch, when the commit is a person's. Organization
  /// commits carry no person relation rows.
  val user: author: Author -> User option

  /// The organization branch, when the commit is an organization's.
  val organization: author: Author -> OrganizationProfile option

  /// Whether the viewer owns the commit: the author's own, or an
  /// organization the viewer belongs to — any role — matched by
  /// handle, the only join the commit author carries. The server's
  /// rule; the admins-only check it replaces is gone.
  val isOwned:
    author: Author * viewerId: string * orgHandles: string list -> bool

/// One commit as the signed API returns it.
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
  /// The guild this commit was posted to, when it was posted to one.
  Guild: GuildSummary option
  /// The handle of the joined guild this commit surfaced from, when it did.
  JoinedGuild: string option
  /// The guilds the body's hashtags name, by lowercase handle.
  GuildMentions: Map<string, GuildSummary>
}

/// A commit or a tombstone, as lists and ancestors return them.
and CommitNode =
  | LiveCommit of Commit
  | Tombstone of Tombstone

/// The newest replies shown under a commit.
and ReplyPreview = {
  Data: CommitNode list
  NextCursor: string option
}

/// One person a reply may reach, as the thread read's
/// reply_participants carry them.
and ReplyParticipant = { Id: string; Handle: string }

/// The commit and its ancestors, as GET /api/v1/commits/{commit} returns them.
type CommitPage = {
  Commit: Commit
  Ancestors: CommitNode list
  /// The parent's mentioned users minus the viewer and its author; an
  /// older answer without the field answers none.
  ReplyParticipants: ReplyParticipant list
}

/// The links of one page.
type PageLinks = {
  First: string option
  Last: string option
  Prev: string option
  Next: string option
}

/// One page of a cursor-paginated API list.
type Page<'value> = {
  Items: 'value list
  Links: PageLinks
  Path: string option
  NextCursor: string option
  PrevCursor: string option
  PerPage: int
}

/// One page of a guild's board, as GET /api/v1/guilds/{handle} answers
/// it: thirty items a numbered page, newest first, matching replies
/// riding beside root commits — a reply carries `parent_id` and
/// `parent`, a live commit or a tombstone — with the guild row, the
/// pinned commit, and whether the viewer moderates. The board is a
/// simple paginator: no total and no last page, only the next link, so
/// `HasMore` reads that link. The pinned commit keeps its place among
/// the items and also rides beside them.
type GuildBoard = {
  Items: CommitNode list
  CurrentPage: int
  PerPage: int
  HasMore: bool
  Guild: Guild
  PinnedCommit: CommitNode option
  CanModerate: bool
}

/// One public profile.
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

/// One activity bucket.
type ActivityBucket = { Date: string; Count: int }

/// A profile's activity.
type Activity = {
  Scale: string
  Buckets: ActivityBucket list
}

/// A profile's streaks.
type Streaks = { Longest: int; Current: int }

/// One XP source.
type XpItem = { Count: int; Multiplier: int; Xp: int }

/// The XP breakdown.
type XpBreakdown = {
  Commits: XpItem
  Streak: XpItem
  StarsReceived: XpItem
  Replies: XpItem
  StarsGiven: XpItem
  Luddite: XpItem
}

/// One rank.
type Rank = {
  Rank: string
  Level: int
  MinXp: int
  Description: string
  Achieved: bool
}

/// One badge.
type Badge = {
  Id: string
  Name: string
  Description: string
  Icon: string
  Unlocked: bool
  Progress: int
  Target: int
}

/// A profile's achievements.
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

/// A profile and the signed viewer's relation to it.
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

/// The three logs.
type LogKind =
  | Following
  | Latest
  | Trending

module LogKinds =
  /// Reads a log name. Unknown names stay unparsed.
  val tryParse: raw: string -> LogKind option

  /// The wire name.
  val wire: log: LogKind -> string

/// One log page, with its extras.
type LogPage = {
  Page: Page<CommitNode>
  Log: LogKind
  IsRanked: bool
  NewCommitsCount: int option
  Suggestions: CommitNode list
}

/// A reason for reporting a commit.
type ReportReason =
  | Spam
  | Harassment
  | Unsafe
  | Other

module ReportReasons =
  /// The wire value.
  val wire: reason: ReportReason -> string

/// A lane choice for PUT /api/v1/me/lane.
type LaneChoice =
  | Automatic
  | Palette of index: int
  | Custom of color: string

type LaneError<'e> =
  static abstract InvalidLaneIndex: index: int -> 'e
  static abstract InvalidLaneColor: color: string -> 'e

module LaneChoices =
  /// Accepts palette indexes 0 to 5 and lowercase six-digit hex colors.
  val validate: choice: LaneChoice -> Result<LaneChoice, 'e> when LaneError<'e>

/// How long a poll stays open, as the server takes it.
type PollDuration =
  | OneHour
  | OneDay
  | ThreeDays
  | SevenDays

module PollDurations =
  /// The wire value: whole minutes.
  val wire: duration: PollDuration -> int

/// What a poll may not ride with, as the server refuses it.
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

/// One poll on a new commit: two to four options and the time it stays
/// open. A poll rides a fresh commit only.
type PollSpec = private {
  Options: string list
  Duration: PollDuration
}

module PollSpecs =
  /// Reads the options a poll offers. Accepts two to four options, each
  /// at most fifty characters, distinct ignoring case.
  val parse<'e when PollError<'e>> :
    options: string list * duration: PollDuration -> Result<PollSpec, 'e>

  /// The options the poll offers.
  val options: spec: PollSpec -> string list

  /// The time the poll stays open.
  val duration: spec: PollSpec -> PollDuration

/// Which link gets the card on a pushed message or a queued commit: the
/// first one, a chosen one, or none.
type LinkCard =
  | FirstLink
  | NoCard
  | CardOf of url: string

/// What became of one queued commit: still waiting, submitted (with the
/// commit's moderation status), or deleted after submission.
type ScheduledStatus =
  | StillScheduled
  | SubmittedAs of status: CommitStatus
  | CommitDeleted

module ScheduledStatuses =
  /// Reads the wire status: `scheduled`, `deleted`, or the submitted
  /// commit's own status. An unknown status stays raw inside it.
  val parse: raw: string -> ScheduledStatus

/// One commit the user queued, as the scheduled index returns it. The
/// body is hidden once the commit was submitted.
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
  /// The guilds the body's hashtags name, by lowercase handle; none
  /// once the body is hidden.
  GuildMentions: Map<string, GuildSummary>
}

/// One page of the scheduled queue: offset pagination, twenty a page,
/// unlike the cursor pages elsewhere.
type ScheduledPage = {
  Items: ScheduledCommit list
  CurrentPage: int
  LastPage: int
  Total: int
}

/// A scheduled commit's moment, as the server bounds it: strictly after
/// now, at most thirty days out.
type ScheduledMoment = private { Moment: DateTimeOffset }

type ScheduledError<'e> =
  static abstract ScheduledInPast: moment: DateTimeOffset -> 'e
  static abstract ScheduledTooFar: moment: DateTimeOffset -> 'e

module ScheduledMoments =

  /// The window the server allows, in days.
  val maxDays: int

  /// Reads one moment against the window the server allows around
  /// `now`.
  val parse<'e when ScheduledError<'e>> :
    now: DateTimeOffset * moment: DateTimeOffset -> Result<ScheduledMoment, 'e>

  /// The moment itself.
  val moment: scheduled: ScheduledMoment -> DateTimeOffset

  /// The wire format: ISO-8601 with offset and seconds precision, as
  /// the server's format rule takes it.
  val wire: scheduled: ScheduledMoment -> string

/// The result of giving a pastel.
type PastelResult = {
  Commit: Commit
  PasteisRemaining: int
  PasteisResetsAt: DateTimeOffset
  AuthorPasteisReceived: int
}

/// The result of muting or unmuting.
type MuteResult = { User: User; IsMuting: bool }

/// The result of blocking or unblocking.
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

/// The reads and writes a notification kind shares: the wire word
/// the server sends and the parse back.
module NotificationKinds =
  /// The notification kind a wire word names; an unknown word stays
  /// raw rather than failing the page.
  val parse: raw: string -> NotificationKind

  /// The wire word for a kind.
  val wire: kind: NotificationKind -> string

/// One notification.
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

/// One notification page, with the filter and read timestamp.
type NotificationPage = {
  Page: Page<Notification>
  FilterType: string
  ReadAt: DateTimeOffset
}

/// One error of the signed API, as the server names it. A code this client does not know stays raw.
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
  /// Reads the wire code. An unknown code becomes `Unknown raw`.
  val parse: raw: string -> ErrorCode

  /// The wire code.
  val wire: code: ErrorCode -> string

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

module InboxTabs =
  /// The wire name.
  val wire: tab: InboxTab -> string

/// How long one mute lasts, as the server takes it.
type MuteDuration =
  | MuteHour
  | MuteTomorrow
  | MuteWeek
  | MuteForever
  | MuteOff

module MuteDurations =
  /// The wire name.
  val wire: duration: MuteDuration -> string

/// Who the server lets push to the user. An unknown value stays raw.
type RemotesFrom =
  | FromFollowing
  | FromEveryone
  | UnknownRemotesFrom of raw: string

module RemotesFroms =
  /// Reads the wire name. An unknown name stays raw.
  val parse: raw: string -> RemotesFrom

  /// The wire name.
  val wire: from: RemotesFrom -> string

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
  /// The wire name.
  val wire: role: OrgRole -> string

/// One membership's role in an org, as the signed API reports it.
/// An unknown word stays raw.
type MembershipRole =
  | Admin
  | Member
  | UnknownMembershipRole of raw: string

module MembershipRoles =
  /// The role a wire word names. An unknown word stays raw, so a
  /// membership the client does not know yet still decodes.
  val parse: raw: string -> MembershipRole

  /// The wire word for a role.
  val wire: role: MembershipRole -> string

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

/// One reaction left on a message.
type Reaction = { UserId: string; Emoji: string }

/// One emoji the user reacts with, and how often.
type ReactionUse = { Emoji: string; Count: int }

/// One message whose reactions changed since a poll last looked.
type ReactionChange = {
  MessageId: int
  Reactions: Reaction list
}

/// One voice note on a message, as the signed API returns it.
type VoiceClip = {
  Id: string
  DurationMs: int
  Waveform: int list
  Url: string
}

/// The message one message answers, as much as its ghost shows.
type MessageParent = {
  Id: int
  UserId: string
  Body: string
  ImagesCount: int
  HasVoice: bool
}

/// One message in a thread, as the signed API returns it.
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
  /// The guilds the body's hashtags name, by lowercase handle.
  GuildMentions: Map<string, GuildSummary>
}

/// One member of an org, as the inbox shows them.
type OrgMember = { User: User; Role: OrgRole option }

/// One row of the remotes inbox: a partner or an org, its last message,
/// and the viewer's relation to it.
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

/// One page of the remotes inbox, with the counts the nav shows and
/// the pin map the pages move under.
type Inbox = {
  Conversations: Conversation list
  HasMore: bool
  UnreadCount: int
  RequestsCount: int
  Pins: Map<string, DateTimeOffset option>
}

/// One member of an org thread, with their read position.
type ThreadMember = {
  User: User
  Role: OrgRole option
  ReadThroughId: int
}

/// A one-to-one thread, as the API loads and polls it.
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

/// An org, as a thread names it.
type OrgRef = { Id: string; Name: string option }

/// An org thread, as the API loads and polls it.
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
  /// The messages that mention the signed user, newest last; absent
  /// on older answers, which answer none.
  Mentions: Message list
  /// The unread mentions the bell counts; an absent count reads as
  /// the mentions list length.
  MentionsCount: int
}

/// Someone a new remote or org can be started with, and the reason they
/// cannot, when they cannot.
type RemoteCandidate = { User: User; Reason: string option }

/// The result of pinning or unpinning a thread.
type PinResult = { PinnedAt: DateTimeOffset option }

/// The answer of a message pin or unpin: the org's whole pinned list,
/// latest first, with the version the thread polls against.
type MessagePinResult = {
  Pinned: Message list
  ReactionsVersion: int
}

/// The result of muting or unmuting a thread.
type ThreadMuteResult = { MutedUntilAt: DateTimeOffset option }

/// The org POST /api/v1/remotes/orgs started.
type CreatedOrg = { Id: string }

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
/// state the app asks on — `None` while a stored session predates it,
/// which never gates; the first account poll fills it — and the
/// direct-message settings while they are on.
type DeviceSession = {
  User: CurrentUser
  /// The fingerprint of the key this device signs with, so a devices
  /// list can name its own row. Empty for a stored session that
  /// predates it.
  DeviceFingerprint: string
  UnreadNotificationsCount: int
  PasteisMode: bool
  /// Whether translated bodies show by themselves, from the settings read.
  AutomaticTranslation: bool
  TermsVersion: string
  TermsAccepted: bool option
  Remotes: MeRemotes option
  /// The organizations the account may post as, oldest membership
  /// first. Empty with no membership; the first account poll fills
  /// what a stored session predates.
  Organizations: MeOrganization list
}

/// One draft as the commit it would become, as POST
/// /api/v1/commits/preview returns it. Nothing is kept.
type CommitPreview = {
  Body: string
  BodySegments: Segment list
  PreviewSegments: Segment list option
  Mentions: Mention list
  /// The guilds the body's hashtags name, by lowercase handle.
  GuildMentions: Map<string, GuildSummary>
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

module UserSettings =
  /// Reads the `{data: ...}` envelope of GET /api/v1/me/settings.
  val decode: body: string -> Result<UserSettings, DecodeFailure>

/// The signed-in account, as GET /api/v1/me returns it. The
/// organizations ride every signed answer, oldest membership first,
/// and never stand absent: an answer without the key carries none.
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

module Me =
  /// Reads the signed-in account envelope, from GET /api/v1/me and the sign-in responses.
  val decode: body: string -> Result<Me, DecodeFailure>

  /// Reads the membership rows one JSON element carries — every
  /// signed answer's shape, which the stored session file reuses. An
  /// absent key carries none.
  val decodeOrganizations:
    element: System.Text.Json.JsonElement ->
      Result<MeOrganization list, DecodeFailure>

  /// One membership row as a JSON node: the wire's own field names,
  /// written with the JSON vocabulary the signed requests use.
  val encodeOrganization: org: MeOrganization -> System.Text.Json.Nodes.JsonNode

  /// Reads the followed users who are live right now, from GET /api/v1/me/live-following.
  val decodeLiveFollowing: body: string -> Result<User list, DecodeFailure>

/// One device the account approved, as GET /api/v1/me/devices lists
/// them: the app's name and the device label it chose, never the key
/// itself, only its fingerprint.
type Device = {
  Id: string
  Name: string
  AppName: string option
  Fingerprint: string
  ApprovedAt: DateTimeOffset
  LastUsedAt: DateTimeOffset option
}

module Devices =
  /// Reads the `{data: [...]}` envelope of GET /api/v1/me/devices.
  val decode: body: string -> Result<Device list, DecodeFailure>

module Failure =
  /// Reads the error envelope `{message, code}` of a signed API request.
  val decode: body: string -> Result<Failure, DecodeFailure>

module Commit =
  /// Reads the `{data: commit}` envelope of POST /api/v1/commits.
  val decodeCreated: body: string -> Result<Commit, DecodeFailure>

module CommitTranslation =
  /// Reads the `{translation: ...}` envelope of POST
  /// /api/v1/commits/{commit}/translation. The body carries no
  /// translation when the site has none to show.
  val decode: body: string -> Result<CommitTranslation option, DecodeFailure>

module CommitPage =
  /// Reads the `{data: commit, ancestors: [...]}` envelope of GET /api/v1/commits/{commit}.
  val decode: body: string -> Result<CommitPage, DecodeFailure>

module ReplyParticipant =
  /// Reads the `{id, handle}` row of the thread read's reply_participants.
  val decode: body: string -> Result<ReplyParticipant, DecodeFailure>

module CommitNode =
  /// Reads a cursor page of commits and tombstones.
  val decodePage: body: string -> Result<Page<CommitNode>, DecodeFailure>

module RelatedCommits =
  /// Reads the plain `{data: [...]}` collection of GET
  /// /api/v1/commits/{commit}/related: the commits closest in meaning
  /// to one commit, closest first, nothing paginated.
  val decode: body: string -> Result<CommitNode list, DecodeFailure>

module SearchProfiles =
  /// Reads the raw `{users: [...], organizations: [...]}` answer of GET
  /// /api/v1/search/profiles: the people and the organizations the term
  /// matched, no data envelope around them.
  val decode: body: string -> Result<ProfileMatches, DecodeFailure>

module SuggestedUsers =
  /// Reads the plain `{data: [...]}` collection of GET
  /// /api/v1/me/suggested-users: the day's page with its spares.
  val decode: body: string -> Result<User list, DecodeFailure>

module SearchCommits =
  /// Reads the plain `{data: [...]}` collection of GET
  /// /api/v1/search/commits: the commits nearest in meaning to the
  /// term, closest first, possibly fewer than the limit asked for.
  val decode: body: string -> Result<CommitNode list, DecodeFailure>

module MentionSuggestions =
  /// Reads the `{data: [...], organizations: [...]}` answer of GET
  /// /api/v1/search/mentions: the people to mention and the
  /// organizations beside them.
  val decode: body: string -> Result<MentionResults, DecodeFailure>

module IssueSuggestions =
  /// Reads the `{issue: {...} | null}` answer of GET
  /// /api/v1/search/issues: the issue or pull request the number
  /// names, or none when the site knows of none.
  val decode: body: string -> Result<Issue option, DecodeFailure>

module SearchTerms =
  /// The people term to send: its trimmed words without the leading
  /// `@`, or none when nothing is left to match.
  val peopleTerm: raw: string -> string voption

  /// The commit term to send, or none while it is under the server's
  /// three-character minimum or over its hundred-character maximum: a
  /// shorter one is never embedded, so the app is told rather than
  /// sent nothing.
  val commitTerm: raw: string -> string voption

  /// The guild term to send: its trimmed words without the leading
  /// `#`, or none when nothing is left to match. The wire's own
  /// search strips the mark too.
  val guildTerm: raw: string -> string voption

module User =
  /// Reads a cursor page of users.
  val decodePage: body: string -> Result<Page<User>, DecodeFailure>

module FollowedOrganization =
  /// Reads a cursor page of followed organizations.
  val decodePage:
    body: string -> Result<Page<FollowedOrganization>, DecodeFailure>

module ProfileDetails =
  /// Reads one profile and the signed viewer's relation to it.
  val decode: body: string -> Result<ProfileDetails, DecodeFailure>

module LogPage =
  /// Reads one log page and its extras.
  val decode: body: string -> Result<LogPage, DecodeFailure>

module PastelResult =
  /// Reads the result of giving a pastel.
  val decode: body: string -> Result<PastelResult, DecodeFailure>

module MuteResult =
  /// Reads the result of muting or unmuting.
  val decode: body: string -> Result<MuteResult, DecodeFailure>

module BlockResult =
  /// Reads the result of blocking or unblocking.
  val decode: body: string -> Result<BlockResult, DecodeFailure>

module NotificationPage =
  /// Reads a cursor page of notifications and its extras.
  val decode: body: string -> Result<NotificationPage, DecodeFailure>

module Notification =
  /// Reads a cursor page of notifications without the inbox extras.
  val decodePage: body: string -> Result<Page<Notification>, DecodeFailure>

module Inbox =
  /// Reads one page of the remotes inbox and its counts.
  val decode: body: string -> Result<Inbox, DecodeFailure>

module Thread =
  /// Reads one one-to-one thread, from its `{data: thread}` envelope.
  val decode: body: string -> Result<Thread, DecodeFailure>

module OrgThread =
  /// Reads one org thread, from its `{data: thread}` envelope.
  val decode: body: string -> Result<OrgThread, DecodeFailure>

module Message =
  /// Reads one pushed message, from its `{data: message}` envelope.
  val decode: body: string -> Result<Message, DecodeFailure>

module PinResult =
  /// Reads the result of pinning or unpinning.
  val decode: body: string -> Result<PinResult, DecodeFailure>

module MessagePinResult =
  /// Reads the answer of a message pin or unpin.
  val decode: body: string -> Result<MessagePinResult, DecodeFailure>

module ThreadMuteResult =
  /// Reads the result of muting or unmuting.
  val decode: body: string -> Result<ThreadMuteResult, DecodeFailure>

module CreatedOrg =
  /// Reads the id of the org the server started.
  val decode: body: string -> Result<CreatedOrg, DecodeFailure>

module ReactionUses =
  /// Reads the emoji the user reacts with, most used first.
  val decode: body: string -> Result<ReactionUse list, DecodeFailure>

module Reactions =
  /// Reads a message's reactions, in the order they were left.
  val decode: body: string -> Result<Reaction list, DecodeFailure>

module RemoteCandidates =
  /// Reads the people a new remote or org can be started with.
  val decode: body: string -> Result<RemoteCandidate list, DecodeFailure>

module MessageLinkPreview =
  /// Reads a message's link card, which stays empty while it is pending.
  val decode: body: string -> Result<LinkPreview option, DecodeFailure>

module CommitPreview =
  /// Reads one draft as the commit it would become.
  val decode: body: string -> Result<CommitPreview, DecodeFailure>

module ScheduledCommits =
  /// Reads the offset-paginated queue index.
  val decodePage: body: string -> Result<ScheduledPage, DecodeFailure>

  /// Reads one queued commit from its `{data: ...}` envelope.
  val decode: body: string -> Result<ScheduledCommit, DecodeFailure>

module OrganizationProfile =
  /// Reads one public organization profile, from its `{data: ...}`
  /// envelope.
  val decode: body: string -> Result<OrganizationProfile, DecodeFailure>

module Guilds =
  /// Reads one numbered page of the directory envelope.
  val decodePage: body: string -> Result<GuildsPage, DecodeFailure>

  /// Reads one guild board envelope: the commits, the guild row, the
  /// pinned commit, and the moderator fact.
  val decodeBoard: body: string -> Result<GuildBoard, DecodeFailure>

  /// Reads the `{data: [...]}` envelope of joined guilds with missed
  /// commit counts and read watermarks.
  val decodeJoined: body: string -> Result<JoinedGuild list, DecodeFailure>

  /// Reads one numbered page of a guild's members and its moderator id.
  val decodeMembers: body: string -> Result<GuildMembersPage, DecodeFailure>

/// What one guild create or edit answers: the guild published at once,
/// or the server's own words for a change that waits for review.
type GuildOutcome =
  | Published of Guild
  | PendingReview of message: string

module GuildOutcomes =

  /// Reads one guild create or edit answer by its status code: a 200 or
  /// a 201 carries the published guild in `data`, a 202 carries the
  /// server's review message alone.
  val decode: status: int * body: string -> Result<GuildOutcome, DecodeFailure>

/// The transport could not reach the server.
type TransportError<'e> =
  static abstract TransportFailed: message: string -> 'e

/// The server refused the request with a status, a code and a message.
type Rejected<'e> =
  static abstract Refused:
    status: int * code: ErrorCode option * message: string -> 'e

/// The server answered with JSON this client could not read.
type DecodeError<'e> =
  static abstract DecodeFailed: failure: DecodeFailure -> 'e
