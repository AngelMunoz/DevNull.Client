module DevNull.Client.Workbench.RepositoryHome

open System
open Avalonia
open Avalonia.Controls
open Avalonia.Layout
open Avalonia.Media
open NXUI.Extensions
open FSharp.Control.Reactive
open MVUish.Avalonia
open DevNull.Client
open DevNull.Client.Components
open DevNull.Client.Components.CommitCard
open DevNull.Client.Core.Api
open DevNull.Client.Core.ApiTypes
open DevNull.Client.Core.Capabilities
open DevNull.Client.Core.Http
open DevNull.Client.Errors
open DevNull.Client.Env
open DevNull.Client.Formatting
open DevNull.Client.ImageCache
open DevNull.Client.Profiles
open DevNull.Client.Stores
open DevNull.Client.Theme
open DevNull.Client.TranslationCache
open DevNull.Client.UserSettingsStore

type RepoKind =
  | UserRepo
  | OrgRepo

type OrgFeed =
  | Commits
  | Mentions

type PeopleKind =
  | Followers
  | Following
  | Admins

type PeopleList = {
  Kind: PeopleKind
  Loading: bool
  Error: AppError option
  Items: User list
  Cursor: string option
}

type Model = {
  Kind: RepoKind
  Handle: string
  Loading: bool
  Error: AppError option
  Details: ProfileDetails option
  Organization: OrganizationProfile option
  OrgTab: OrgFeed
  Commits: CommitNode list
  CommitsCursor: string option
  CommitsLoading: bool
  CommitsError: AppError option
  Mentions: CommitNode list
  MentionsCursor: string option
  MentionsLoading: bool
  MentionsLoaded: bool
  MentionsError: AppError option
  FollowBusy: bool
  FollowError: AppError option
  People: PeopleList option
  PollChoices: Map<string, string>
  Now: DateTimeOffset
}

type Msg =
  | Shown of Result<ProfileDetails, AppError>
  | OrganizationShown of Result<OrganizationProfile, AppError>
  | CommitsFetched of Result<Page<CommitNode>, AppError>
  | MoreCommitsRequested
  | CommitsAppended of Result<Page<CommitNode>, AppError>
  | MentionsFetched of Result<Page<CommitNode>, AppError>
  | MoreMentionsRequested
  | MentionsAppended of Result<Page<CommitNode>, AppError>
  | MoreRequested
  | OrgFeedSelected of feed: OrgFeed
  | FollowToggled
  | FollowDone of wanted: bool * Result<unit, AppError>
  | FollowersRequested
  | FollowingRequested
  | AdminsRequested
  | PeopleFetched of kind: PeopleKind * Result<Page<User>, AppError>
  | MorePeopleRequested
  | PeopleAppended of kind: PeopleKind * Result<Page<User>, AppError>
  | PeopleClosed
  | OpenRepository of handle: string
  | Opened of Commit
  | QuoteRequested of Commit
  | ReplyRequested of Commit
  | ExternalOpened of url: string
  | PollChoiceChanged of Commit * PollOption * chosen: bool
  | PollVoteRequested of Commit
  | PollVotedDone of Result<Commit, AppError>
  | CommitUpdated of Commit
  | CommitDeleted of string
  | ClockTicked of moment: DateTimeOffset

type Props<'env
  when 'env :> IProvideClock
  and 'env :> IProvideNonceSource
  and 'env :> IProvideSigner
  and 'env :> IProvideHttp
  and 'env :> IProvideDispatcher
  and 'env :> IProvideProfiles
  and 'env :> IProvideTranslations
  and 'env :> IProvideUserSettings
  and 'env :> IProvideLogging> = {
  Env: 'env
  Session: SignedInSession option
  Kind: RepoKind
  Handle: string
  KeyFile: string
  ViewerId: string
  Pasteis: bool
  Images: ImageCacheService
  Flyout: DevNull.Client.Components.UserFlyout.Source voption
  Now: IObservable<DateTimeOffset>
  Zone: Zone
  OnOpened: Commit -> unit
  OnReply: Commit -> unit
  OnQuote: Commit -> unit
  OnOpenExternal: string -> unit
  OnOpenRepository: string -> unit
  OnListChanged: bool -> unit
  OnDialog: RowActions.Dialog -> unit
}

[<Struct>]
type View = { Center: Control; Lists: Control }

let inline canFollow(viewerId: string, details: ProfileDetails) =
  details.Profile.User.Id <> viewerId

let fetchProfile(props: Props<'env>) : Async<Result<ProfileDetails, AppError>> =
  Users.get(
    props.Env,
    {
      KeyFile = props.KeyFile
      Username = props.Handle
    }
  )

let fetchOrganization
  (props: Props<'env>)
  : Async<Result<OrganizationProfile, AppError>> =
  Organizations.get(
    props.Env,
    {
      KeyFile = props.KeyFile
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
        KeyFile = props.KeyFile
        Username = props.Handle
        Replies = false
        Cursor = cursor
      }
    )
  | OrgRepo ->
    Organizations.commits(
      props.Env,
      {
        KeyFile = props.KeyFile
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
      KeyFile = props.KeyFile
      Handle = props.Handle
      Cursor = cursor
    }
  )

let fetchPeople
  (props: Props<'env>, kind: PeopleKind, cursor: string option)
  : Async<Result<Page<User>, AppError>> =
  let request: Users.ListRequest = {
    KeyFile = props.KeyFile
    Username = props.Handle
    Cursor = cursor
  }

  match kind with
  | Followers -> Users.followers(props.Env, request)
  | Following -> Users.following(props.Env, request)
  | Admins -> async {
      return
        Ok {
          Items = []
          Links = {
            First = None
            Last = None
            Prev = None
            Next = None
          }
          Path = None
          NextCursor = None
          PrevCursor = None
          PerPage = 0
        }
    }

let follow(props: Props<'env>, wanted: bool) : Async<Result<unit, AppError>> =
  match props.Kind with
  | UserRepo ->
    let request: Users.Request = {
      KeyFile = props.KeyFile
      Username = props.Handle
    }

    if wanted then
      Users.follow(props.Env, request)
    else
      Users.unfollow(props.Env, request)
  | OrgRepo ->
    let request: Organizations.Request = {
      KeyFile = props.KeyFile
      Handle = props.Handle
    }

    if wanted then
      Organizations.follow(props.Env, request)
    else
      Organizations.unfollow(props.Env, request)

let inline adjustCount(delta: int, count: int option) =
  count |> Option.map(fun value -> max 0 (value + delta))

let adjustFollowers(delta: int, profile: Profile) : Profile = {
  profile with
      FollowersCount = adjustCount(delta, profile.FollowersCount)
}

let replaceNode(items: CommitNode list, updated: Commit) =
  items
  |> List.map(function
    | LiveCommit commit when commit.Id = updated.Id -> LiveCommit updated
    | node -> node)

let removeNode(items: CommitNode list, commitId: string) =
  items
  |> List.filter(function
    | LiveCommit commit -> commit.Id <> commitId
    | Tombstone _ -> true)

let inline hasCommit(items: CommitNode list, commitId: string) =
  items
  |> List.exists(function
    | LiveCommit commit -> commit.Id = commitId
    | Tombstone _ -> false)

let vote
  (props: Props<'env>, commit: Commit, option: PollOption)
  : Async<Result<Commit, AppError>> =
  Commits.vote(
    props.Env,
    {
      KeyFile = props.KeyFile
      CommitId = commit.Id
      OptionId = option.Id
    }
  )

let init(props: Props<'env>) : Model * Cmd<Msg> =
  let model: Model = {
    Kind = props.Kind
    Handle = props.Handle
    Loading = true
    Error = None
    Details = None
    Organization = None
    OrgTab = Commits
    Commits = []
    CommitsCursor = None
    CommitsLoading = true
    CommitsError = None
    Mentions = []
    MentionsCursor = None
    MentionsLoading = false
    MentionsLoaded = false
    MentionsError = None
    FollowBusy = false
    FollowError = None
    People = None
    PollChoices = Map.empty
    Now = DateTimeOffset.UtcNow
  }

  let profileCmd =
    match props.Kind with
    | UserRepo -> Cmd.OfAsync.perform fetchProfile props Shown
    | OrgRepo -> Cmd.OfAsync.perform fetchOrganization props OrganizationShown

  model,
  Cmd.batch [
    profileCmd
    Cmd.OfAsync.perform fetchCommits (props, None) CommitsFetched
  ]

let openPeople
  (props: Props<'env>, kind: PeopleKind, model: Model)
  : Model * Cmd<Msg> =
  let list: PeopleList = {
    Kind = kind
    Loading = true
    Error = None
    Items = []
    Cursor = None
  }

  { model with People = Some list },
  Cmd.batch [
    Cmd.ofAction(fun () -> props.OnListChanged true)

    Cmd.OfAsync.perform fetchPeople (props, kind, None) (fun result ->
      PeopleFetched(kind, result))
  ]

let moreCommits(props: Props<'env>, model: Model) : Model * Cmd<Msg> =
  match model.CommitsCursor with
  | Some cursor when not model.CommitsLoading ->
    {
      model with
          CommitsLoading = true
          CommitsError = None
    },
    Cmd.OfAsync.perform fetchCommits (props, Some cursor) CommitsAppended
  | _ -> model, Cmd.none

let moreMentions(props: Props<'env>, model: Model) : Model * Cmd<Msg> =
  match model.MentionsCursor with
  | Some cursor when not model.MentionsLoading ->
    {
      model with
          MentionsLoading = true
          MentionsError = None
    },
    Cmd.OfAsync.perform fetchMentions (props, Some cursor) MentionsAppended
  | _ -> model, Cmd.none

let update(props: Props<'env>, msg: Msg, model: Model) : Model * Cmd<Msg> =
  match msg with
  | Shown result ->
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
  | OrganizationShown result ->
    match result with
    | Ok org ->
      {
        model with
            Loading = false
            Error = None
            Organization = Some org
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
  | MoreCommitsRequested -> moreCommits(props, model)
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
            MentionsLoaded = true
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
  | MoreMentionsRequested -> moreMentions(props, model)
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
  | MoreRequested ->
    match model.Kind, model.OrgTab with
    | OrgRepo, Mentions -> moreMentions(props, model)
    | _ -> moreCommits(props, model)
  | OrgFeedSelected feed ->
    if model.Kind <> OrgRepo || feed = model.OrgTab then
      model, Cmd.none
    else
      let chosen = { model with OrgTab = feed }

      match feed with
      | Mentions when not model.MentionsLoaded && not model.MentionsLoading ->
        {
          chosen with
              MentionsLoading = true
              MentionsError = None
        },
        Cmd.OfAsync.perform fetchMentions (props, None) MentionsFetched
      | _ -> chosen, Cmd.none
  | FollowToggled ->
    match props.Kind with
    | UserRepo ->
      match model.Details with
      | Some details when
        not model.FollowBusy && canFollow(props.ViewerId, details)
        ->
        let wanted = not details.IsFollowing
        let delta = if wanted then 1 else -1

        {
          model with
              Details =
                Some {
                  details with
                      IsFollowing = wanted
                      Profile = adjustFollowers(delta, details.Profile)
                }
              FollowBusy = true
              FollowError = None
        },
        Cmd.OfAsync.perform follow (props, wanted) (fun result ->
          FollowDone(wanted, result))
      | _ -> model, Cmd.none
    | OrgRepo ->
      match model.Organization with
      | Some org when not model.FollowBusy ->
        let wanted = not org.IsFollowing
        let delta = if wanted then 1 else -1

        {
          model with
              Organization =
                Some {
                  org with
                      IsFollowing = wanted
                      FollowersCount = adjustCount(delta, org.FollowersCount)
                }
              FollowBusy = true
              FollowError = None
        },
        Cmd.OfAsync.perform follow (props, wanted) (fun result ->
          FollowDone(wanted, result))
      | _ -> model, Cmd.none
  | FollowDone(wanted, result) ->
    match result with
    | Ok() ->
      {
        model with
            FollowBusy = false
            FollowError = None
      },
      Cmd.none
    | Error error ->
      let delta = if wanted then -1 else 1

      let details =
        model.Details
        |> Option.map(fun current -> {
          current with
              IsFollowing = not wanted
              Profile = adjustFollowers(delta, current.Profile)
        })

      let organization =
        model.Organization
        |> Option.map(fun current -> {
          current with
              IsFollowing = not wanted
              FollowersCount = adjustCount(delta, current.FollowersCount)
        })

      {
        model with
            Details = details
            Organization = organization
            FollowBusy = false
            FollowError = Some error
      },
      Cmd.none
  | FollowersRequested -> openPeople(props, Followers, model)
  | FollowingRequested -> openPeople(props, Following, model)
  | AdminsRequested ->
    match model.Organization with
    | Some org when not org.Admins.IsEmpty ->
      let list: PeopleList = {
        Kind = Admins
        Loading = false
        Error = None
        Items = org.Admins
        Cursor = None
      }

      { model with People = Some list },
      Cmd.ofAction(fun () -> props.OnListChanged true)
    | _ -> model, Cmd.none
  | PeopleFetched(kind, result) ->
    match model.People with
    | Some list when list.Kind = kind ->
      match result with
      | Ok page ->
        {
          model with
              People =
                Some {
                  list with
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
              People =
                Some {
                  list with
                      Loading = false
                      Error = Some error
                }
        },
        Cmd.none
    | _ -> model, Cmd.none
  | MorePeopleRequested ->
    match model.People with
    | Some list when
      list.Kind <> Admins && not list.Loading && list.Cursor.IsSome
      ->
      {
        model with
            People =
              Some {
                list with
                    Loading = true
                    Error = None
              }
      },
      Cmd.OfAsync.perform
        fetchPeople
        (props, list.Kind, list.Cursor)
        (fun result -> PeopleAppended(list.Kind, result))
    | _ -> model, Cmd.none
  | PeopleAppended(kind, result) ->
    match model.People with
    | Some list when list.Kind = kind ->
      match result with
      | Ok page ->
        {
          model with
              People =
                Some {
                  list with
                      Loading = false
                      Error = None
                      Items = list.Items @ page.Items
                      Cursor = page.NextCursor
                }
        },
        Cmd.none
      | Error error ->
        {
          model with
              People =
                Some {
                  list with
                      Loading = false
                      Error = Some error
                }
        },
        Cmd.none
    | _ -> model, Cmd.none
  | PeopleClosed ->
    match model.People with
    | Some _ ->
      { model with People = None },
      Cmd.ofAction(fun () -> props.OnListChanged false)
    | None -> model, Cmd.none
  | OpenRepository handle ->
    model, Cmd.ofAction(fun () -> props.OnOpenRepository handle)
  | Opened commit -> model, Cmd.ofAction(fun () -> props.OnOpened commit)
  | QuoteRequested commit -> model, Cmd.ofAction(fun () -> props.OnQuote commit)
  | ReplyRequested commit -> model, Cmd.ofAction(fun () -> props.OnReply commit)
  | ExternalOpened url ->
    model, Cmd.ofAction(fun () -> props.OnOpenExternal url)
  | PollChoiceChanged(commit, option, chosen) ->
    {
      model with
          PollChoices =
            CommitCard.choose {
              Choices = model.PollChoices
              CommitId = commit.Id
              OptionId = option.Id
              Chosen = chosen
            }
    },
    Cmd.none
  | PollVoteRequested commit ->
    match CommitCard.selectedOption(model.PollChoices, commit) with
    | Some option when
      model.Kind = OrgRepo
      && model.OrgTab = Mentions
      && model.MentionsError.IsSome
      ->
      { model with MentionsError = None },
      Cmd.OfAsync.perform vote (props, commit, option) PollVotedDone
    | Some option when model.CommitsError.IsSome ->
      { model with CommitsError = None },
      Cmd.OfAsync.perform vote (props, commit, option) PollVotedDone
    | Some option ->
      model, Cmd.OfAsync.perform vote (props, commit, option) PollVotedDone
    | None -> model, Cmd.none
  | PollVotedDone result ->
    match result with
    | Ok updated ->
      {
        model with
            Commits = replaceNode(model.Commits, updated)
            Mentions = replaceNode(model.Mentions, updated)
            PollChoices = model.PollChoices |> Map.remove updated.Id
      },
      Cmd.none
    | Error error ->
      if model.Kind = OrgRepo && model.OrgTab = Mentions then
        {
          model with
              MentionsError = Some error
        },
        Cmd.none
      else
        { model with CommitsError = Some error }, Cmd.none
  | CommitUpdated updated when
    hasCommit(model.Commits, updated.Id)
    || hasCommit(model.Mentions, updated.Id)
    ->
    {
      model with
          Commits = replaceNode(model.Commits, updated)
          Mentions = replaceNode(model.Mentions, updated)
    },
    Cmd.none
  | CommitUpdated _ -> model, Cmd.none
  | CommitDeleted commitId when
    hasCommit(model.Commits, commitId) || hasCommit(model.Mentions, commitId)
    ->
    {
      model with
          Commits = removeNode(model.Commits, commitId)
          Mentions = removeNode(model.Mentions, commitId)
    },
    Cmd.none
  | CommitDeleted _ -> model, Cmd.none
  | ClockTicked moment -> { model with Now = moment }, Cmd.none

let subscribe (props: Props<'env>) (_: Model) : Sub<Msg> =
  Sub.fromObservable "clock" (props.Now |> Observable.map ClockTicked)

let inline nodeKey(node: CommitNode) = FeedParts.nodeKey node

let laneKey(lane: Lane option) =
  match lane with
  | Some(LaneIndex index) -> string index
  | Some(LaneColor color) -> color
  | None -> "fallback"

let laneSlot(lane: Lane option) =
  match lane with
  | Some(LaneIndex index) -> $"lane {index}"
  | Some(LaneColor color) -> $"lane {color}"
  | None -> "lane —"

let inline withoutScheme(url: string) : string =
  url.Replace("https://", "").Replace("http://", "")

let metaText(details: ProfileDetails) : string =
  [
    Some(laneSlot details.Profile.Lane)
    details.Profile.Location
    Some($"joined {details.Profile.CreatedAt.Year}")
  ]
  |> List.choose id
  |> String.concat " · "

let orgMetaText(org: OrganizationProfile) : string =
  [ Some(laneSlot org.Lane); org.Location ]
  |> List.choose id
  |> String.concat " · "

let bioText(details: ProfileDetails) : string =
  details.Profile.Bio
  |> Option.orElse details.Profile.User.Bio
  |> Option.defaultValue ""

let statsText(details: ProfileDetails) : string =
  [
    details.Streaks
    |> Option.map(fun streaks ->
      $"streak {streaks.Current} · longest {streaks.Longest}")

    details.Achievements
    |> Option.map(fun achievements ->
      $"level {achievements.Level} · {achievements.Rank} · {achievements.Xp} xp")
  ]
  |> List.choose id
  |> String.concat " · "

let peopleTitle(handle: string, people: PeopleList) =
  let kind =
    match people.Kind with
    | Followers -> "FOLLOWERS"
    | Following -> "FOLLOWING"
    | Admins -> "ADMINS"

  $"{kind} · @{handle}"

let inline activeOrgItems(model: Model) =
  match model.OrgTab with
  | Commits -> model.Commits
  | Mentions -> model.Mentions

let inline activeOrgCursor(model: Model) =
  match model.OrgTab with
  | Commits -> model.CommitsCursor
  | Mentions -> model.MentionsCursor

let inline activeOrgLoading(model: Model) =
  match model.OrgTab with
  | Commits -> model.CommitsLoading
  | Mentions -> model.MentionsLoading

let inline activeOrgError(model: Model) =
  match model.OrgTab with
  | Commits -> model.CommitsError
  | Mentions -> model.MentionsError

let view
  (props: Props<'env>)
  (model: IObservable<Model>)
  (dispatch: Dispatch<Msg>)
  : View =
  let now = model |> Observable.map _.Now |> Slices.share
  let pasteis = Observable.single props.Pasteis
  let polls = model |> Observable.map _.PollChoices |> Slices.share

  let actions =
    props.Session
    |> Option.map(fun session ->
      RowActions.create {
        Env = props.Env
        Session = session
        Now = now
        OfferBasicActions = true
        OnUpdated = CommitUpdated >> dispatch
        OnDeleted = CommitDeleted >> dispatch
        OnDialog = props.OnDialog
        Flyout = props.Flyout
      })

  let busy =
    actions
    |> Option.map _.Busy
    |> Option.defaultValue(Observable.single(None: string option))

  let inline slot(command: Commit -> unit) : ActionSlot voption =
    ValueSome { Command = command; Busy = busy }

  let rowProps(onEvent: Event -> unit) : RowProps = {
    OnEvent =
      fun event ->
        actions |> Option.iter(fun current -> current.Handle event)
        onEvent event
    OnOpenExternal = fun url -> dispatch(ExternalOpened url)
    ViewerId = props.ViewerId
    ViewerOrgs =
      props.Session
      |> Option.map(fun session -> viewerOrgs session.Session)
      |> Option.defaultValue []
    Pasteis = pasteis
    Now = now
    PollChoices = polls
    Dense = true
    Images = props.Images
    Flyout = actions |> Option.map _.Flyout |> Option.defaultValue props.Flyout
    Pin = ValueNone
    Star =
      match actions with
      | Some current -> current.Star
      | None -> ValueNone
    Stars = ValueNone
    Vote = slot(fun commit -> dispatch(PollVoteRequested commit))
    Pastel =
      match actions with
      | Some current -> current.Pastel
      | None -> ValueNone
    Menu =
      match actions with
      | Some current -> current.Menu
      | None -> ValueNone
    Translation =
      actions
      |> Option.map _.Translation
      |> Option.defaultValue(Observable.single(fun (_: Commit) -> ValueNone))
    Zone = props.Zone
  }

  let cardEvent =
    function
    | CommitCard.Opened commit -> dispatch(Opened commit)
    | CommitCard.ReplyToggled commit -> dispatch(ReplyRequested commit)
    | CommitCard.QuoteRequested commit -> dispatch(QuoteRequested commit)
    | CommitCard.PollChoiceChanged(commit, option, chosen) ->
      dispatch(PollChoiceChanged(commit, option, chosen))
    | _ -> ()

  let rowPropsOf = rowProps cardEvent

  let fullProps = { rowPropsOf with Dense = false }

  let stat(count: IObservable<int>, label: string) : Control =
    StackPanel()
      .Orientation(Orientation.Horizontal)
      .Spacing(4.0)
      .Children(
        TextBlock()
          .Classes(Theme.name Theme.StatNum)
          .Text(count |> Observable.map string),
        TextBlock().Classes(Theme.name Theme.Muted).Text(label)
      )

  let followError = PageChrome.errorPanel(model |> Observable.map _.FollowError)

  let profileError = PageChrome.errorPanel(model |> Observable.map _.Error)

  let buildUserCenter() : Control =
    let userKey(current: Model) =
      current.Details
      |> Option.map(fun details ->
        let user = details.Profile.User

        String.concat "|" [
          user.Id
          user.Handle
          user.Name
          user.AvatarUrl |> Option.defaultValue ""
          laneKey details.Profile.Lane
        ])
      |> Option.defaultValue ""

    let buildIdentity(current: Model) : Control =
      match current.Details with
      | Some details ->
        let user = details.Profile.User

        StackPanel()
          .Orientation(Orientation.Horizontal)
          .Spacing(12.0)
          .Children(
            Avatar.view {
              Name = user.Name
              Url = user.AvatarUrl
              Lane = details.Profile.Lane
              Size = 56.0
              Cache = props.Images
              Square = false
              Viewable = false
            },
            StackPanel()
              .Spacing(4.0)
              .VerticalAlignment(VerticalAlignment.Center)
              .Children(
                TextBlock().Classes(Theme.name Theme.Subtitle).Text(user.Name),
                ProfileCard.laneHandle(details.Profile.Lane, user.Handle)
              )
          )
        :> Control
      | None -> Panel() :> Control

    let identity =
      ContentControl()
        .Name("RepositoryIdentity")
        .Content(
          PageChrome.rebuildOn(model, userKey, buildIdentity) |> _.ToBinding()
        )

    let followButton =
      Button()
        .Name("RepositoryFollow")
        .Classes(Theme.name Theme.AccentButton)
        .VerticalAlignment(VerticalAlignment.Top)
        .IsVisible(
          model
          |> Observable.map(fun current ->
            current.Details
            |> Option.exists(fun details -> canFollow(props.ViewerId, details)))
        )
        .IsEnabled(
          model |> Observable.map(fun current -> not current.FollowBusy)
        )
        .Content(
          TextBlock()
            .Text(
              model
              |> Observable.map(fun current ->
                current.Details
                |> Option.map(fun details ->
                  if details.IsFollowing then "Following" else "Follow")
                |> Option.defaultValue "Follow")
            )
        )
        .OnClickHandler(fun _ _ -> dispatch FollowToggled)

    let top = Grid()
    top.ColumnDefinitions <- ColumnDefinitions("*,Auto")
    top.Children(identity.Column(0), followButton.Column(1)) |> ignore

    let bioText' =
      model
      |> Observable.map(fun current ->
        current.Details |> Option.map bioText |> Option.defaultValue "")
      |> Observable.distinctUntilChanged
      |> Slices.share

    let bio =
      TextBlock()
        .Classes(Theme.name Theme.Muted)
        .TextWrapping(TextWrapping.Wrap)
        .Text(bioText')
        .IsVisible(bioText' |> Observable.map(fun text -> text <> ""))

    let meta =
      TextBlock()
        .Classes(Theme.name Theme.Mono, Theme.name Theme.FgMuted)
        .FontSize(12.0)
        .Text(
          model
          |> Observable.map(fun current ->
            current.Details |> Option.map metaText |> Option.defaultValue "")
          |> Observable.distinctUntilChanged
        )

    let githubKey(current: Model) =
      current.Details
      |> Option.map(fun details -> details.Profile.GithubUrl)
      |> Option.defaultValue ""

    let buildGithub(current: Model) : Control =
      match current.Details with
      | Some details when
        not(String.IsNullOrWhiteSpace details.Profile.GithubUrl)
        ->
        Button()
          .Classes(Theme.name Theme.GhostButton)
          .Content("github ↗")
          .OnClickHandler(fun _ _ ->
            dispatch(ExternalOpened details.Profile.GithubUrl))
        :> Control
      | _ -> Panel() :> Control

    let github =
      ContentControl()
        .Content(
          PageChrome.rebuildOn(model, githubKey, buildGithub) |> _.ToBinding()
        )

    let metaLine =
      StackPanel()
        .Orientation(Orientation.Horizontal)
        .Spacing(10.0)
        .Children(meta, github)

    let countOf(select: Profile -> int option) : IObservable<int> =
      model
      |> Observable.map(fun current ->
        current.Details
        |> Option.bind(fun details -> select details.Profile)
        |> Option.defaultValue 0)

    let countButton
      (label: string, select: Profile -> int option, onOpen: unit -> unit)
      : Control =
      Button()
        .Classes(Theme.name Theme.GhostButton)
        .Content(stat(countOf select, label))
        .OnClickHandler(fun _ _ -> onOpen())

    let counts =
      StackPanel()
        .Orientation(Orientation.Horizontal)
        .Spacing(16.0)
        .Children(
          stat(countOf _.CommitsCount, "commits"),
          countButton(
            "followers",
            _.FollowersCount,
            fun () -> dispatch FollowersRequested
          ),
          countButton(
            "following",
            _.FollowingCount,
            fun () -> dispatch FollowingRequested
          )
        )

    let profileLoading =
      PageChrome.collapsingMessagePanel(
        model
        |> Observable.distinctUntilChangedKey(fun current ->
          current.Loading, current.Details.IsNone)
        |> Observable.map(fun current ->
          if current.Loading && current.Details.IsNone then
            "Reading the profile…"
          else
            "")
        |> Slices.share,
        Theme.Muted
      )

    let header =
      StackPanel()
        .Spacing(8.0)
        .Children(top, bio, metaLine, counts, followError)

    let readmeKey(current: Model) =
      current.Details
      |> Option.bind(fun details -> details.PinnedCommit)
      |> Option.map nodeKey
      |> Option.defaultValue ""

    let buildReadme(current: Model) : Control =
      match
        current.Details |> Option.bind(fun details -> details.PinnedCommit)
      with
      | Some node ->
        Border()
          .Classes(Theme.name Theme.Card, Theme.name Theme.Hairline)
          .Child(
            StackPanel()
              .Spacing(6.0)
              .Margin(Thickness(12.0))
              .Children(
                TextBlock()
                  .Classes(Theme.name Theme.Mono, Theme.name Theme.FgMuted)
                  .Text("README (pinned)"),
                CommitCard.feedRow fullProps node
              )
          )
        :> Control
      | None -> Panel() :> Control

    let readme =
      ContentControl()
        .Name("RepositoryReadme")
        .Content(
          PageChrome.rebuildOn(model, readmeKey, buildReadme) |> _.ToBinding()
        )
        .IsVisible(
          model
          |> Observable.map(fun current ->
            current.Details
            |> Option.exists(fun details -> details.PinnedCommit.IsSome))
        )

    let activityKey(current: Model) : string * string * obj =
      match current.Details |> Option.bind(fun details -> details.Activity) with
      | Some activity ->
        let lane =
          current.Details |> Option.bind(fun details -> details.Profile.Lane)

        activity.Scale, laneKey lane, activity.Buckets
      | None -> "", "", Unchecked.defaultof<obj>

    let buildActivity(current: Model) : Control =
      match
        current.Details
        |> Option.bind(fun details ->
          details.Activity
          |> Option.map(fun activity -> details.Profile.Lane, activity))
      with
      | Some(lane, activity) ->
        let maxCount =
          activity.Buckets
          |> List.fold (fun best bucket -> max best bucket.Count) 1

        let bars = Grid()

        bars.ColumnDefinitions <-
          ColumnDefinitions(
            String.Join(",", List.replicate (max 1 activity.Buckets.Length) "*")
          )

        activity.Buckets
        |> List.iteri(fun index bucket ->
          let height = 2.0 + 28.0 * float bucket.Count / float maxCount

          let bar =
            Border()
              .Name("ContributionBar")
              .Height(height)
              .VerticalAlignment(VerticalAlignment.Bottom)
              .Margin(Thickness(0.5, 0.0, 0.5, 0.0))

          if bucket.Count = 0 then
            bar.Opacity(0.35) |> ignore

          Theme.laneBack(bar, lane)
          ToolTip.SetTip(bar, $"{bucket.Count} on {bucket.Date}")
          bars.Children(bar.Column(index)) |> ignore)

        let scale =
          if String.IsNullOrWhiteSpace activity.Scale then
            "CONTRIBUTIONS"
          else
            $"CONTRIBUTIONS · {activity.Scale}"

        StackPanel()
          .Spacing(6.0)
          .Children(
            TextBlock().Classes(Theme.name Theme.Mono).Text(scale),
            bars.Height(32.0)
          )
        :> Control
      | None -> Panel() :> Control

    let activity =
      ContentControl()
        .Name("RepositoryActivity")
        .Content(
          PageChrome.rebuildOn(model, activityKey, buildActivity)
          |> _.ToBinding()
        )
        .IsVisible(
          model
          |> Observable.map(fun current ->
            current.Details
            |> Option.exists(fun details -> details.Activity.IsSome))
        )

    let statsText' =
      model
      |> Observable.map(fun current ->
        current.Details |> Option.map statsText |> Option.defaultValue "")
      |> Observable.distinctUntilChanged
      |> Slices.share

    let stats =
      TextBlock()
        .Classes(Theme.name Theme.Mono, Theme.name Theme.FgMuted)
        .FontSize(12.0)
        .Text(statsText')
        .IsVisible(statsText' |> Observable.map(fun text -> text <> ""))

    let hasMoreCommits =
      model |> Observable.map(fun current -> current.CommitsCursor.IsSome)

    let historyLabel =
      TextBlock()
        .Classes(Theme.name Theme.Mono)
        .Text(
          model
          |> Observable.distinctUntilChangedKey _.Handle
          |> Observable.map(fun current -> "HISTORY @" + current.Handle)
        )

    let loadingLine =
      PageChrome.collapsingMessagePanel(
        model
        |> Slices.gateByRefKey (fun current -> current.Commits) (fun current ->
          current.CommitsLoading)
        |> Observable.map(fun current ->
          if current.CommitsLoading && current.Commits.IsEmpty then
            "Reading commits…"
          else
            "")
        |> Slices.share,
        Theme.Muted
      )

    let emptyLine =
      PageChrome.collapsingMessagePanel(
        model
        |> Slices.gateByRefKey (fun current -> current.Commits) (fun current ->
          current.CommitsLoading)
        |> Observable.map(fun current ->
          if not current.CommitsLoading && current.Commits.IsEmpty then
            "No commits yet."
          else
            "")
        |> Slices.share,
        Theme.Muted
      )

    let commitsError =
      PageChrome.errorPanel(model |> Observable.map _.CommitsError)

    let commitsMore =
      PageChrome.loadMore(
        model
        |> Observable.map(fun current ->
          current.CommitsCursor.IsSome && not current.CommitsLoading),
        fun () -> dispatch MoreCommitsRequested
      )

    let commitsHeader =
      StackPanel()
        .Spacing(12.0)
        .Margin(Thickness(16.0))
        .Children(
          header,
          profileLoading,
          profileError,
          readme,
          activity,
          stats,
          historyLabel,
          loadingLine,
          emptyLine,
          commitsError
        )

    let commitsFeed =
      (Feed.view {
        Header = ValueSome commitsHeader
        Items = model |> Observable.map _.Commits |> Slices.gateByRef
        KeyOf = FeedParts.nodeKey
        Row =
          fun node ->
            if isNull(box node) then
              Panel() :> Control
            else
              CommitCard.feedRow rowPropsOf node
        Footer = ValueSome commitsMore
        HasMore = hasMoreCommits
        ScrollTo = ValueNone
        Ride = false
        Restore = ValueNone
        OnScroll = ValueNone
        OnRide = ValueNone
        OnNeedMore = ValueSome(fun () -> dispatch MoreCommitsRequested)
      })
        .Name("RepositoryCommits")

    Border().Name("RepositoryCenter").Child(commitsFeed)

  let buildOrgCenter() : Control =
    let orgIdentityKey(current: Model) =
      current.Organization
      |> Option.map(fun org ->
        String.concat "|" [
          org.Handle
          org.Name
          org.AvatarUrl |> Option.defaultValue ""
          laneKey org.Lane
        ])
      |> Option.defaultValue ""

    let buildOrgIdentity(current: Model) : Control =
      match current.Organization with
      | Some org ->
        let badge =
          Border()
            .Name("OrgBadge")
            .Classes(Theme.name Theme.Chip)
            .VerticalAlignment(VerticalAlignment.Center)
            .Child(
              TextBlock()
                .Classes(Theme.name Theme.Mono, Theme.name Theme.FgMuted)
                .FontSize(10.0)
                .Text("ORG")
            )

        StackPanel()
          .Orientation(Orientation.Horizontal)
          .Spacing(12.0)
          .Children(
            Avatar.view {
              Name = org.Name
              Url = org.AvatarUrl
              Lane = org.Lane
              Size = 56.0
              Cache = props.Images
              Square = true
              Viewable = false
            },
            StackPanel()
              .Spacing(4.0)
              .VerticalAlignment(VerticalAlignment.Center)
              .Children(
                TextBlock().Classes(Theme.name Theme.Subtitle).Text(org.Name),
                StackPanel()
                  .Orientation(Orientation.Horizontal)
                  .Spacing(8.0)
                  .Children(ProfileCard.laneHandle(org.Lane, org.Handle), badge)
              )
          )
        :> Control
      | None -> Panel() :> Control

    let identity =
      ContentControl()
        .Name("RepositoryIdentity")
        .Content(
          PageChrome.rebuildOn(model, orgIdentityKey, buildOrgIdentity)
          |> _.ToBinding()
        )

    let followButton =
      Button()
        .Name("RepositoryFollow")
        .Classes(Theme.name Theme.AccentButton)
        .VerticalAlignment(VerticalAlignment.Top)
        .IsVisible(
          model
          |> Observable.map(fun current -> current.Organization.IsSome)
          |> Observable.distinctUntilChanged
        )
        .IsEnabled(
          model
          |> Observable.map(fun current -> not current.FollowBusy)
          |> Observable.distinctUntilChanged
        )
        .Content(
          TextBlock()
            .Classes(Theme.name Theme.Mono)
            .FontSize(11.0)
            .Text(
              model
              |> Observable.map(fun current ->
                current.Organization
                |> Option.map(fun org ->
                  if org.IsFollowing then "FOLLOWING" else "FOLLOW")
                |> Option.defaultValue "FOLLOW")
              |> Observable.distinctUntilChanged
            )
        )
        .OnClickHandler(fun _ _ -> dispatch FollowToggled)

    let top = Grid()
    top.ColumnDefinitions <- ColumnDefinitions("*,Auto")
    top.Children(identity.Column(0), followButton.Column(1)) |> ignore

    let orgBioText =
      model
      |> Observable.map(fun current ->
        current.Organization |> Option.bind _.Bio |> Option.defaultValue "")
      |> Observable.distinctUntilChanged
      |> Slices.share

    let bio =
      TextBlock()
        .Classes(Theme.name Theme.Muted)
        .TextWrapping(TextWrapping.Wrap)
        .Text(orgBioText)
        .IsVisible(orgBioText |> Observable.map(fun text -> text <> ""))

    let meta =
      TextBlock()
        .Classes(Theme.name Theme.Mono, Theme.name Theme.FgMuted)
        .FontSize(12.0)
        .VerticalAlignment(VerticalAlignment.Center)
        .Text(
          model
          |> Observable.map(fun current ->
            current.Organization
            |> Option.map orgMetaText
            |> Option.defaultValue "")
          |> Observable.distinctUntilChanged
        )

    let orgLinksKey(current: Model) =
      current.Organization
      |> Option.map(fun org ->
        String.concat "|" [
          org.Website |> Option.defaultValue ""
          org.GithubUrl |> Option.defaultValue ""
        ])
      |> Option.defaultValue ""

    let buildOrgLinks(current: Model) : Control =
      match current.Organization with
      | Some org ->
        let links: Control array = [|
          match org.Website with
          | Some url when not(String.IsNullOrWhiteSpace url) ->
            Button()
              .Name("OrgWebsite")
              .Classes(Theme.name Theme.GhostButton)
              .Content(withoutScheme url + " ↗")
              .OnClickHandler(fun _ _ -> dispatch(ExternalOpened url))
          | _ -> ()
          match org.GithubUrl with
          | Some url when not(String.IsNullOrWhiteSpace url) ->
            Button()
              .Name("OrgGithub")
              .Classes(Theme.name Theme.GhostButton)
              .Content("github ↗")
              .OnClickHandler(fun _ _ -> dispatch(ExternalOpened url))
          | _ -> ()
        |]

        if links.Length = 0 then
          Panel() :> Control
        else
          WrapPanel().ItemSpacing(8.0).Children(links) :> Control
      | None -> Panel() :> Control

    let linksHost =
      ContentControl()
        .Content(
          PageChrome.rebuildOn(model, orgLinksKey, buildOrgLinks)
          |> _.ToBinding()
        )

    let metaLine = WrapPanel().ItemSpacing(10.0).Children(meta, linksHost)

    let followerCount =
      model
      |> Observable.map(fun current ->
        current.Organization
        |> Option.bind _.FollowersCount
        |> Option.defaultValue 0)
      |> Observable.distinctUntilChanged

    let adminsButton =
      Button()
        .Name("RepositoryAdmins")
        .Classes(Theme.name Theme.GhostButton)
        .IsVisible(
          model
          |> Observable.map(fun current ->
            current.Organization
            |> Option.exists(fun org -> not org.Admins.IsEmpty))
          |> Observable.distinctUntilChanged
        )
        .Content(
          TextBlock()
            .Classes(Theme.name Theme.Mono)
            .FontSize(11.0)
            .Text(
              model
              |> Observable.map(fun current ->
                current.Organization
                |> Option.map(fun org -> $"ADMINS ({org.Admins.Length})")
                |> Option.defaultValue "ADMINS (0)")
              |> Observable.distinctUntilChanged
            )
        )
        .OnClickHandler(fun _ _ -> dispatch AdminsRequested)

    let counts =
      StackPanel()
        .Orientation(Orientation.Horizontal)
        .Spacing(16.0)
        .VerticalAlignment(VerticalAlignment.Center)
        .Children(stat(followerCount, "followers"), adminsButton)

    let profileLoading =
      PageChrome.collapsingMessagePanel(
        model
        |> Observable.distinctUntilChangedKey(fun current ->
          current.Loading, current.Organization.IsNone)
        |> Observable.map(fun current ->
          if current.Loading && current.Organization.IsNone then
            "Reading the organization…"
          else
            "")
        |> Slices.share,
        Theme.Muted
      )

    let tabButton(name: string, label: string, feed: OrgFeed) : Control =
      let button =
        Button()
          .Name(name)
          .Classes(Theme.name Theme.FilterPill)
          .Content(
            TextBlock()
              .Classes(Theme.name Theme.Mono)
              .FontSize(11.0)
              .Text(label)
          )
          .OnClickHandler(fun _ _ -> dispatch(OrgFeedSelected feed))

      Theme.bindClass(
        button,
        Theme.FilterPillActive,
        model
        |> Observable.map(fun current -> current.OrgTab = feed)
        |> Observable.distinctUntilChanged
      )
      |> ignore

      button

    let tabs =
      StackPanel()
        .Orientation(Orientation.Horizontal)
        .Spacing(8.0)
        .Children(
          tabButton("OrgTabCommits", "COMMITS", Commits),
          tabButton("OrgTabMentions", "MENTIONS", Mentions)
        )

    let loadingLine =
      PageChrome.collapsingMessagePanel(
        model
        |> Observable.distinctUntilChangedKey(fun current ->
          current.OrgTab,
          activeOrgLoading current,
          (activeOrgItems current).IsEmpty)
        |> Observable.map(fun current ->
          if activeOrgLoading current && (activeOrgItems current).IsEmpty then
            match current.OrgTab with
            | Commits -> "Reading commits…"
            | Mentions -> "Reading mentions…"
          else
            "")
        |> Slices.share,
        Theme.Muted
      )

    let emptyLine =
      PageChrome.collapsingMessagePanel(
        model
        |> Observable.distinctUntilChangedKey(fun current ->
          current.OrgTab,
          activeOrgLoading current,
          (activeOrgItems current).IsEmpty,
          (activeOrgError current).IsNone)
        |> Observable.map(fun current ->
          if
            not(activeOrgLoading current)
            && (activeOrgError current).IsNone
            && (activeOrgItems current).IsEmpty
          then
            match current.OrgTab with
            | Commits -> "No commits yet."
            | Mentions -> "No mentions yet."
          else
            "")
        |> Slices.share,
        Theme.Muted
      )

    let feedError =
      PageChrome.errorPanel(model |> Observable.map activeOrgError)

    let loadMore =
      Button()
        .Name("OrgLoadMore")
        .Classes(Theme.name Theme.GhostButton)
        .HorizontalAlignment(HorizontalAlignment.Center)
        .Margin(0.0, 8.0, 0.0, 16.0)
        .Content(
          TextBlock()
            .Classes(Theme.name Theme.Mono)
            .FontSize(11.0)
            .Text("LOAD MORE")
        )
        .IsVisible(
          model
          |> Observable.map(fun current ->
            (activeOrgCursor current).IsSome && not(activeOrgLoading current))
          |> Observable.distinctUntilChanged
        )
        .OnClickHandler(fun _ _ -> dispatch MoreRequested)

    let header =
      StackPanel()
        .Spacing(8.0)
        .Children(top, bio, metaLine, counts, followError)

    let orgHeader =
      StackPanel()
        .Spacing(12.0)
        .Margin(Thickness(16.0))
        .Children(
          header,
          profileLoading,
          profileError,
          tabs,
          loadingLine,
          emptyLine,
          feedError
        )

    let orgFeed =
      (Feed.view {
        Header = ValueSome orgHeader
        Items = model |> Observable.map activeOrgItems |> Slices.gateByRef
        KeyOf = FeedParts.nodeKey
        Row =
          fun node ->
            if isNull(box node) then
              Panel() :> Control
            else
              CommitCard.feedRow rowPropsOf node
        Footer = ValueSome loadMore
        HasMore =
          model
          |> Observable.map(fun current -> (activeOrgCursor current).IsSome)
          |> Observable.distinctUntilChanged
        ScrollTo = ValueNone
        Ride = false
        Restore = ValueNone
        OnScroll = ValueNone
        OnRide = ValueNone
        OnNeedMore = ValueSome(fun () -> dispatch MoreRequested)
      })
        .Name("RepositoryCommits")

    Border().Name("RepositoryCenter").Child(orgFeed)

  let center =
    match props.Kind with
    | UserRepo -> buildUserCenter()
    | OrgRepo -> buildOrgCenter()

  let peopleVisible =
    model
    |> Observable.map(fun current -> current.People.IsSome)
    |> Observable.distinctUntilChanged

  let peopleRow(user: User) : Control =
    if isNull(box user) then
      Panel() :> Control
    else
      let bio =
        TextBlock()
          .Classes(Theme.name Theme.Muted)
          .FontSize(12.0)
          .Text(user.Bio |> Option.defaultValue "")
          .TextTrimming(TextTrimming.CharacterEllipsis)
          .IsVisible(
            user.Bio
            |> Option.map(fun text -> text <> "")
            |> Option.defaultValue false
          )

      let content =
        StackPanel()
          .Orientation(Orientation.Horizontal)
          .Spacing(10.0)
          .Children(
            Avatar.view {
              Name = user.Name
              Url = user.AvatarUrl
              Lane = user.Lane
              Size = 32.0
              Cache = props.Images
              Square = false
              Viewable = false
            },
            StackPanel()
              .Spacing(2.0)
              .VerticalAlignment(VerticalAlignment.Center)
              .Children(
                TextBlock().Classes(Theme.name Theme.Subtitle).Text(user.Name),
                ProfileCard.laneHandle(user.Lane, user.Handle),
                bio
              )
          )

      Button()
        .Classes(Theme.name Theme.CommitRow)
        .HorizontalAlignment(HorizontalAlignment.Stretch)
        .HorizontalContentAlignment(HorizontalAlignment.Left)
        .Padding(Thickness(8.0))
        .Content(content)
        .OnClickHandler(fun _ _ -> dispatch(OpenRepository user.Handle))
      :> Control

  let peopleTitleLine =
    TextBlock()
      .Classes(Theme.name Theme.Mono)
      .Text(
        model
        |> Observable.distinctUntilChangedKey(fun current ->
          current.People |> Option.map _.Kind)
        |> Observable.map(fun current ->
          current.People
          |> Option.map(fun people -> peopleTitle(current.Handle, people))
          |> Option.defaultValue "PEOPLE")
      )

  let peopleClose =
    Button()
      .Name("RepositoryPeopleClose")
      .Classes(Theme.name Theme.GhostButton)
      .Padding(8.0, 2.0)
      .Content(TextBlock().Classes(Theme.name Theme.Mono).Text("×"))
      .OnClickHandler(fun _ _ -> dispatch PeopleClosed)

  ToolTip.SetTip(peopleClose, "Close")

  let peopleHead = DockPanel().LastChildFill(true)

  peopleHead.Children(peopleClose.DockRight(), peopleTitleLine) |> ignore

  let peopleLoadingLine =
    PageChrome.collapsingMessagePanel(
      model
      |> Slices.gateByRefKey
        (fun current ->
          current.People
          |> function
            | Some value -> value
            | None -> null)
        (fun _ -> ())
      |> Observable.map(fun current ->
        match current.People with
        | Some people when people.Loading && people.Items.IsEmpty ->
          match people.Kind with
          | Followers -> "Reading followers…"
          | Following -> "Reading following…"
          | Admins -> ""
        | _ -> "")
      |> Slices.share,
      Theme.Muted
    )

  let peopleEmptyLine =
    PageChrome.collapsingMessagePanel(
      model
      |> Slices.gateByRefKey
        (fun current ->
          current.People
          |> function
            | Some value -> value
            | None -> null)
        (fun _ -> ())
      |> Observable.map(fun current ->
        match current.People with
        | Some people when not people.Loading && people.Items.IsEmpty ->
          match people.Kind with
          | Followers -> "No followers yet."
          | Following -> "Not following anyone yet."
          | Admins -> "No admins."
        | _ -> "")
      |> Slices.share,
      Theme.Muted
    )

  let peopleError =
    PageChrome.errorPanel(
      model
      |> Observable.map(fun current ->
        current.People |> Option.bind(fun people -> people.Error))
    )

  let peopleMore =
    PageChrome.loadMore(
      model
      |> Observable.map(fun current ->
        match current.People with
        | Some people -> people.Cursor.IsSome && not people.Loading
        | None -> false),
      fun () -> dispatch MorePeopleRequested
    )

  let peopleHeader =
    StackPanel()
      .Spacing(8.0)
      .Margin(Thickness(12.0))
      .Children(peopleHead, peopleLoadingLine, peopleEmptyLine, peopleError)

  let peopleFeed =
    (Feed.view {
      Header = ValueSome peopleHeader
      Items =
        model
        |> Observable.map _.People
        |> Slices.gateByRef
        |> Observable.map(function
          | Some people -> people.Items
          | None -> [])
      KeyOf = fun user -> user.Id
      Row = peopleRow
      Footer = ValueSome peopleMore
      HasMore =
        model
        |> Observable.map(fun current ->
          match current.People with
          | Some people -> people.Cursor.IsSome
          | None -> false)
      ScrollTo = ValueNone
      Ride = false
      Restore = ValueNone
      OnScroll = ValueNone
      OnRide = ValueNone
      OnNeedMore = ValueSome(fun () -> dispatch MorePeopleRequested)
    })
      .Name("RepositoryPeopleRows")

  let lists =
    Border()
      .Name("RepositoryPeople")
      .Classes(Theme.name Theme.CardBack)
      .IsVisible(peopleVisible)
      .Child(peopleFeed)

  { Center = center; Lists = lists }

let program(props: Props<'env>) =
  Program.mkProgram
    (fun () -> init props)
    (fun msg model -> update(props, msg, model))
    (view props)
  |> Program.withSubscription(subscribe props)
