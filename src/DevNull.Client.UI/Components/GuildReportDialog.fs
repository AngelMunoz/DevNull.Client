module DevNull.Client.Components.GuildReportDialog

open System
open Avalonia.Controls
open Avalonia.Layout
open Avalonia.Media
open NXUI.Extensions
open FSharp.Control.Reactive
open MVUish.Avalonia
open DevNull.Client
open DevNull.Client.Core.Api
open DevNull.Client.Core.Capabilities
open DevNull.Client.Core.Http
open DevNull.Client.Core.Types
open DevNull.Client.Env
open DevNull.Client.Errors
open DevNull.Client.Stores
open DevNull.Client.Theme

type Props<'env
  when 'env :> IProvideClock
  and 'env :> IProvideNonceSource
  and 'env :> IProvideSigner
  and 'env :> IProvideHttp
  and 'env :> IProvideDispatcher> = {
  Env: 'env
  Session: SignedInSession
  Handle: string
  Close: unit -> unit
}

module State =

  type Model = {
    Text: string
    Busy: bool
    Error: string voption
    Submitted: bool
  }

  type Msg =
    | TextChanged of string
    | SubmitRequested
    | ReportDone of Result<unit, AppError>
    | CloseRequested

  let initial = {
    Text = ""
    Busy = false
    Error = ValueNone
    Submitted = false
  }

  let update (props: Props<'env>) (msg: Msg) (model: Model) : Model * Cmd<Msg> =
    match msg with
    | TextChanged text ->
      {
        model with
            Text = text
            Error = ValueNone
      },
      Cmd.none
    | CloseRequested when model.Busy -> model, Cmd.none
    | CloseRequested -> model, Cmd.ofAction props.Close
    | SubmitRequested when model.Busy || model.Submitted -> model, Cmd.none
    | SubmitRequested ->
      match GuildReportDetails.parse<AppError> model.Text with
      | Error error ->
        {
          model with
              Error = ValueSome(describe error)
        },
        Cmd.none
      | Ok details ->
        {
          model with
              Busy = true
              Error = ValueNone
        },
        Cmd.OfAsync.perform
          Guilds.report
          (props.Env,
           {
             KeyFile = props.Session.KeyFile
             Handle = props.Handle
             Details = details
           })
          ReportDone
    | ReportDone(Ok()) ->
      {
        model with
            Busy = false
            Submitted = true
            Error = ValueNone
      },
      Cmd.none
    | ReportDone(Error error) ->
      {
        model with
            Busy = false
            Error = ValueSome(describe error)
      },
      Cmd.none

module Parts =

  let inline counterText(text: string) : string =
    let count = CommitBodies.codePointCount(text.Trim())
    $"{count} / {GuildReportDetails.maxLength}"

  let inline submitLabel(busy: bool) : string =
    if busy then "Submitting…" else "Submit report"

  let header
    (handle: string, notBusy: IObservable<bool>, dispatch: Dispatch<State.Msg>)
    : Control =
    DockPanel()
      .LastChildFill(true)
      .Children(
        Button()
          .Name("GuildReportClose")
          .Classes(Theme.name Theme.GhostButton)
          .Padding(8.0, 4.0)
          .Content("×")
          .DockRight()
          .IsEnabled(notBusy)
          .OnClickHandler(fun _ _ -> dispatch State.CloseRequested),
        TextBlock()
          .Name("GuildReportTitle")
          .Classes(Theme.name Theme.Title)
          .VerticalAlignment(VerticalAlignment.Center)
          .Text($"Report #{handle}")
      )

  let detailsBox
    (
      model: IObservable<State.Model>,
      notBusy: IObservable<bool>,
      dispatch: Dispatch<State.Msg>
    ) : Control =
    TextBox()
      .Name("GuildReportDetails")
      .AcceptsReturn(true)
      .TextWrapping(TextWrapping.Wrap)
      .VerticalContentAlignment(VerticalAlignment.Top)
      .MaxLength(GuildReportDetails.maxLength)
      .MinHeight(100.0)
      .PlaceholderText("Describe why you are reporting this guild...")
      .IsEnabled(notBusy)
      .Text(model |> Observable.map _.Text |> Observable.distinctUntilChanged)
      .OnTextChangedHandler(fun box _ ->
        box.Text
        |> Option.ofObj
        |> Option.defaultValue ""
        |> State.TextChanged
        |> dispatch)

  let counter(model: IObservable<State.Model>) : Control =
    TextBlock()
      .Name("GuildReportCounter")
      .Classes(Theme.name Theme.Mono, Theme.name Theme.FgMuted)
      .FontSize(11.0)
      .HorizontalAlignment(HorizontalAlignment.Right)
      .Text(
        model
        |> Observable.map(fun current -> counterText current.Text)
        |> Observable.distinctUntilChanged
      )

  let errorLine(model: IObservable<State.Model>) : Control =
    TextBlock()
      .Name("GuildReportError")
      .Classes(Theme.name Theme.FgDanger)
      .TextWrapping(TextWrapping.Wrap)
      .Text(
        model
        |> Observable.map(fun current ->
          current.Error |> ValueOption.defaultValue "")
        |> Observable.distinctUntilChanged
      )
      .IsVisible(
        model
        |> Observable.map _.Error.IsSome
        |> Observable.distinctUntilChanged
      )

  let formBody
    (
      model: IObservable<State.Model>,
      notBusy: IObservable<bool>,
      dispatch: Dispatch<State.Msg>
    ) : Control =
    let notSubmitted =
      model
      |> Observable.map(fun current -> not current.Submitted)
      |> Observable.distinctUntilChanged

    let label =
      model
      |> Observable.map(fun current -> submitLabel current.Busy)
      |> Observable.distinctUntilChanged

    StackPanel()
      .Spacing(8.0)
      .IsVisible(notSubmitted)
      .Children(
        TextBlock()
          .Classes(Theme.name Theme.Muted)
          .TextWrapping(TextWrapping.Wrap)
          .Text(
            "Explain why you are reporting this guild. Up to 500 characters."
          ),
        detailsBox(model, notBusy, dispatch),
        counter model,
        errorLine model,
        StackPanel()
          .Orientation(Orientation.Horizontal)
          .HorizontalAlignment(HorizontalAlignment.Right)
          .Spacing(8.0)
          .Margin(0.0, 4.0, 0.0, 0.0)
          .Children(
            Button()
              .Name("GuildReportCancel")
              .Classes(Theme.name Theme.GhostButton)
              .Content("Cancel")
              .IsEnabled(notBusy)
              .OnClickHandler(fun _ _ -> dispatch State.CloseRequested),
            Button()
              .Name("GuildReportSubmit")
              .Classes(Theme.name Theme.AccentButton)
              .Content(TextBlock().Text(label))
              .IsEnabled(notBusy)
              .OnClickHandler(fun _ _ -> dispatch State.SubmitRequested)
          )
      )

  let confirmationBody
    (model: IObservable<State.Model>, dispatch: Dispatch<State.Msg>)
    : Control =
    let submitted =
      model |> Observable.map _.Submitted |> Observable.distinctUntilChanged

    StackPanel()
      .Spacing(12.0)
      .IsVisible(submitted)
      .Children(
        TextBlock()
          .Name("GuildReportConfirmation")
          .Classes(Theme.name Theme.Muted)
          .TextWrapping(TextWrapping.Wrap)
          .Text("Report submitted. Moderators will review this guild."),
        Button()
          .Name("GuildReportDone")
          .Classes(Theme.name Theme.AccentButton)
          .HorizontalAlignment(HorizontalAlignment.Right)
          .Content("Close")
          .OnClickHandler(fun _ _ -> dispatch State.CloseRequested)
      )

let view
  (props: Props<'env>)
  (model: IObservable<State.Model>)
  (dispatch: Dispatch<State.Msg>)
  : Control =
  let notBusy =
    model
    |> Observable.map(fun current -> not current.Busy)
    |> Observable.distinctUntilChanged
    |> Slices.share

  Border()
    .Name("GuildReportDialogCard")
    .Classes(Theme.name Theme.Card)
    .Width(460.0)
    .MaxWidth(520.0)
    .Child(
      StackPanel()
        .Spacing(12.0)
        .Children(
          Parts.header(props.Handle, notBusy, dispatch),
          Parts.formBody(model, notBusy, dispatch),
          Parts.confirmationBody(model, dispatch)
        )
    )

type Page<'env
  when 'env :> IProvideClock
  and 'env :> IProvideNonceSource
  and 'env :> IProvideSigner
  and 'env :> IProvideHttp
  and 'env :> IProvideDispatcher>(props: Props<'env>) as this =
  inherit UserControl()

  do
    this.Name <- "GuildReportDialog"

    let program =
      Program.mkProgram
        (fun () -> State.initial, Cmd.none)
        (State.update props)
        (view props)

    Programs.runComponentOnAttach(
      this,
      props.Env.Dispatcher,
      program,
      fun root -> this.Content <- root
    )
    |> ignore
