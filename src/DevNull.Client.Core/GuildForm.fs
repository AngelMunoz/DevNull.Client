module DevNull.Client.Core.GuildForm

#nowarn "3535"

open System
open System.Text.RegularExpressions
open DevNull.Client.Core.Commit
open DevNull.Client.Core.Emoji
open DevNull.Client.Core.Types

type GuildFormError<'e> =
  static abstract GuildNameEmpty: unit -> 'e
  static abstract GuildNameTooLong: length: int -> 'e
  static abstract GuildDescriptionEmpty: unit -> 'e
  static abstract GuildDescriptionTooLong: length: int -> 'e
  static abstract GuildHandleInvalid: raw: string -> 'e
  static abstract GuildNameHandleMismatch: hashtag: string -> 'e
  static abstract GuildEmojiUnknown: emoji: string -> 'e
  static abstract GuildIconTooLarge: fileName: string * size: int -> 'e
  static abstract GuildIconUnsupported: fileName: string -> 'e
  static abstract TooManyGuildIcons: count: int -> 'e

type GuildName = private {
  Text: string
  Hashtag: string
}

type GuildHandle = private { Text: string }

type GuildDescription = private { Text: string }

type GuildEmoji = private { Emoji: string }

/// One icon rides the same checked shape the signed multipart carries.
type GuildIcon = DevNull.Client.Core.Commit.Image

type NewGuild = {
  Name: GuildName
  Description: GuildDescription
  Emoji: GuildEmoji
  Handle: GuildHandle option
  Icon: GuildIcon option
}

type EditGuild = {
  Name: GuildName
  Description: GuildDescription
  Emoji: GuildEmoji
  RemoveIcon: bool
  Icon: GuildIcon option
}

type NewGuildInput = {
  Name: string
  Description: string
  Emoji: string
  Icon: ImageAttachment list
  Claimed: string option
}

type EditGuildInput = {
  Name: string
  Description: string
  Emoji: string
  Icon: ImageAttachment list
  RemoveIcon: bool
  Handle: string
}

// The hashtag rule: keep Unicode letters, combining marks, digits, and
// underscores; drop the rest; lowercase what stands.
let keepPattern = "[^\p{L}\p{M}\p{N}_]"

module GuildNames =

  let maxLength = 60

  let value(name: GuildName) = name.Text

  let hashtag(name: GuildName) = name.Hashtag

  let hashtagOf(raw: string) =
    let stripped = Regex.Replace(raw, keepPattern, "")
    stripped.ToLowerInvariant()

  let parse<'e when GuildFormError<'e>>(raw: string) : Result<GuildName, 'e> =
    let trimmed = raw.Trim()
    let length = CommitBodies.codePointCount trimmed

    if length = 0 then
      Error('e.GuildNameEmpty())
    elif length > maxLength then
      Error('e.GuildNameTooLong length)
    else
      Ok {
        Text = trimmed
        Hashtag = hashtagOf trimmed
      }

module GuildHandles =

  let maxLength = 60

  let value(handle: GuildHandle) = handle.Text

  let parse<'e when GuildFormError<'e>>(raw: string) : Result<GuildHandle, 'e> =
    let length = CommitBodies.codePointCount raw

    if length > maxLength then
      Error('e.GuildHandleInvalid raw)
    elif Regex.IsMatch(raw, "^\p{L}[\p{L}\p{M}\p{N}_]*$") then
      Ok { Text = raw }
    else
      Error('e.GuildHandleInvalid raw)

module GuildDescriptions =

  let maxLength = 500

  let value(description: GuildDescription) = description.Text

  let parse<'e when GuildFormError<'e>>
    (raw: string)
    : Result<GuildDescription, 'e> =
    let trimmed = raw.Trim()
    let length = CommitBodies.codePointCount trimmed

    if length = 0 then
      Error('e.GuildDescriptionEmpty())
    elif length > maxLength then
      Error('e.GuildDescriptionTooLong length)
    else
      Ok { Text = trimmed }

module GuildEmojis =

  let value(emoji: GuildEmoji) = emoji.Emoji

  let parse<'e when GuildFormError<'e>>(raw: string) : Result<GuildEmoji, 'e> =
    let carried =
      groups |> Array.exists(fun group -> Array.contains raw group.Emoji)

    if carried then
      Ok { Emoji = raw }
    else
      Error('e.GuildEmojiUnknown raw)

module GuildIcons =

  let MaxBytes = 2048 * 1024

  let MaxCount = 1

  let MaxPixels = 6000

  let parse<'e when GuildFormError<'e>>
    (images: ImageAttachment list)
    : Result<GuildIcon option, 'e> =
    let count = List.length images

    if count > MaxCount then
      Error('e.TooManyGuildIcons count)
    else
      match images with
      | [] -> Ok None
      | image :: _ ->
        if image.Bytes.Length > MaxBytes then
          Error('e.GuildIconTooLarge(image.FileName, image.Bytes.Length))
        else
          match CommitImages.detect image.Bytes with
          | Some contentType ->
            Ok(
              Some {
                FileName = image.FileName
                ContentType = contentType
                Bytes = image.Bytes
                Hash = CommitImages.sha256 image.Bytes
              }
            )
          | None -> Error('e.GuildIconUnsupported image.FileName)

// The handle one form answers to: the derived hashtag, checked against
// the handle rule, then against the handle the form claims. A fresh
// form carries no handle — the server derives the same one.
let handleFor<'e when GuildFormError<'e>>
  (hashtag: string, target: string option)
  : Result<GuildHandle option, 'e> =
  match GuildHandles.parse hashtag with
  | Error error -> Error error
  | Ok handle ->
    match target with
    | None -> Ok None
    | Some target when
      String.Equals(
        GuildHandles.value handle,
        target,
        StringComparison.OrdinalIgnoreCase
      )
      ->
      Ok(Some handle)
    | Some _ -> Error('e.GuildNameHandleMismatch hashtag)

let parseNewGuild<'e when GuildFormError<'e>>
  (input: NewGuildInput)
  : Result<NewGuild, 'e> =
  match GuildNames.parse input.Name with
  | Error error -> Error error
  | Ok name ->
    match GuildDescriptions.parse input.Description with
    | Error error -> Error error
    | Ok description ->
      match GuildEmojis.parse input.Emoji with
      | Error error -> Error error
      | Ok emoji ->
        match handleFor(GuildNames.hashtag name, input.Claimed) with
        | Error error -> Error error
        | Ok handle ->
          match GuildIcons.parse input.Icon with
          | Error error -> Error error
          | Ok icon ->
            Ok {
              Name = name
              Description = description
              Emoji = emoji
              Handle = handle
              Icon = icon
            }

let parseEditGuild<'e when GuildFormError<'e>>
  (input: EditGuildInput)
  : Result<EditGuild, 'e> =
  match GuildNames.parse input.Name with
  | Error error -> Error error
  | Ok name ->
    match GuildDescriptions.parse input.Description with
    | Error error -> Error error
    | Ok description ->
      match GuildEmojis.parse input.Emoji with
      | Error error -> Error error
      | Ok emoji ->
        match handleFor(GuildNames.hashtag name, Some input.Handle) with
        | Error error -> Error error
        | Ok _handle ->
          match GuildIcons.parse input.Icon with
          | Error error -> Error error
          | Ok icon ->
            Ok {
              Name = name
              Description = description
              Emoji = emoji
              RemoveIcon = input.RemoveIcon
              Icon = icon
            }
