module DevNull.Client.Core.GuildForm

#nowarn "3535"

open System
open System.Text.RegularExpressions
open FsToolkit.ErrorHandling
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

  static abstract GuildIconDimensionsTooLarge:
    fileName: string * width: int * height: int -> 'e

  static abstract GuildIconUnsupported: fileName: string -> 'e
  static abstract TooManyGuildIcons: count: int -> 'e

type GuildName = { Text: string; Hashtag: string }

type GuildHandle = { Text: string }

type GuildDescription = { Text: string }

type GuildEmoji = { Emoji: string }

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

    if
      length <= maxLength
      && raw = raw.ToLowerInvariant()
      && Regex.IsMatch(raw, @"^\p{L}[\p{L}\p{M}\p{N}_]*\z")
    then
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

  let inline uint16BE(bytes: byte array, offset: int) =
    (int bytes[offset] <<< 8) ||| int bytes[offset + 1]

  let inline int32BE(bytes: byte array, offset: int) =
    (int bytes[offset] <<< 24)
    ||| (int bytes[offset + 1] <<< 16)
    ||| (int bytes[offset + 2] <<< 8)
    ||| int bytes[offset + 3]

  let inline uint16LE(bytes: byte array, offset: int) =
    int bytes[offset] ||| (int bytes[offset + 1] <<< 8)

  let inline uint24LE(bytes: byte array, offset: int) =
    int bytes[offset]
    ||| (int bytes[offset + 1] <<< 8)
    ||| (int bytes[offset + 2] <<< 16)

  let inline uint32LE(bytes: byte array, offset: int) =
    uint32 bytes[offset]
    ||| (uint32 bytes[offset + 1] <<< 8)
    ||| (uint32 bytes[offset + 2] <<< 16)
    ||| (uint32 bytes[offset + 3] <<< 24)

  let inline hasFourCC(bytes: byte array, offset: int, code: string) =
    bytes.Length >= offset + 4
    && bytes[offset] = byte code[0]
    && bytes[offset + 1] = byte code[1]
    && bytes[offset + 2] = byte code[2]
    && bytes[offset + 3] = byte code[3]

  let inline isSofMarker(marker: byte) =
    (marker >= 0xC0uy && marker <= 0xC3uy)
    || (marker >= 0xC5uy && marker <= 0xC7uy)
    || (marker >= 0xC9uy && marker <= 0xCBuy)
    || (marker >= 0xCDuy && marker <= 0xCFuy)

  [<TailCall>]
  let rec skipFill(bytes: byte array, offset: int) =
    if offset < bytes.Length && bytes[offset] = 0xFFuy then
      skipFill(bytes, offset + 1)
    else
      offset

  [<TailCall>]
  let rec scanJpeg(bytes: byte array, offset: int) : (int * int) option =
    if offset + 1 >= bytes.Length || bytes[offset] <> 0xFFuy then
      None
    else
      let markerAt = skipFill(bytes, offset + 1)

      if markerAt >= bytes.Length then
        None
      else
        let marker = bytes[markerAt]

        match marker with
        | 0x00uy
        | 0x01uy
        | 0xD8uy -> scanJpeg(bytes, markerAt + 1)
        | m when m >= 0xD0uy && m <= 0xD7uy -> scanJpeg(bytes, markerAt + 1)
        | 0xD9uy
        | 0xDAuy -> None
        | m when isSofMarker m ->
          if markerAt + 7 < bytes.Length then
            let height = uint16BE(bytes, markerAt + 4)
            let width = uint16BE(bytes, markerAt + 6)
            Some(width, height)
          else
            None
        | _ ->
          if markerAt + 2 < bytes.Length then
            let length = uint16BE(bytes, markerAt + 1)

            if length < 2 then
              None
            else
              scanJpeg(bytes, markerAt + 1 + length)
          else
            None

  let dimensionsOf
    (contentType: string, bytes: byte array)
    : (int * int) option =
    match contentType with
    | "image/png" when bytes.Length >= 24 ->
      let width = int32BE(bytes, 16)
      let height = int32BE(bytes, 20)
      Some(width, height)
    | "image/webp" ->
      if hasFourCC(bytes, 12, "VP8X") && bytes.Length >= 30 then
        let width = uint24LE(bytes, 24) + 1
        let height = uint24LE(bytes, 27) + 1
        Some(width, height)
      elif hasFourCC(bytes, 12, "VP8L") && bytes.Length >= 25 then
        let bits = uint32LE(bytes, 21)
        let width = int(bits &&& 0x3FFFu) + 1
        let height = int((bits >>> 14) &&& 0x3FFFu) + 1
        Some(width, height)
      elif hasFourCC(bytes, 12, "VP8 ") && bytes.Length >= 30 then
        let width = uint16LE(bytes, 26) &&& 0x3FFF
        let height = uint16LE(bytes, 28) &&& 0x3FFF
        Some(width, height)
      else
        None
    | "image/jpeg" when bytes.Length >= 4 -> scanJpeg(bytes, 2)
    | _ -> None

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
          | None -> Error('e.GuildIconUnsupported image.FileName)
          | Some contentType ->
            match dimensionsOf(contentType, image.Bytes) with
            | Some(width, height) when width > MaxPixels || height > MaxPixels ->
              Error(
                'e.GuildIconDimensionsTooLarge(image.FileName, width, height)
              )
            | _ ->
              Ok(
                Some {
                  FileName = image.FileName
                  ContentType = contentType
                  Bytes = image.Bytes
                  Hash = CommitImages.sha256 image.Bytes
                }
              )

// The handle one form answers to: the derived hashtag, checked against
// the handle rule, then against the handle the form claims. A fresh
// form carries no handle — the server derives the same one.
let handleFor<'e when GuildFormError<'e>>
  (hashtag: string, target: string option)
  : Result<GuildHandle option, 'e> = result {
  let! handle = GuildHandles.parse hashtag

  match target with
  | None -> return None
  | Some expected when GuildHandles.value handle = expected ->
    return Some handle
  | Some _ -> return! Error('e.GuildNameHandleMismatch hashtag)
}

let parseNewGuild<'e when GuildFormError<'e>>
  (input: NewGuildInput)
  : Result<NewGuild, 'e> = result {
  let claimed =
    input.Claimed |> Option.map(fun raw -> raw.Trim().ToLowerInvariant())

  let! name = GuildNames.parse input.Name
  let! description = GuildDescriptions.parse input.Description
  let! emoji = GuildEmojis.parse input.Emoji
  let! handle = handleFor(GuildNames.hashtag name, claimed)
  let! icon = GuildIcons.parse input.Icon

  return {
    Name = name
    Description = description
    Emoji = emoji
    Handle = handle
    Icon = icon
  }
}

let parseEditGuild<'e when GuildFormError<'e>>
  (input: EditGuildInput)
  : Result<EditGuild, 'e> = result {
  let expected = input.Handle.Trim().ToLowerInvariant()
  let! name = GuildNames.parse input.Name
  let! description = GuildDescriptions.parse input.Description
  let! emoji = GuildEmojis.parse input.Emoji
  let! _ = handleFor(GuildNames.hashtag name, Some expected)
  let! icon = GuildIcons.parse input.Icon

  return {
    Name = name
    Description = description
    Emoji = emoji
    RemoveIcon = input.RemoveIcon
    Icon = icon
  }
}
