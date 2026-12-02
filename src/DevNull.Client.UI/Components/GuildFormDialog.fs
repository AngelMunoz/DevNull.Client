module DevNull.Client.Components.GuildFormDialog

open System
open Avalonia
open Avalonia.Controls
open Avalonia.Controls.Primitives
open Avalonia.Layout
open Avalonia.Media
open NXUI.Extensions
open FSharp.Control.Reactive
open MVUish.Avalonia
open DevNull.Client
open DevNull.Client.AttachmentSources
open DevNull.Client.Components.AsyncImage
open DevNull.Client.Components.EmojiPicker
open DevNull.Client.Components.ImageChip
open DevNull.Client.Core.Api
open DevNull.Client.Core.ApiTypes
open DevNull.Client.Core.Capabilities
open DevNull.Client.Core.Commit
open DevNull.Client.Core.GuildForm
open DevNull.Client.Core.Http
open DevNull.Client.Core.Types
open DevNull.Client.Env
open DevNull.Client.Errors
open DevNull.Client.Icons
open DevNull.Client.ImageCache
open DevNull.Client.Stores
open DevNull.Client.Theme

module Guilds = DevNull.Client.Core.Api.Guilds

type FormMode =
  | Create
  | Claim of handle: string
  | Edit of Guild

type Props<'env
  when 'env :> IProvideClock
  and 'env :> IProvideNonceSource
  and 'env :> IProvideSigner
  and 'env :> IProvideHttp
  and 'env :> IProvideDispatcher
  and 'env :> IProvideImageCache
  and 'env :> IProvideAttachmentSources> = {
  Env: 'env
  Session: SignedInSession
  Mode: FormMode
  OnSaved: Guild -> unit
  OnPending: string -> unit
  Close: unit -> unit
}

module State =

  // The armed cell the picker walks, the way the composer's own
  // picker rides.
  [<Struct>]
  type EmojiState = {
    Open: bool
    Query: string
    Active: int
    Selection: int * int
  }

  type ParsedForm =
    | CreateForm of NewGuild
    | EditForm of handle: string * form: EditGuild

  type Model = {
    Name: string
    Description: string
    Emoji: string
    Icon: ImageAttachment option
    RemoveIcon: bool
    Emojis: EmojiState
    Busy: bool
    Failure: string voption
  }

  type Msg =
    | NameChanged of name: string
    | DescriptionChanged of text: string
    | EmojiToggled
    | EmojiQueryChanged of query: string
    | EmojiActiveChanged of active: int
    | EmojiSelectionChanged of start: int * finish: int
    | EmojiClosed
    | EmojiPicked of emoji: string
    | IconRequested
    | IconStaged of staged: ImageAttachment list
    | IconRemoved
    | RemoveIconSet of remove: bool
    | SubmitRequested
    | SendDone of outcome: Result<GuildOutcome, AppError>
    | CloseRequested

  let resting = {
    Name = ""
    Description = ""
    Emoji = ""
    Icon = None
    RemoveIcon = false
    Emojis = {
      Open = false
      Query = ""
      Active = 0
      Selection = (0, 0)
    }
    Busy = false
    Failure = ValueNone
  }

  let initial(props: Props<'env>) : Model =
    match props.Mode with
    | Edit guild -> {
        resting with
            Name = guild.Name
            Description = guild.Description |> Option.defaultValue ""
            Emoji = guild.Emoji
      }
    | Create
    | Claim _ -> resting

  let offlineMessage =
    "Could not send the form. Check your connection and try again."

  // The server's own words for a refusal, so a 422 reads as the site
  // wrote it.
  let failureLine(error: AppError) =
    match error with
    | Refused(_, _, message) -> message.Trim()
    | TransportFailed _ -> offlineMessage
    | other -> describe other

  // The form's own words for a refusal the client caught first. On the
  // edit form the name may only derive to the guild it edits, so a
  // malformed hashtag reads as the same mismatch the server would
  // answer.
  let refusalLine(mode: FormMode, error: AppError) =
    let mismatch =
      match mode with
      | Edit _ -> "Guild display name doesn't match hashtag"
      | Create
      | Claim _ -> "Use a name whose hashtag starts with a letter."

    match error with
    | GuildNameEmpty -> "The display name cannot be empty."
    | GuildNameTooLong _ -> "The name must not be greater than 60 characters."
    | GuildDescriptionEmpty -> "The description cannot be empty."
    | GuildDescriptionTooLong _ ->
      "The description must not be greater than 500 characters."
    | GuildHandleInvalid _ -> mismatch
    | GuildNameHandleMismatch _ -> "Guild display name doesn't match hashtag"
    | GuildEmojiUnknown _ -> "Pick an emoji from the catalog."
    | GuildIconTooLarge _ -> "The icon is larger than 2 MB."
    | GuildIconDimensionsTooLarge(_, width, height) ->
      $"The icon must be at most {GuildIcons.MaxPixels}×{GuildIcons.MaxPixels} pixels (got {width}×{height})."
    | GuildIconUnsupported _ -> "The icon must be a JPEG, PNG, or WebP image."
    | TooManyGuildIcons _ -> "A guild takes at most 1 icon."
    | other -> describe other

  let formOf(mode: FormMode, model: Model) : Result<ParsedForm, AppError> =
    let icon = model.Icon |> Option.map List.singleton |> Option.defaultValue []

    match mode with
    | Edit guild ->
      parseEditGuild<AppError> {
        Name = model.Name
        Description = model.Description
        Emoji = model.Emoji
        Icon = icon
        RemoveIcon = model.RemoveIcon
        Handle = guild.Handle
      }
      |> Result.map(fun edited -> EditForm(guild.Handle, edited))
    | Create ->
      parseNewGuild<AppError> {
        Name = model.Name
        Description = model.Description
        Emoji = model.Emoji
        Icon = icon
        Claimed = None
      }
      |> Result.map CreateForm
    | Claim handle ->
      parseNewGuild<AppError> {
        Name = model.Name
        Description = model.Description
        Emoji = model.Emoji
        Icon = icon
        Claimed = Some handle
      }
      |> Result.map CreateForm

  // The submit stays armed while every required field holds something;
  // the finer refusals surface on the send.
  let submittable(model: Model) : bool =
    not(
      String.IsNullOrWhiteSpace model.Name
      || String.IsNullOrWhiteSpace model.Description
      || model.Emoji = ""
    )
    && not model.Busy

  let update (props: Props<'env>) (msg: Msg) (model: Model) : Model * Cmd<Msg> =
    match msg with
    | NameChanged name -> { model with Name = name }, Cmd.none
    | DescriptionChanged text -> { model with Description = text }, Cmd.none
    | EmojiToggled when model.Emojis.Open ->
      {
        model with
            Emojis = { model.Emojis with Open = false }
      },
      Cmd.none
    | EmojiToggled ->
      {
        model with
            Emojis = {
              Open = true
              Query = ""
              Active = 0
              Selection = (0, 0)
            }
      },
      Cmd.none
    | EmojiQueryChanged query ->
      {
        model with
            Emojis = {
              model.Emojis with
                  Query = query
                  Active = 0
            }
      },
      Cmd.none
    | EmojiActiveChanged active ->
      {
        model with
            Emojis = { model.Emojis with Active = active }
      },
      Cmd.none
    | EmojiSelectionChanged(start, finish) ->
      {
        model with
            Emojis = {
              model.Emojis with
                  Selection = (start, finish)
            }
      },
      Cmd.none
    | EmojiClosed ->
      {
        model with
            Emojis = { model.Emojis with Open = false }
      },
      Cmd.none
    | EmojiPicked emoji ->
      {
        model with
            Emoji = emoji
            Emojis = { model.Emojis with Open = false }
            Failure = ValueNone
      },
      Cmd.none
    | IconRequested ->
      model, Cmd.OfAsync.perform props.Env.Attachments.PickFiles () IconStaged
    | IconStaged staged ->
      match staged with
      | [] -> model, Cmd.none
      | [ image ] ->
        match GuildIcons.parse<AppError> [ image ] with
        | Ok _ ->
          {
            model with
                Icon = Some image
                RemoveIcon = false
                Failure = ValueNone
          },
          Cmd.none
        | Error error ->
          {
            model with
                Failure = ValueSome(refusalLine(props.Mode, error))
          },
          Cmd.none
      | many ->
        {
          model with
              Failure =
                ValueSome(
                  refusalLine(props.Mode, TooManyGuildIcons(List.length many))
                )
        },
        Cmd.none
    | IconRemoved -> { model with Icon = None }, Cmd.none
    | RemoveIconSet remove -> { model with RemoveIcon = remove }, Cmd.none
    | CloseRequested when model.Busy -> model, Cmd.none
    | CloseRequested -> model, Cmd.ofAction props.Close
    | SubmitRequested when not(submittable model) -> model, Cmd.none
    | SubmitRequested ->
      match formOf(props.Mode, model) with
      | Error error ->
        {
          model with
              Failure = ValueSome(refusalLine(props.Mode, error))
        },
        Cmd.none
      | Ok(EditForm(handle, edited)) ->
        {
          model with
              Busy = true
              Failure = ValueNone
        },
        Cmd.OfAsync.perform
          Guilds.update
          (props.Env,
           {
             KeyFile = props.Session.KeyFile
             Handle = handle
             Guild = edited
           })
          SendDone
      | Ok(CreateForm created) ->
        {
          model with
              Busy = true
              Failure = ValueNone
        },
        Cmd.OfAsync.perform
          Guilds.create
          (props.Env,
           {
             KeyFile = props.Session.KeyFile
             Guild = created
           })
          SendDone
    | SendDone(Ok(Published guild)) ->
      { model with Busy = false },
      Cmd.batch [
        Cmd.ofAction props.Close
        Cmd.ofAction(fun () -> props.OnSaved guild)
      ]
    | SendDone(Ok(PendingReview message)) ->
      { model with Busy = false },
      Cmd.batch [
        Cmd.ofAction props.Close
        Cmd.ofAction(fun () -> props.OnPending message)
      ]
    | SendDone(Error error) ->
      {
        model with
            Busy = false
            Failure = ValueSome(failureLine error)
      },
      Cmd.none

module Parts =

  let inline title(mode: FormMode) : string =
    match mode with
    | Edit _ -> "Edit guild"
    | Create
    | Claim _ -> "Create a guild"

  let inline submitWord(mode: FormMode) : string =
    match mode with
    | Edit _ -> "Save changes"
    | Create
    | Claim _ -> "Create guild"

  let inline hashtagText(mode: FormMode, name: string) : string =
    let derived = GuildNames.hashtagOf(name.Trim())

    match mode, derived with
    | Claim handle, "" -> $"Claiming #{handle} — enter a matching display name"
    | _, "" -> "Your hashtag appears here"
    | _, hashtag -> "#" + hashtag

  let nameBox
    (model: IObservable<State.Model>, dispatch: Dispatch<State.Msg>)
    : Control =
    TextBox()
      .Name("GuildFormName")
      .MaxLength(GuildNames.maxLength)
      .Text(model |> Observable.map _.Name)
      .IsEnabled(model |> Observable.map(fun current -> not current.Busy))
      .OnTextChangedHandler(fun box _ ->
        box.Text
        |> Option.ofObj
        |> Option.defaultValue ""
        |> State.NameChanged
        |> dispatch)

  // The hashtag the name derives, the site's own preview line: mono,
  // live, and quiet until there is something to show.
  let hashtagPreview
    (mode: FormMode, model: IObservable<State.Model>)
    : Control =
    TextBlock()
      .Name("GuildFormHashtag")
      .Classes(Theme.name Theme.Mono, Theme.name Theme.FgAccent)
      .FontSize(13.0)
      .Text(
        model
        |> Observable.map(fun current -> hashtagText(mode, current.Name))
        |> Observable.distinctUntilChanged
      )

  let descriptionField
    (model: IObservable<State.Model>, dispatch: Dispatch<State.Msg>)
    : Control =
    let box =
      TextBox()
        .Name("GuildFormDescription")
        .MaxLength(GuildDescriptions.maxLength)
        .AcceptsReturn(true)
        .TextWrapping(TextWrapping.Wrap)
        .VerticalContentAlignment(VerticalAlignment.Top)
        .MinHeight(64.0)
        .Text(model |> Observable.map _.Description)
        .IsEnabled(model |> Observable.map(fun current -> not current.Busy))
        .OnTextChangedHandler(fun box _ ->
          box.Text
          |> Option.ofObj
          |> Option.defaultValue ""
          |> State.DescriptionChanged
          |> dispatch)

    let counter =
      TextBlock()
        .Name("GuildFormDescriptionCounter")
        .Classes(Theme.name Theme.Mono, Theme.name Theme.FgMuted)
        .FontSize(11.0)
        .HorizontalAlignment(HorizontalAlignment.Right)
        .Text(
          model
          |> Observable.map(fun current ->
            $"{CommitBodies.codePointCount current.Description} / {GuildDescriptions.maxLength}")
          |> Observable.distinctUntilChanged
        )

    StackPanel().Spacing(4.0).Children(box, counter)

  let emojiButton
    (model: IObservable<State.Model>, dispatch: Dispatch<State.Msg>)
    : Control =
    let label =
      model
      |> Observable.map(fun current ->
        if current.Emoji = "" then "Add emoji" else current.Emoji)
      |> Observable.distinctUntilChanged

    Button()
      .Name("GuildFormEmoji")
      .Classes(Theme.name Theme.GhostButton)
      .Padding(8.0, 4.0)
      .FontFamily(Theme.Fonts.emoji)
      .Content(TextBlock().FontFamily(Theme.Fonts.sans).Text(label))
      .IsEnabled(model |> Observable.map(fun current -> not current.Busy))
      .OnClickHandler(fun _ _ -> dispatch State.EmojiToggled)

  let chooseButton
    (model: IObservable<State.Model>, dispatch: Dispatch<State.Msg>)
    : Control =
    Button()
      .Name("GuildFormIcon")
      .Classes(Theme.name Theme.GhostButton)
      .Padding(8.0, 4.0)
      .Content(
        StackPanel()
          .Orientation(Orientation.Horizontal)
          .Spacing(4.0)
          .Children(
            Icons.iconAt(Glyph.Image, 14.0),
            TextBlock().Text("Choose image")
          )
      )
      .IsEnabled(model |> Observable.map(fun current -> not current.Busy))
      .OnClickHandler(fun _ _ -> dispatch State.IconRequested)

  let removeToggle
    (model: IObservable<State.Model>, dispatch: Dispatch<State.Msg>)
    : Control =
    CheckBox()
      .Name("GuildFormRemoveIcon")
      .Content("Remove icon")
      .IsChecked(
        model |> Observable.map(fun current -> Nullable current.RemoveIcon)
      )
      .IsEnabled(model |> Observable.map(fun current -> not current.Busy))
      .OnIsCheckedChangedHandler(fun box _ ->
        box.IsChecked
        |> Option.ofNullable
        |> Option.iter(State.RemoveIconSet >> dispatch))

  let failureLine(model: IObservable<State.Model>) : Control =
    TextBlock()
      .Name("GuildFormFailure")
      .Classes(Theme.name Theme.FgDanger)
      .TextWrapping(TextWrapping.Wrap)
      .Text(
        model
        |> Observable.map(fun current ->
          current.Failure |> ValueOption.defaultValue "")
      )
      .IsVisible(model |> Observable.map _.Failure.IsSome)

  let footer
    (
      mode: FormMode,
      model: IObservable<State.Model>,
      dispatch: Dispatch<State.Msg>
    ) : Control =
    StackPanel()
      .Orientation(Orientation.Horizontal)
      .Spacing(8.0)
      .HorizontalAlignment(HorizontalAlignment.Right)
      .Children(
        Button()
          .Name("GuildFormCancel")
          .Classes(Theme.name Theme.GhostButton)
          .Content("Cancel")
          .IsEnabled(model |> Observable.map(fun current -> not current.Busy))
          .OnClickHandler(fun _ _ -> dispatch State.CloseRequested),
        Button()
          .Name("GuildFormSubmit")
          .Classes(Theme.name Theme.AccentButton)
          .Content(TextBlock().Text(submitWord mode))
          .IsEnabled(
            model
            |> Observable.map State.submittable
            |> Observable.distinctUntilChanged
          )
          .OnClickHandler(fun _ _ -> dispatch State.SubmitRequested)
      )

module View =

  // The pieces one dialog body holds: the scrolling form, the emoji
  // slot's hidden box, and the picker popup beside them.
  [<Struct>]
  type Form = {
    Scroller: Control
    EmojiBox: TextBox
    Picker: Control
  }

  // The icon facts one dialog reads: the standing icon's URL on the
  // edit form, and the cache the preview decodes through.
  [<Struct>]
  type IconFacts = {
    Standing: string option
    Cache: ImageCacheService
  }

  // The icon on show: the staged upload first, then the standing one,
  // gone once the removal toggle holds. The slot rebuilds only when
  // the staged file or the toggle moves, never on a keystroke.
  let iconSlot
    (
      facts: IconFacts,
      model: IObservable<State.Model>,
      dispatch: Dispatch<State.Msg>
    ) : Control =
    let preview(icon, removing) : Control =
      match icon with
      | Some image ->
        ImageChip.view {
          Image = image
          Index = 0
          OnRemove = fun () -> dispatch State.IconRemoved
          MarkHandled = false
          Description = ValueNone
        }
      | None when removing || facts.Standing.IsNone -> Panel()
      | None ->
        match facts.Standing with
        | Some url ->
          Border()
            .Name("GuildFormIconPreview")
            .Width(40.0)
            .Height(40.0)
            .CornerRadius(CornerRadius 8.0)
            .ClipToBounds(true)
            .Child(
              AsyncImage.view {
                Cache = facts.Cache
                Url = url
                DecodeWidth = 80
                DecodeHeight = ValueNone
                Stretch = Stretch.UniformToFill
                ToolTip = ValueNone
              }
            )
        | None -> Panel()

    let slot =
      model
      |> Observable.map(fun current -> (current.Icon, current.RemoveIcon))
      |> Observable.distinctUntilChanged
      |> Observable.map preview

    ContentControl()
      .Name("GuildFormIconSlot")
      .IsVisible(
        model
        |> Observable.map(fun current ->
          current.Icon.IsSome
          || (facts.Standing.IsSome && not current.RemoveIcon))
        |> Observable.distinctUntilChanged
      )
      .Content(slot |> _.ToBinding())

  let form
    (
      props: Props<'env>,
      model: IObservable<State.Model>,
      dispatch: Dispatch<State.Msg>
    ) : Form =
    let mode = props.Mode

    let standing =
      match mode with
      | Edit guild -> guild.IconUrl
      | Create
      | Claim _ -> None

    // The emoji slot: a zero-size box the picker inserts into, so the
    // picker's own machinery rides unchanged and the pick lands in the
    // model alone.
    let emojiBox =
      TextBox()
        .Name("GuildFormEmojiBox")
        .Width(0.0)
        .Height(0.0)
        .Opacity(0.0)
        .IsHitTestVisible(false)
        .Focusable(false)

    let trigger = Parts.emojiButton(model, dispatch)

    let picker =
      EmojiPicker.view {
        Open = model |> Observable.map _.Emojis.Open
        Query = model |> Observable.map _.Emojis.Query
        Active = model |> Observable.map _.Emojis.Active
        Selection = model |> Observable.map _.Emojis.Selection
        Body = emojiBox
        Trigger = trigger
        Events =
          fun event ->
            match event with
            | QueryChanged query -> dispatch(State.EmojiQueryChanged query)
            | ActiveChanged active -> dispatch(State.EmojiActiveChanged active)
            | Closed -> dispatch State.EmojiClosed
            | Picked emoji -> dispatch(State.EmojiPicked emoji)
      }

    let removeControl: Control =
      match mode with
      | Edit guild when guild.IconUrl.IsSome ->
        Parts.removeToggle(model, dispatch)
      | _ -> Panel()

    let iconRow =
      StackPanel()
        .Orientation(Orientation.Horizontal)
        .Spacing(8.0)
        .Children(Parts.chooseButton(model, dispatch), trigger, removeControl)

    let body =
      StackPanel()
        .Spacing(4.0)
        .Children(
          TextBlock().Classes(Theme.name Theme.Title).Text(Parts.title mode),
          TextBlock()
            .Classes(Theme.name Theme.Subtitle)
            .Text("Guild display name"),
          Parts.nameBox(model, dispatch),
          Parts.hashtagPreview(mode, model),
          TextBlock()
            .Classes(Theme.name Theme.Muted)
            .TextWrapping(TextWrapping.Wrap)
            .Text(
              "Spaces and decoration are okay. Matching hashtags link to this guild."
            ),
          TextBlock().Classes(Theme.name Theme.Subtitle).Text("Description"),
          Parts.descriptionField(model, dispatch),
          TextBlock().Classes(Theme.name Theme.Subtitle).Text("Icon"),
          iconSlot(
            {
              Standing = standing
              Cache = props.Env.ImageCache
            },
            model,
            dispatch
          ),
          iconRow,
          TextBlock()
            .Classes(Theme.name Theme.Muted)
            .TextWrapping(TextWrapping.Wrap)
            .Text("Choose an emoji or upload an image."),
          TextBlock()
            .Classes(Theme.name Theme.Muted)
            .TextWrapping(TextWrapping.Wrap)
            .Text(
              "JPEG, PNG or WebP, up to 2 MB. An upload replaces the emoji."
            )
        )

    let scroller =
      ScrollViewer()
        .Name("GuildFormScroller")
        .ClipToBounds(true)
        .HorizontalScrollBarVisibility(ScrollBarVisibility.Disabled)
        .Content(body)

    {
      Scroller = scroller
      EmojiBox = emojiBox
      Picker = picker
    }

let view
  (props: Props<'env>)
  (model: IObservable<State.Model>)
  (dispatch: Dispatch<State.Msg>)
  : Control =
  let form = View.form(props, model, dispatch)

  let failure = Parts.failureLine(model).Margin(0.0, 8.0, 0.0, 0.0)

  let footer =
    Border()
      .Classes(Theme.name Theme.Hairline)
      .BorderThickness(Thickness(0.0, 1.0, 0.0, 0.0))
      .Margin(0.0, 10.0, 0.0, 0.0)
      .Padding(0.0, 10.0, 0.0, 0.0)
      .Child(Parts.footer(props.Mode, model, dispatch))

  let card = Grid()

  card.RowDefinitions <- RowDefinitions("*,Auto,Auto")

  Border()
    .Name("GuildFormDialogCard")
    .Classes(Theme.name Theme.Card)
    .MaxWidth(520.0)
    .MaxHeight(560.0)
    .Width(460.0)
    .Child(
      card.Children(
        form.Scroller.Row(0),
        failure.Row(1),
        footer.Row(2),
        form.EmojiBox,
        form.Picker
      )
    )

type Page<'env
  when 'env :> IProvideClock
  and 'env :> IProvideNonceSource
  and 'env :> IProvideSigner
  and 'env :> IProvideHttp
  and 'env :> IProvideDispatcher
  and 'env :> IProvideImageCache
  and 'env :> IProvideAttachmentSources>(props: Props<'env>) as this =
  inherit UserControl()

  do
    this.Name <- "GuildFormDialog"

    let program =
      Program.mkProgram
        (fun () -> State.initial props, Cmd.none)
        (State.update props)
        (view props)

    Programs.runComponentOnAttach(
      this,
      props.Env.Dispatcher,
      program,
      fun root -> this.Content <- root
    )
    |> ignore
