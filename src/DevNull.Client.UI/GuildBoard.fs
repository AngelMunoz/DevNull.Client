module DevNull.Client.GuildBoard

open System
open DevNull.Client.Core
open DevNull.Client.Core.ApiTypes
open DevNull.Client.Errors

[<Struct>]
type JoinedGuildHooks = {
  ReadFrom: string -> DateTimeOffset option
  ClearMissed: string -> unit
  Refresh: unit -> unit
}

type BoardState = {
  Guild: Guild option
  Commits: CommitNode list
  Pinned: CommitNode option
  CanModerate: bool
  CurrentPage: int
  HasMore: bool
  Loading: bool
  Wanted: int voption
  Refused: bool
  Failed: bool
}

module GuildBoard =

  let empty = {
    Guild = None
    Commits = []
    Pinned = None
    CanModerate = false
    CurrentPage = 0
    HasMore = false
    Loading = false
    Wanted = ValueNone
    Refused = false
    Failed = false
  }

  let load(state: BoardState) : BoardState = {
    state with
        Loading = true
        Refused = false
        Failed = false
        Wanted = ValueSome 1
  }

  let more(state: BoardState) : BoardState =
    if state.HasMore && not state.Loading then
      {
        state with
            Loading = true
            Wanted = ValueSome(state.CurrentPage + 1)
      }
    else
      state

  let arrived
    (
      state: BoardState,
      page: int,
      outcome: Result<ApiTypes.GuildBoard, AppError>
    ) : BoardState =
    // A stale answer: the surface already asked past this page.
    if state.Wanted <> ValueSome page then
      state
    else
      match outcome with
      | Ok board ->
        let commits =
          if page <= 1 then
            board.Items
          else
            state.Commits @ board.Items

        {
          Guild = Some board.Guild
          Commits = commits
          Pinned = board.PinnedCommit
          CanModerate = board.CanModerate
          CurrentPage = page
          HasMore = board.HasMore
          Loading = false
          Wanted = ValueNone
          Refused = false
          Failed = false
        }
      // Only the 404 the flag-off server or an unknown handle answers
      // marks the state refused; any other failure stays retryable.
      | Error(Refused(status, _, _)) when status = 404 -> {
          state with
              Loading = false
              Wanted = ValueNone
              Refused = true
        }
      | Error _ -> {
          state with
              Loading = false
              Wanted = ValueNone
              Failed = true
        }

  let ordered(state: BoardState) : (CommitNode * bool) list =
    let keyOf(node: CommitNode) =
      match node with
      | LiveCommit commit -> commit.Id
      | Tombstone stone -> stone.Id

    match state.Pinned with
    | Some pinned ->
      (pinned, true)
      :: (state.Commits
          |> List.filter(fun node -> keyOf node <> keyOf pinned)
          |> List.map(fun node -> node, false))
    | None -> state.Commits |> List.map(fun node -> node, false)

  [<Struct>]
  type ReadScan = {
    ReadFrom: DateTimeOffset
    ViewerHandle: string
  }

  [<TailCall>]
  let rec walkFirstRead
    (scan: ReadScan, remaining: CommitNode list, sawOther: bool)
    : string option =
    match remaining with
    | [] -> None
    | Tombstone _ :: rest -> walkFirstRead(scan, rest, sawOther)
    | LiveCommit commit :: rest ->
      if commit.CreatedAt <= scan.ReadFrom then
        if sawOther then Some commit.Id else None
      else
        let fromOther = Author.handle commit.Author <> scan.ViewerHandle
        walkFirstRead(scan, rest, sawOther || fromOther)

  let firstReadCommitId
    (commits: CommitNode list, readFrom: DateTimeOffset, viewerHandle: string)
    : string option =
    walkFirstRead(
      {
        ReadFrom = readFrom
        ViewerHandle = viewerHandle
      },
      commits,
      false
    )

  let applyJoined(guild: Guild, joining: bool) : Guild =
    match joining, guild.IsJoined with
    | true, true -> {
        guild with
            IsJoined = true
            IsMuted = false
      }
    | true, false -> {
        guild with
            IsJoined = true
            IsMuted = false
            MemberCount = guild.MemberCount + 1
      }
    | false, true -> {
        guild with
            IsJoined = false
            MemberCount = max 0 (guild.MemberCount - 1)
      }
    | false, false -> { guild with IsJoined = false }

  let withJoined(state: BoardState, joined: bool) : BoardState = {
    state with
        Guild =
          state.Guild |> Option.map(fun guild -> applyJoined(guild, joined))
  }

  let withMuted(state: BoardState, muted: bool) : BoardState = {
    state with
        Guild =
          state.Guild |> Option.map(fun guild -> { guild with IsMuted = muted })
  }

  let withPinned(state: BoardState, pinned: CommitNode option) : BoardState = {
    state with
        Pinned = pinned
  }

  let inline sameHandle(left: string, right: string) : bool =
    String.Equals(left, right, StringComparison.OrdinalIgnoreCase)

  let readFrom
    (guilds: JoinedGuild list, handle: string)
    : DateTimeOffset option =
    guilds
    |> List.tryFind(fun guild -> sameHandle(guild.Handle, handle))
    |> Option.map _.ReadFrom

  let clearMissed(guilds: JoinedGuild list, handle: string) : JoinedGuild list =
    if
      guilds
      |> List.exists(fun guild ->
        sameHandle(guild.Handle, handle) && guild.MissedCommits <> 0)
    then
      guilds
      |> List.map(fun guild ->
        if sameHandle(guild.Handle, handle) then
          { guild with MissedCommits = 0 }
        else
          guild)
    else
      guilds

  let totalMissed(guilds: JoinedGuild list) : int =
    guilds |> List.sumBy(fun guild -> max 0 guild.MissedCommits)
