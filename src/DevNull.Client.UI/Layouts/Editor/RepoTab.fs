module DevNull.Client.Editor.RepoTab

open System
open System.Reactive.Disposables
open System.Reactive.Subjects
open Avalonia
open Avalonia.Controls
open Avalonia.Controls.Primitives
open Avalonia.Layout
open Avalonia.Threading
open Avalonia.Media
open NXUI.Extensions
open FSharp.Control.Reactive
open MVUish.Avalonia
open DevNull.Client
open DevNull.Client.Editor
open DevNull.Client.AttachmentSources
open DevNull.Client.Components
open DevNull.Client.Components.CommitCard
open DevNull.Client.Components.UserFlyout
open DevNull.Client.Core.Api
open DevNull.Client.Core.ApiTypes
open DevNull.Client.Core.Capabilities
open DevNull.Client.Core.Http
open DevNull.Client.Env
open DevNull.Client.Errors
open DevNull.Client.Formatting
open DevNull.Client.ImageCache
open DevNull.Client.Profiles
open DevNull.Client.Remotes
open DevNull.Client.Stores
open DevNull.Client.TranslationCache
open DevNull.Client.UserSettingsStore
open DevNull.Client.UiClock

type RepoKind =
  | UserRepo
  | OrgRepo

type OrgFeed =
  | Commits
  | Mentions

type FollowedList =
  | Followers
  | Following
  | Admins

type ListState = {
  Kind: FollowedList option
  Items: User list
  Cursor: string option
  Loading: bool
  Error: AppError option
}

type Model = {
  Loading: bool
  Error: AppError option
  Details: ProfileDetails option
  OrgDetails: OrganizationProfile option
  Commits: CommitNode list
  CommitsCursor: string option
  CommitsLoading: bool
  CommitsError: AppError option
  Mentions: CommitNode list
  MentionsCursor: string option
  MentionsLoading: bool
  MentionsError: AppError option
  MentionsLoaded: bool
  OrgFeed: OrgFeed
  List: ListState
  FollowBusy: bool
  Cards: EditorCards.State
  Now: DateTimeOffset
}

type Msg =
  | ProfileFetched of Result<ProfileDetails, AppError>
  | OrgFetched of Result<OrganizationProfile, AppError>
  | CommitsFetched of Result<Page<CommitNode>, AppError>
  | CommitsAppended of Result<Page<CommitNode>, AppError>
  | MentionsFetched of Result<Page<CommitNode>, AppError>
  | MentionsAppended of Result<Page<CommitNode>, AppError>
  | OrgFeedSelected of OrgFeed
  | MoreCommits
  | FollowToggled
  | FollowDone of ProfileDetails * Result<unit, AppError>
  | OrgFollowDone of OrganizationProfile * Result<unit, AppError>
  | ListToggled of FollowedList
  | ListFetched of FollowedList * Result<Page<User>, AppError>
  | ListAppended of FollowedList * Result<Page<User>, AppError>
  | MoreListRequested
  | CardMsg of EditorCards.Msg
  | ClockTicked of moment: DateTimeOffset

type Props<'env
  when 'env :> IProvideClock
  and 'env :> IProvideNonceSource
  and 'env :> IProvideSigner
  and 'env :> IProvideHttp
  and 'env :> IProvideUiClock
  and 'env :> IProvideImageCache
  and 'env :> IProvideProfiles
  and 'env :> IProvideDispatcher
  and 'env :> IProvideRemotes
  and 'env :> IProvideTranslations
  and 'env :> IProvideUserSettings
  and 'env :> IProvideAttachmentSources
  and 'env :> IProvideBrowser> = {
  Env: 'env
  Session: SignedInSession
  Handle: string
  Kind: RepoKind
  Zone: Zone
  Now: unit -> DateTimeOffset
  OnOpenCommit: Commit -> unit
  OnReply: Commit -> unit
  OnQuote: Commit -> unit
  OnOpenRepo: string -> unit
  OnOpenOrg: string -> unit
  OnOpenGuild: string -> unit
  OnShared: User -> unit
}

let emptyList = {
  Kind = None
  Items = []
  Cursor = None
  Loading = false
  Error = None
}

let initial = {
  Loading = true
  Error = None
  Details = None
  OrgDetails = None
  Commits = []
  CommitsCursor = None
  CommitsLoading = true
  CommitsError = None
  Mentions = []
  MentionsCursor = None
  MentionsLoading = false
  MentionsError = None
  MentionsLoaded = false
  OrgFeed = Commits
  List = emptyList
  FollowBusy = false
  Cards = EditorCards.empty
  Now = DateTimeOffset.MinValue
}

let fetchProfile(props: Props<'env>) : Async<Result<ProfileDetails, AppError>> =
  Users.get(
    props.Env,
    {
      KeyFile = props.Session.KeyFile
      Username = props.Handle
    }
  )

let fetchOrg
  (props: Props<'env>)
  : Async<Result<OrganizationProfile, AppError>> =
  Organizations.get(
    props.Env,
    {
      KeyFile = props.Session.KeyFile
      Handle = props.Handle
    }
  )

let fetchCommits
  (props: Props<'env>, cursor: string option)
  : Async<Result<Page<CommitNode>, AppError>> =
  match props.Kind with
  | UserRepo ->
    Users.commits(
      props.Env,
      {
        KeyFile = props.Session.KeyFile
        Username = props.Handle
        Replies = false
        Cursor = cursor
      }
    )
  | OrgRepo ->
    Organizations.commits(
      props.Env,
      {
        KeyFile = props.Session.KeyFile
        Handle = props.Handle
        Cursor = cursor
      }
    )

let fetchMentions
  (props: Props<'env>, cursor: string option)
  : Async<Result<Page<CommitNode>, AppError>> =
  Organizations.mentions(
    props.Env,
    {
      KeyFile = props.Session.KeyFile
      Handle = props.Handle
      Cursor = cursor
    }
  )

[<Struct>]
type RemoteList =
  | RemoteFollowers
  | RemoteFollowing

let fetchList
  (props: Props<'env>, kind: RemoteList, cursor: string option)
  : Async<Result<Page<User>, AppError>> =
  let request: Users.ListRequest = {
    KeyFile = props.Session.KeyFile
    Username = props.Handle
    Cursor = cursor
  }

  match kind with
  | RemoteFollowers -> Users.followers(props.Env, request)
  | RemoteFollowing -> Users.following(props.Env, request)

let follow
  (props: Props<'env>, following: bool)
  : Async<Result<unit, AppError>> =
  let request: Users.Request = {
    KeyFile = props.Session.KeyFile
    Username = props.Handle
  }

  if following then
    Users.unfollow(props.Env, request)
  else
    Users.follow(props.Env, request)

let followOrg
  (props: Props<'env>, following: bool)
  : Async<Result<unit, AppError>> =
  let request: Organizations.Request = {
    KeyFile = props.Session.KeyFile
    Handle = props.Handle
  }

  if following then
    Organizations.unfollow(props.Env, request)
  else
    Organizations.follow(props.Env, request)

let cardsProps(props: Props<'env>) : EditorCards.Props<'env> = {
  Env = props.Env
  Session = props.Session
  Zone = props.Zone
  Surface = EditorCards.Profile
  Now = props.Now
  OnOpenRepo = props.OnOpenRepo
  OnOpenOrg = props.OnOpenOrg
  OnOpenGuild = props.OnOpenGuild
  OnShared = ignore
}

let replaceNode(items: CommitNode list, updated: Commit) =
  items
  |> List.map(function
    | LiveCommit commit when commit.Id = updated.Id -> LiveCommit updated
    | node -> node)

let tombstoneOf(commit: Commit) : Tombstone = {
  Id = commit.Id
  ParentId = commit.ParentId
  DeletedAt = DateTimeOffset.UtcNow
  RepliesCount = commit.RepliesCount
}

let init(props: Props<'env>) =
  let detailsCmd =
    match props.Kind with
    | UserRepo -> Cmd.OfAsync.perform fetchProfile props ProfileFetched
    | OrgRepo -> Cmd.OfAsync.perform fetchOrg props OrgFetched

  {
    initial with
        Cards = EditorCards.initial(cardsProps props)
        Now = props.Now()
  },
  Cmd.batch [
    detailsCmd
    Cmd.OfAsync.perform fetchCommits (props, None) CommitsFetched
  ]

let update(props: Props<'env>, msg: Msg, model: Model) =
  match msg with
  | ProfileFetched result ->
    match result with
    | Ok details ->
      {
        model with
            Loading = false
            Error = None
            Details = Some details
      },
      Cmd.none
    | Error error ->
      {
        model with
            Loading = false
            Error = Some error
      },
      Cmd.none
  | OrgFetched result ->
    match result with
    | Ok details ->
      let list =
        if model.List.Kind = Some Admins then
          {
            model.List with
                Items = details.Admins
                Loading = false
                Cursor = None
                Error = None
          }
        else
          model.List

      {
        model with
            Loading = false
            Error = None
            OrgDetails = Some details
            List = list
      },
      Cmd.none
    | Error error ->
      {
        model with
            Loading = false
            Error = Some error
      },
      Cmd.none
  | CommitsFetched result ->
    match result with
    | Ok page ->
      {
        model with
            Commits = page.Items
            CommitsCursor = page.NextCursor
            CommitsLoading = false
            CommitsError = None
      },
      Cmd.none
    | Error error ->
      {
        model with
            CommitsLoading = false
            CommitsError = Some error
      },
      Cmd.none
  | CommitsAppended result ->
    match result with
    | Ok page ->
      {
        model with
            Commits = model.Commits @ page.Items
            CommitsCursor = page.NextCursor
            CommitsLoading = false
            CommitsError = None
      },
      Cmd.none
    | Error error ->
      {
        model with
            CommitsLoading = false
            CommitsError = Some error
      },
      Cmd.none
  | MentionsFetched result ->
    match result with
    | Ok page ->
      {
        model with
            Mentions = page.Items
            MentionsCursor = page.NextCursor
            MentionsLoading = false
            MentionsError = None
            MentionsLoaded = true
      },
      Cmd.none
    | Error error ->
      {
        model with
            MentionsLoading = false
            MentionsError = Some error
      },
      Cmd.none
  | MentionsAppended result ->
    match result with
    | Ok page ->
      {
        model with
            Mentions = model.Mentions @ page.Items
            MentionsCursor = page.NextCursor
            MentionsLoading = false
            MentionsError = None
      },
      Cmd.none
    | Error error ->
      {
        model with
            MentionsLoading = false
            MentionsError = Some error
      },
      Cmd.none
  | OrgFeedSelected feed ->
    if props.Kind <> OrgRepo then
      model, Cmd.none
    elif
      feed = Mentions && not model.MentionsLoaded && not model.MentionsLoading
    then
      {
        model with
            OrgFeed = feed
            MentionsLoading = true
            MentionsError = None
      },
      Cmd.OfAsync.perform fetchMentions (props, None) MentionsFetched
    else
      { model with OrgFeed = feed }, Cmd.none
  | MoreCommits ->
    match props.Kind, model.OrgFeed with
    | OrgRepo, Mentions ->
      match model.MentionsCursor with
      | Some cursor ->
        {
          model with
              MentionsLoading = true
              MentionsError = None
        },
        Cmd.OfAsync.perform fetchMentions (props, Some cursor) MentionsAppended
      | None -> model, Cmd.none
    | _ ->
      match model.CommitsCursor with
      | Some cursor ->
        {
          model with
              CommitsLoading = true
              CommitsError = None
        },
        Cmd.OfAsync.perform fetchCommits (props, Some cursor) CommitsAppended
      | None -> model, Cmd.none
  | FollowToggled ->
    match props.Kind with
    | UserRepo ->
      match model.Details with
      | Some details when not model.FollowBusy ->
        let wasFollowing = details.IsFollowing
        let shift = if wasFollowing then -1 else 1

        let profile = {
          details.Profile with
              FollowersCount =
                details.Profile.FollowersCount
                |> Option.map(fun count -> max 0 (count + shift))
        }

        let nextDetails = {
          details with
              IsFollowing = not wasFollowing
              Profile = profile
        }

        {
          model with
              Details = Some nextDetails
              FollowBusy = true
              Error = None
        },
        Cmd.OfAsync.perform follow (props, wasFollowing) (fun result ->
          FollowDone(details, result))
      | _ -> model, Cmd.none
    | OrgRepo ->
      match model.OrgDetails with
      | Some org when not model.FollowBusy ->
        let wasFollowing = org.IsFollowing
        let shift = if wasFollowing then -1 else 1

        let nextOrg = {
          org with
              IsFollowing = not wasFollowing
              FollowersCount =
                org.FollowersCount
                |> Option.map(fun count -> max 0 (count + shift))
        }

        {
          model with
              OrgDetails = Some nextOrg
              FollowBusy = true
              Error = None
        },
        Cmd.OfAsync.perform followOrg (props, wasFollowing) (fun result ->
          OrgFollowDone(org, result))
      | _ -> model, Cmd.none
  | FollowDone(prior, result) ->
    match result with
    | Ok() ->
      {
        model with
            FollowBusy = false
            Error = None
      },
      Cmd.none
    | Error error ->
      {
        model with
            Details = Some prior
            FollowBusy = false
            Error = Some error
      },
      Cmd.none
  | OrgFollowDone(prior, result) ->
    match result with
    | Ok() ->
      {
        model with
            FollowBusy = false
            Error = None
      },
      Cmd.none
    | Error error ->
      {
        model with
            OrgDetails = Some prior
            FollowBusy = false
            Error = Some error
      },
      Cmd.none
  | ListToggled kind ->
    if model.List.Kind = Some kind then
      { model with List = emptyList }, Cmd.none
    else
      match kind with
      | Admins ->
        let items =
          model.OrgDetails |> Option.map _.Admins |> Option.defaultValue []

        {
          model with
              List = {
                emptyList with
                    Kind = Some Admins
                    Items = items
              }
        },
        Cmd.none
      | Followers ->
        let next = {
          model with
              List = {
                emptyList with
                    Kind = Some Followers
                    Loading = true
              }
        }

        next,
        Cmd.OfAsync.perform
          fetchList
          (props, RemoteFollowers, None)
          (fun result -> ListFetched(Followers, result))
      | Following ->
        let next = {
          model with
              List = {
                emptyList with
                    Kind = Some Following
                    Loading = true
              }
        }

        next,
        Cmd.OfAsync.perform
          fetchList
          (props, RemoteFollowing, None)
          (fun result -> ListFetched(Following, result))
  | ListFetched(kind, result) ->
    if model.List.Kind <> Some kind then
      model, Cmd.none
    else
      match result with
      | Ok page ->
        {
          model with
              List = {
                model.List with
                    Loading = false
                    Error = None
                    Items = page.Items
                    Cursor = page.NextCursor
              }
        },
        Cmd.none
      | Error error ->
        {
          model with
              List = {
                model.List with
                    Loading = false
                    Error = Some error
              }
        },
        Cmd.none
  | ListAppended(kind, result) ->
    if model.List.Kind <> Some kind then
      model, Cmd.none
    else
      match result with
      | Ok page ->
        {
          model with
              List = {
                model.List with
                    Loading = false
                    Error = None
                    Items = model.List.Items @ page.Items
                    Cursor = page.NextCursor
              }
        },
        Cmd.none
      | Error error ->
        {
          model with
              List = {
                model.List with
                    Loading = false
                    Error = Some error
              }
        },
        Cmd.none
  | MoreListRequested ->
    match model.List.Kind, model.List.Cursor with
    | Some Followers, Some cursor ->
      {
        model with
            List = {
              model.List with
                  Loading = true
                  Error = None
            }
      },
      Cmd.OfAsync.perform
        fetchList
        (props, RemoteFollowers, Some cursor)
        (fun result -> ListAppended(Followers, result))
    | Some Following, Some cursor ->
      {
        model with
            List = {
              model.List with
                  Loading = true
                  Error = None
            }
      },
      Cmd.OfAsync.perform
        fetchList
        (props, RemoteFollowing, Some cursor)
        (fun result -> ListAppended(Following, result))
    | _ -> model, Cmd.none
  | CardMsg msg ->
    let cards, cmd, effects =
      EditorCards.update(cardsProps props, msg, model.Cards)

    let next =
      effects
      |> List.fold
        (fun current effect ->
          match effect with
          | EditorCards.CommitChanged updated -> {
              current with
                  Commits = replaceNode(current.Commits, updated)
                  Mentions = replaceNode(current.Mentions, updated)
                  Details =
                    current.Details
                    |> Option.map(fun details ->
                      if
                        details.PinnedCommit
                        |> Option.exists(fun node ->
                          match node with
                          | LiveCommit commit -> commit.Id = updated.Id
                          | Tombstone tombstone -> tombstone.Id = updated.Id)
                      then
                        {
                          details with
                              PinnedCommit = Some(LiveCommit updated)
                        }
                      else
                        details)
            }
          | EditorCards.CommitDeleted commitId ->
            let tombstone(node: CommitNode) =
              match node with
              | LiveCommit commit when commit.Id = commitId ->
                Tombstone(tombstoneOf commit)
              | node -> node

            {
              current with
                  Commits = current.Commits |> List.map tombstone
                  Mentions = current.Mentions |> List.map tombstone
                  Details =
                    current.Details
                    |> Option.map(fun details -> {
                      details with
                          PinnedCommit =
                            details.PinnedCommit |> Option.map tombstone
                    })
            }
          | EditorCards.PinChanged(pinned, updated) -> {
              current with
                  Commits = replaceNode(current.Commits, updated)
                  Mentions = replaceNode(current.Mentions, updated)
                  Details =
                    current.Details
                    |> Option.map(fun details -> {
                      details with
                          PinnedCommit =
                            if pinned then
                              Some(LiveCommit updated)
                            elif
                              details.PinnedCommit
                              |> Option.exists(fun node ->
                                match node with
                                | LiveCommit commit -> commit.Id = updated.Id
                                | Tombstone tombstone ->
                                  tombstone.Id = updated.Id)
                            then
                              None
                            else
                              details.PinnedCommit
                    })
            }
          | EditorCards.Failed error -> { current with Error = Some error })
        { model with Cards = cards }

    next, EditorCards.mapCmd(CardMsg, cmd)
  | ClockTicked moment ->
    let next = { model with Now = moment }

    next, Cmd.none

let subscribe(props: Props<'env>, model: Model) : Sub<Msg> =
  [
    Sub.fromObservable
      "clock"
      (props.Env.UiClock.Minute |> Observable.map ClockTicked)

    Sub.fromObservable
      "card-clock"
      (props.Env.UiClock.Minute
       |> Observable.map(fun tick -> CardMsg(EditorCards.ClockTicked tick)))
  ]
  |> Sub.batch

let statPair(count: int, label: string) : Control =
  StackPanel()
    .Orientation(Orientation.Horizontal)
    .Spacing(4.0)
    .VerticalAlignment(VerticalAlignment.Center)
    .Children(
      TextBlock().Classes(Theme.name Theme.StatNum).Text(string count),
      TextBlock().Classes(Theme.name Theme.Muted).Text(label)
    )

let chip(text: string, lane: Lane option) : Control =
  let label =
    TextBlock().Classes(Theme.name Theme.Mono).FontSize(11.0).Text(text)

  Theme.laneText(label, lane)

  let chip =
    Border()
      .Classes(Theme.name Theme.Chip)
      .Padding(8.0, 2.0, 8.0, 2.0)
      .VerticalAlignment(VerticalAlignment.Center)
      .Child(label)

  Theme.laneBorder(chip, lane)
  chip

let levelChip(achievements: Achievements, lane: Lane option) : Control =
  chip($"Lv. {achievements.Level} · {achievements.Rank}", lane)

let streakChip(streaks: Streaks, lane: Lane option) : Control =
  chip($"streak {streaks.Current} · longest {streaks.Longest}", lane)

let badgeChip(badge: Badge, lane: Lane option) : Control =
  let progress = max 0 badge.Progress
  let target = max 1 badge.Target

  let status =
    if badge.Unlocked then
      $"unlocked · {progress}/{target}"
    else
      $"{progress}/{target}"

  let bar =
    ProgressBar()
      .Minimum(0.0)
      .Maximum(float target)
      .Value(float progress)
      .Height(4.0)

  let body =
    StackPanel()
      .Spacing(2.0)
      .Children(
        TextBlock().Text(badge.Icon).Classes(Theme.name Theme.Mono),
        TextBlock().Text(badge.Name).Classes(Theme.name Theme.Subtitle),
        TextBlock()
          .Text(status)
          .Classes(Theme.name Theme.Mono, Theme.name Theme.Muted),
        bar
      )

  let shield =
    Border()
      .Name($"RepoBadge-{badge.Id}")
      .Classes(Theme.name Theme.Chip)
      .Padding(8.0, 4.0, 8.0, 4.0)
      .Child(body)

  if badge.Unlocked then
    Theme.laneBorder(shield, lane)

  shield

let shieldsView(details: ProfileDetails) : Control =
  let lane = details.Profile.Lane

  let chips: Control array = [|
    match details.Achievements with
    | Some achievements ->
      yield levelChip(achievements, lane)

      for badge in achievements.Badges do
        yield badgeChip(badge, lane)
    | None -> ()

    match details.Streaks with
    | Some streaks -> yield streakChip(streaks, lane)
    | None -> ()
  |]

  if Array.isEmpty chips then
    Panel()
  else
    let wrapped =
      WrapPanel().Orientation(Orientation.Horizontal).Children(chips)

    wrapped.Classes(Theme.name Theme.SurfaceBack).Margin(0.0, 2.0, 0.0, 2.0)

let activityView(activity: Activity, lane: Lane option) : Control =
  let caption =
    TextBlock()
      .Name("RepoActivityScale")
      .Classes(Theme.name Theme.Mono)
      .Text($"activity · {activity.Scale}")

  match activity.Buckets with
  | [] -> StackPanel().Children(caption)
  | buckets ->
    let maxCount = buckets |> List.maxBy _.Count |> _.Count |> max 1

    let bars: Control array = [|
      for bucket in buckets do
        let height = 8.0 + float bucket.Count / float maxCount * 44.0

        let bar =
          Border()
            .Width(6.0)
            .Height(height)
            .CornerRadius(1.0)
            .VerticalAlignment(VerticalAlignment.Bottom)
            .Margin(0.0, 0.0, 1.0, 0.0)

        Theme.laneBack(bar, lane)
        ToolTip.SetTip(bar, $"{bucket.Date} · {bucket.Count}")
        bar
    |]

    let graph =
      ScrollViewer()
        .HorizontalScrollBarVisibility(ScrollBarVisibility.Auto)
        .VerticalScrollBarVisibility(ScrollBarVisibility.Disabled)
        .Content(
          StackPanel()
            .Orientation(Orientation.Horizontal)
            .Height(52.0)
            .Children(bars)
        )

    StackPanel().Spacing(4.0).Children(caption, graph)

let readmeView
  (details: ProfileDetails, rowProps: CommitCard.RowProps)
  : Control =
  match details.PinnedCommit with
  | Some(LiveCommit commit) ->
    Border()
      .Name("RepoReadme")
      .Classes(Theme.name Theme.CardBack, Theme.name Theme.Hairline)
      .BorderThickness(Thickness(1.0))
      .CornerRadius(8.0)
      .Padding(10.0)
      .Child(
        StackPanel()
          .Spacing(6.0)
          .Children(
            TextBlock()
              .Text("README — pinned")
              .Classes(Theme.name Theme.Mono, Theme.name Theme.FgMuted),
            CommitCard.feedRow rowProps (LiveCommit commit)
          )
      )
  | Some(Tombstone _) ->
    Border()
      .Name("RepoReadme")
      .Classes(Theme.name Theme.CardBack, Theme.name Theme.Hairline)
      .BorderThickness(Thickness(1.0))
      .CornerRadius(8.0)
      .Padding(10.0)
      .Child(
        TextBlock().Text("README — deleted").Classes(Theme.name Theme.FgMuted)
      )
  | None -> Panel()

let headerView
  (props: Props<'env>, model: Model, dispatch: Dispatch<Msg>)
  : Control =
  match model.Details with
  | None ->
    if model.Loading then
      TextBlock()
        .Text("Loading the repository…")
        .Classes(Theme.name Theme.Mono, Theme.name Theme.FgMuted)
    else
      PageChrome.errorPanel(Observable.single model.Error)
  | Some details ->
    let profile = details.Profile
    let user = profile.User
    let lane = profile.Lane

    let identity =
      StackPanel()
        .Orientation(Orientation.Horizontal)
        .Spacing(12.0)
        .Children(
          Avatar.view {
            Name = user.Name
            Url = user.AvatarUrl
            Lane = lane
            Size = 64.0
            Cache = props.Env.ImageCache
            Square = false
            Viewable = false
          },
          StackPanel()
            .VerticalAlignment(VerticalAlignment.Center)
            .Spacing(3.0)
            .Children(
              TextBlock().Text(user.Name).Classes(Theme.name Theme.Headline),
              ProfileCard.laneHandle(lane, user.Handle),
              TextBlock()
                .Text(
                  [ profile.Location; Some $"joined {profile.CreatedAt.Year}" ]
                  |> List.choose id
                  |> String.concat " · "
                )
                .Classes(Theme.name Theme.Mono, Theme.name Theme.FgMuted),
              TextBlock()
                .Text(profile.Bio |> Option.defaultValue "")
                .Classes(Theme.name Theme.Muted)
                .TextWrapping(TextWrapping.Wrap)
                .IsVisible(profile.Bio.IsSome)
            )
        )

    let follow: Control =
      if user.Handle = props.Session.Session.User.Handle then
        Panel() :> Control
      else
        Button()
          .Name("RepoFollow")
          .Classes(Theme.name Theme.NavButton)
          .Content(if details.IsFollowing then "Unfollow" else "Follow")
          .IsEnabled(not model.FollowBusy)
          .OnClickHandler(fun _ _ -> dispatch FollowToggled)
        :> Control

    let top = Grid()
    top.ColumnDefinitions <- ColumnDefinitions("*,Auto")
    top.Children(identity.Column(0), follow.Column(1)) |> ignore

    let counts =
      StackPanel()
        .Orientation(Orientation.Horizontal)
        .Spacing(16.0)
        .Children(
          statPair(profile.CommitsCount |> Option.defaultValue 0, "commits"),
          Button()
            .Name("RepoFollowers")
            .Classes(Theme.name Theme.GhostButton)
            .Padding(Thickness(0.0))
            .Content(
              statPair(
                profile.FollowersCount |> Option.defaultValue 0,
                "followers"
              )
            )
            .OnClickHandler(fun _ _ -> dispatch(ListToggled Followers)),
          Button()
            .Name("RepoFollowing")
            .Classes(Theme.name Theme.GhostButton)
            .Padding(Thickness(0.0))
            .Content(
              statPair(
                profile.FollowingCount |> Option.defaultValue 0,
                "following"
              )
            )
            .OnClickHandler(fun _ _ -> dispatch(ListToggled Following))
        )

    let error = PageChrome.errorPanel(Observable.single model.Error)

    StackPanel()
      .Spacing(10.0)
      .Children(top, counts, shieldsView(details), error)

let inline withoutScheme(url: string) =
  url.Replace("https://", "").Replace("http://", "")

let linkButton(browser: IBrowser, label: string, url: string) : Control =
  Button()
    .Classes(Theme.name Theme.GhostButton, Theme.name Theme.Mono)
    .Padding(Thickness(6.0, 2.0))
    .Content(label)
    .OnClickHandler(fun _ args ->
      args.Handled <- true
      browser.Open(url) |> ignore)

let orgHeaderView
  (props: Props<'env>, model: Model, dispatch: Dispatch<Msg>)
  : Control =
  match model.OrgDetails with
  | None ->
    if model.Loading then
      TextBlock()
        .Text("Loading the organization…")
        .Classes(Theme.name Theme.Mono, Theme.name Theme.FgMuted)
    else
      PageChrome.errorPanel(Observable.single model.Error)
  | Some org ->
    let orgTag = chip("ORG", org.Lane)
    orgTag.Name <- "RepoOrgTag"

    let nameRow =
      StackPanel()
        .Orientation(Orientation.Horizontal)
        .Spacing(8.0)
        .VerticalAlignment(VerticalAlignment.Center)
        .Children(
          TextBlock().Text(org.Name).Classes(Theme.name Theme.Headline),
          orgTag
        )

    let metaPieces: Control array = [|
      match org.Location with
      | Some loc when not(String.IsNullOrWhiteSpace loc) ->
        TextBlock()
          .Text(loc)
          .Classes(Theme.name Theme.Mono, Theme.name Theme.FgMuted)
          .VerticalAlignment(VerticalAlignment.Center)
      | _ -> ()

      match org.Website with
      | Some url when not(String.IsNullOrWhiteSpace url) ->
        linkButton(props.Env.Browser, withoutScheme url, url)
      | _ -> ()

      match org.GithubUrl with
      | Some url when not(String.IsNullOrWhiteSpace url) ->
        linkButton(props.Env.Browser, "GitHub", url)
      | _ -> ()

      if not(String.IsNullOrWhiteSpace org.HtmlUrl) then
        linkButton(props.Env.Browser, withoutScheme org.HtmlUrl, org.HtmlUrl)
    |]

    let metaDetails: Control array = [|
      nameRow
      ProfileCard.laneHandle(org.Lane, org.Handle)

      if not(Array.isEmpty metaPieces) then
        WrapPanel()
          .Orientation(Orientation.Horizontal)
          .ItemSpacing(8.0)
          .Children(metaPieces)

      TextBlock()
        .Text(org.Bio |> Option.defaultValue "")
        .Classes(Theme.name Theme.Muted)
        .TextWrapping(TextWrapping.Wrap)
        .IsVisible(org.Bio.IsSome)
    |]

    let identity =
      StackPanel()
        .Orientation(Orientation.Horizontal)
        .Spacing(12.0)
        .Children(
          Avatar.view {
            Name = org.Name
            Url = org.AvatarUrl
            Lane = org.Lane
            Size = 64.0
            Cache = props.Env.ImageCache
            Square = true
            Viewable = false
          },
          StackPanel()
            .VerticalAlignment(VerticalAlignment.Center)
            .Spacing(3.0)
            .Children(metaDetails)
        )

    let follow =
      Button()
        .Name("RepoFollow")
        .Classes(Theme.name Theme.NavButton, Theme.name Theme.Mono)
        .Content(if org.IsFollowing then "FOLLOWING" else "FOLLOW")
        .IsEnabled(not model.FollowBusy)
        .OnClickHandler(fun _ _ -> dispatch FollowToggled)

    let top = Grid()
    top.ColumnDefinitions <- ColumnDefinitions("*,Auto")
    top.Children(identity.Column(0), follow.Column(1)) |> ignore

    let countItems: Control array = [|
      statPair(org.FollowersCount |> Option.defaultValue 0, "followers")

      if not org.Admins.IsEmpty then
        Button()
          .Name("RepoAdmins")
          .Classes(Theme.name Theme.GhostButton, Theme.name Theme.Mono)
          .Padding(Thickness(0.0))
          .Content($"ADMINS ({org.Admins.Length})")
          .OnClickHandler(fun _ _ -> dispatch(ListToggled Admins))
    |]

    let counts =
      StackPanel()
        .Orientation(Orientation.Horizontal)
        .Spacing(16.0)
        .Children(countItems)

    let error = PageChrome.errorPanel(Observable.single model.Error)

    StackPanel().Spacing(10.0).Children(top, counts, error)

let listRow(props: Props<'env>, user: User) : Control =
  let row =
    StackPanel()
      .Orientation(Orientation.Horizontal)
      .Spacing(8.0)
      .Children(
        Avatar.view {
          Name = user.Name
          Url = user.AvatarUrl
          Lane = user.Lane
          Size = 28.0
          Cache = props.Env.ImageCache
          Square = false
          Viewable = false
        },
        StackPanel()
          .VerticalAlignment(VerticalAlignment.Center)
          .Spacing(1.0)
          .Children(
            TextBlock().Text(user.Name).Classes(Theme.name Theme.Subtitle),
            ProfileCard.laneHandle(user.Lane, user.Handle)
          )
      )

  Button()
    .Name($"RepoList-{user.Handle}")
    .Classes(Theme.name Theme.NavItem)
    .HorizontalContentAlignment(HorizontalAlignment.Stretch)
    .Content(row)
    .OnClickHandler(fun _ _ -> props.OnOpenRepo user.Handle)

let listSection
  (props: Props<'env>, model: IObservable<Model>, dispatch: Dispatch<Msg>)
  : Control =
  let list = model |> Observable.map _.List |> Slices.gateByRef |> Slices.share

  let header =
    ContentControl()
      .Content(
        PageChrome.rebuildOn(
          list,
          (fun current -> current.Kind),
          fun current ->
            match current.Kind with
            | None -> Panel() :> Control
            | Some kind ->
              let label =
                match kind with
                | Followers -> "FOLLOWERS"
                | Following -> "FOLLOWING"
                | Admins -> "ADMINS"

              DockPanel()
                .LastChildFill(false)
                .Children(
                  TextBlock()
                    .Text(label)
                    .Classes(Theme.name Theme.Mono, Theme.name Theme.FgMuted),
                  Button()
                    .Name("RepoListClose")
                    .Classes(Theme.name Theme.GhostButton)
                    .Padding(Thickness(4.0, 0.0))
                    .Content(TextBlock().Text("×"))
                    .OnClickHandler(fun _ _ -> dispatch(ListToggled kind))
                    .DockRight()
                )
        )
        |> _.ToBinding()
      )

  let loading =
    TextBlock()
      .Text("Reading the list…")
      .Classes(Theme.name Theme.Mono, Theme.name Theme.FgMuted)
      .IsVisible(
        list
        |> Observable.map(fun current ->
          current.Loading && List.isEmpty current.Items)
        |> Observable.distinctUntilChanged
      )

  let error =
    PageChrome.errorPanel(
      list |> Observable.map _.Error |> Observable.distinctUntilChanged
    )

  let hasMore =
    list
    |> Observable.map(fun current -> current.Cursor.IsSome)
    |> Observable.distinctUntilChanged
    |> Slices.share

  let more =
    let button =
      PageChrome.loadMore(hasMore, fun () -> dispatch MoreListRequested)

    button.Name <- "RepoListMore"
    button

  let rows =
    (Feed.view {
      Header = ValueNone
      Items = list |> Observable.map _.Items |> Slices.gateByRef
      KeyOf = fun user -> user.Id
      Row = fun user -> listRow(props, user)
      Footer = ValueSome more
      HasMore = hasMore
      ScrollTo = ValueNone
      Ride = false
      Restore = ValueNone
      OnScroll = ValueNone
      OnRide = ValueNone
      OnNeedMore = ValueNone
    })
      .MaxHeight(320.0)

  StackPanel()
    .Spacing(6.0)
    .Margin(0.0, 4.0, 0.0, 4.0)
    .IsVisible(
      list
      |> Observable.map(fun current -> current.Kind.IsSome)
      |> Observable.distinctUntilChanged
    )
    .Children(header, loading, error, rows)

[<Struct>]
type OrgFeedPillArgs = {
  Name: string
  Label: string
  Choice: OrgFeed
}

let orgFeedPill
  (args: OrgFeedPillArgs, model: IObservable<Model>, dispatch: Dispatch<Msg>)
  : Control =
  let active =
    model
    |> Observable.map(fun current -> current.OrgFeed = args.Choice)
    |> Observable.distinctUntilChanged

  let pill =
    Button()
      .Name(args.Name)
      .Classes(Theme.name Theme.FilterPill, Theme.name Theme.Mono)
      .Content(args.Label)
      .OnClickHandler(fun _ _ -> dispatch(OrgFeedSelected args.Choice))

  Theme.bindClass(pill, Theme.FilterPillActive, active) |> ignore
  pill

let orgFeedSwitch
  (model: IObservable<Model>, dispatch: Dispatch<Msg>)
  : Control =
  StackPanel()
    .Name("RepoOrgFeedSwitch")
    .Orientation(Orientation.Horizontal)
    .Spacing(8.0)
    .Children(
      orgFeedPill(
        {
          Name = "RepoOrgCommits"
          Label = "COMMITS"
          Choice = Commits
        },
        model,
        dispatch
      ),
      orgFeedPill(
        {
          Name = "RepoOrgMentions"
          Label = "MENTIONS"
          Choice = Mentions
        },
        model,
        dispatch
      )
    )

let inline activeItems(kind: RepoKind, current: Model) =
  match kind, current.OrgFeed with
  | OrgRepo, Mentions -> current.Mentions
  | _ -> current.Commits

let inline activeCursor(kind: RepoKind, current: Model) =
  match kind, current.OrgFeed with
  | OrgRepo, Mentions -> current.MentionsCursor
  | _ -> current.CommitsCursor

let inline activeError(kind: RepoKind, current: Model) =
  match kind, current.OrgFeed with
  | OrgRepo, Mentions -> current.MentionsError
  | _ -> current.CommitsError

let view
  (props: Props<'env>, model: IObservable<Model>, dispatch: Dispatch<Msg>)
  : Control =
  let cardDispatch msg = dispatch(CardMsg msg)

  let cards = model |> Observable.map _.Cards |> Slices.share

  let fallback =
    function
    | Opened commit -> props.OnOpenCommit commit
    | ReplyToggled commit -> props.OnReply commit
    | QuoteRequested commit -> props.OnQuote commit
    | MoreRepliesRequested commit -> props.OnOpenCommit commit
    | _ -> ()

  let rowProps =
    EditorCards.row {
      Props = cardsProps props
      State = cards
      Dispatch = cardDispatch
      OnEvent = EditorCards.event(cardDispatch, fallback)
    }

  let profileHeader =
    match props.Kind with
    | UserRepo ->
      ContentControl()
        .Content(
          PageChrome.rebuildOn(
            model,
            (fun current ->
              current.Details,
              current.FollowBusy,
              current.Loading,
              current.Error),
            fun current -> headerView(props, current, dispatch)
          )
          |> _.ToBinding()
        )
    | OrgRepo ->
      ContentControl()
        .Content(
          PageChrome.rebuildOn(
            model,
            (fun current ->
              current.OrgDetails,
              current.FollowBusy,
              current.Loading,
              current.Error),
            fun current -> orgHeaderView(props, current, dispatch)
          )
          |> _.ToBinding()
        )

  let commitsEmpty =
    TextBlock()
      .Text(
        model
        |> Observable.map(fun current ->
          match props.Kind, current.OrgFeed with
          | OrgRepo, Mentions ->
            if current.MentionsLoading then
              "Reading mentions…"
            else
              "No mentions yet."
          | _ ->
            if current.CommitsLoading then
              "Reading commits…"
            else
              "No commits yet.")
        |> Observable.distinctUntilChanged
      )
      .Classes(Theme.name Theme.Mono, Theme.name Theme.FgMuted)
      .IsVisible(
        model
        |> Observable.map(fun current ->
          List.isEmpty(activeItems(props.Kind, current)))
        |> Observable.distinctUntilChanged
      )

  let commitsError =
    PageChrome.errorPanel(
      model
      |> Observable.map(fun current -> activeError(props.Kind, current))
      |> Observable.distinctUntilChanged
    )

  let headerItems: Control array =
    match props.Kind with
    | UserRepo ->
      let pinnedSlot = new SerialDisposable()

      let pinnedHost =
        ContentControl()
          .Content(
            PageChrome.rebuildOn(
              model,
              (fun current -> current.Details |> Option.bind _.PinnedCommit),
              fun current ->
                match current.Details with
                | Some details ->
                  match details.PinnedCommit with
                  | Some _ ->
                    let scoped =
                      EditorCards.scope(
                        EditorCards.nextGate pinnedSlot,
                        rowProps
                      )

                    readmeView(details, scoped)
                  | None ->
                    pinnedSlot.Disposable <- Disposable.Empty
                    Panel()
                | None ->
                  pinnedSlot.Disposable <- Disposable.Empty
                  Panel()
            )
            |> _.ToBinding()
          )

      let activityHost =
        ContentControl()
          .Content(
            PageChrome.rebuildOn(
              model,
              (fun current ->
                current.Details
                |> Option.map(fun details ->
                  details.Activity, details.Profile.Lane)),
              fun current ->
                match current.Details with
                | Some details ->
                  match details.Activity with
                  | Some activity ->
                    activityView(activity, details.Profile.Lane)
                  | None -> Panel()
                | None -> Panel()
            )
            |> _.ToBinding()
          )

      [|
        profileHeader
        listSection(props, model, dispatch)
        pinnedHost
        activityHost
        TextBlock()
          .Text($"HISTORY @{props.Handle}")
          .Classes(Theme.name Theme.Mono, Theme.name Theme.FgMuted)
        commitsEmpty
        commitsError
      |]
    | OrgRepo -> [|
        profileHeader
        listSection(props, model, dispatch)
        orgFeedSwitch(model, dispatch)
        commitsEmpty
        commitsError
      |]

  let headerBody =
    StackPanel()
      .Spacing(12.0)
      .Margin(Thickness(16.0, 12.0))
      .Children(headerItems)

  let hasMore =
    model
    |> Observable.map(fun current -> (activeCursor(props.Kind, current)).IsSome)
    |> Observable.distinctUntilChanged
    |> Slices.share

  let more =
    let button = PageChrome.loadMore(hasMore, fun () -> dispatch MoreCommits)

    button.Name <- "RepoMoreCommits"
    button

  let feed =
    (Feed.view {
      Header = ValueSome headerBody
      Items =
        model
        |> Observable.map(fun current -> activeItems(props.Kind, current))
        |> Slices.gateByRef
      KeyOf = FeedParts.nodeKey
      Row = fun node -> CommitCard.feedRow rowProps node
      Footer = ValueSome more
      HasMore = hasMore
      ScrollTo = ValueNone
      Ride = false
      Restore = ValueNone
      OnScroll = ValueNone
      OnRide = ValueNone
      OnNeedMore = ValueSome(fun () -> dispatch MoreCommits)
    })
      .Name("RepoTab")

  Grid()
    .Children(feed, EditorCards.layer(cardsProps props, cards, cardDispatch))

let program(props: Props<'env>) : Program<unit, Model, Msg, Control> =
  Program.mkProgram
    (fun () -> init props)
    (fun msg model -> update(props, msg, model))
    (fun model dispatch -> view(props, model, dispatch))
  |> Program.withSubscription(fun model -> subscribe(props, model))

module Live =

  let count = new BehaviorSubject<int>(0)

  let started() = count.OnNext(count.Value + 1)

  let stopped() = count.OnNext(max 0 (count.Value - 1))

  let current() = count.Value

  let observe = count :> IObservable<int>

let mount(dispatcher: IDispatcher, props: Props<'env>) =
  let view, handle = DevNull.Client.Programs.runPage(dispatcher, program props)

  Live.started()

  let once = new BooleanDisposable()

  let lifetime =
    Disposable.Create(fun () ->
      if not once.IsDisposed then
        once.Dispose()
        handle.Dispose()
        Live.stopped())

  view, lifetime
