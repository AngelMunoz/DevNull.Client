module DevNull.Client.Core.GuildForm

#nowarn "3535"

open DevNull.Client.Core.Commit

/// Every refusal one guild form can meet, one case per leaf member.
type GuildFormError<'e> =
  static abstract GuildNameEmpty: unit -> 'e
  static abstract GuildNameTooLong: length: int -> 'e
  static abstract GuildDescriptionEmpty: unit -> 'e
  static abstract GuildDescriptionTooLong: length: int -> 'e
  static abstract GuildHandleInvalid: raw: string -> 'e
  static abstract GuildNameHandleMismatch: hashtag: string -> 'e
  static abstract GuildEmojiUnknown: emoji: string -> 'e
  static abstract GuildIconTooLarge: fileName: string * size: int -> 'e

  static abstract GuildIconDimensionsTooLarge:
    fileName: string * width: int * height: int -> 'e

  static abstract GuildIconUnsupported: fileName: string -> 'e
  static abstract TooManyGuildIcons: count: int -> 'e

/// A guild display name as the server takes it: non-empty trimmed text
/// of at most 60 code points, carrying the hashtag the name derives.
type GuildName

/// A guild handle as the wire names one: a leading letter followed by
/// letters, marks, digits, or underscores, at most 60 code points,
/// lowercase.
type GuildHandle

/// A guild description as the server takes it: non-empty trimmed text
/// of at most 500 code points.
type GuildDescription

/// One emoji the catalog carries.
type GuildEmoji

/// One icon image checked against the guild's own bounds: at most one
/// file, at most 2 MB, a JPEG, a PNG, or a WebP. The same shape the
/// signed multipart carries.
type GuildIcon = DevNull.Client.Core.Commit.Image

/// One guild to create, or one paused guild to claim: the parsed form.
/// The handle stays empty for a fresh guild — the server derives it —
/// and carries the claimed guild on the claim path.
type NewGuild = {
  Name: GuildName
  Description: GuildDescription
  Emoji: GuildEmoji
  Handle: GuildHandle option
  Icon: GuildIcon option
}

/// One guild to edit: the parsed form for the handle the request
/// names. The handle is not editable; the name must derive to it.
type EditGuild = {
  Name: GuildName
  Description: GuildDescription
  Emoji: GuildEmoji
  RemoveIcon: bool
  Icon: GuildIcon option
}

/// The raw pieces of one create or claim form, as a dialog holds them:
/// the display name, the description, the picked emoji, the staged
/// icon files, and the handle a paused guild is claimed by.
type NewGuildInput = {
  Name: string
  Description: string
  Emoji: string
  Icon: ImageAttachment list
  Claimed: string option
}

/// The raw pieces of one edit form: the display name, the description,
/// the picked emoji, the staged icon files, whether the standing icon
/// comes off, and the handle of the guild being edited.
type EditGuildInput = {
  Name: string
  Description: string
  Emoji: string
  Icon: ImageAttachment list
  RemoveIcon: bool
  Handle: string
}

module GuildNames =

  /// The longest display name accepted, in Unicode code points.
  val maxLength: int

  /// The raw text the name carries.
  val value: name: GuildName -> string

  /// The hashtag the name derives, lowercase and stripped of everything
  /// but letters, marks, digits, and underscores.
  val hashtag: name: GuildName -> string

  /// The hashtag a raw display name derives: every character that is
  /// not a Unicode letter, combining mark, digit, or underscore is
  /// stripped, and the rest is lowercased.
  val hashtagOf: raw: string -> string

  /// Reads one display name.
  val parse: raw: string -> Result<GuildName, 'e> when GuildFormError<'e>

module GuildHandles =

  /// The longest handle accepted, in Unicode code points.
  val maxLength: int

  /// The text the handle carries.
  val value: handle: GuildHandle -> string

  /// Reads one handle: a leading letter followed by letters, marks,
  /// digits, or underscores, at most `maxLength` code points.
  val parse: raw: string -> Result<GuildHandle, 'e> when GuildFormError<'e>

module GuildDescriptions =

  /// The longest description accepted, in Unicode code points.
  val maxLength: int

  /// The raw text the description carries.
  val value: description: GuildDescription -> string

  /// Reads one description.
  val parse: raw: string -> Result<GuildDescription, 'e> when GuildFormError<'e>

module GuildEmojis =

  /// The emoji the value carries.
  val value: emoji: GuildEmoji -> string

  /// Reads one emoji: it must be one of the catalog's cells.
  val parse: raw: string -> Result<GuildEmoji, 'e> when GuildFormError<'e>

module GuildIcons =

  /// The largest icon accepted, in bytes.
  val MaxBytes: int

  /// How many icons one form stages: exactly one at most.
  val MaxCount: int

  /// The widest and tallest icon accepted, in pixels. Enforced by
  /// `parse` from the image header without decoding pixels.
  val MaxPixels: int

  /// Checks the staged files and parses the one icon they carry: none
  /// staged is no icon. Enforces count, byte size, format, and pixel
  /// dimensions.
  val parse:
    images: ImageAttachment list -> Result<GuildIcon option, 'e>
      when GuildFormError<'e>

/// Reads one create or claim form whole.
val parseNewGuild:
  input: NewGuildInput -> Result<NewGuild, 'e> when GuildFormError<'e>

/// Reads one edit form whole: the name must derive to the handle the
/// form edits.
val parseEditGuild:
  input: EditGuildInput -> Result<EditGuild, 'e> when GuildFormError<'e>
