module DevNull.Client.UI.Tests.WorkbenchSettingsTests

open Expecto

open DevNull.Client.Core.ApiTypes
open DevNull.Client.Workbench

let private commitId = "018f4c1e-6f8a-7c3a-9b2d-5e6f7a8b9c0d"

let private stateOf(raw: string) = WorkbenchSettings.parse raw

let private refOf(raw: string) = stateOf raw |> WorkbenchState.refOf

let tests =
  testList "workbench settings" [
    testCase "the default state is Following with no checkout"
    <| fun () ->
      Expect.equal (stateOf "following") WorkbenchSettings.initial "following"

      Expect.equal
        (WorkbenchState.checkoutId WorkbenchSettings.initial)
        None
        "the default holds no checkout"

      Expect.equal
        (WorkbenchSettings.store WorkbenchSettings.initial)
        "following"
        "the stored default"

    testCase "a bad stored string loads the default state whole"
    <| fun () ->
      let bad = [
        ""
        "   "
        "nope"
        "repository:"
        "repository:two words"
        "organization:"
        "organization:two words"
        "guild:"
        "guild:two words"
        "following|"
        "following|not-a-guid"
        "following|" + commitId + "|extra"
        "following|" + commitId + "|"
      ]

      for raw in bad do
        Expect.equal
          (stateOf raw)
          WorkbenchSettings.initial
          $"the bad string {raw}"

    testCase "every ref round-trips through the stored string"
    <| fun () ->
      let tokens = [
        "latest"
        "following"
        "trending"
        "saved"
        "scheduled"
        "notifications"
        "remotes"
        "guilds"
        "guild:rust"
        "repository:ana"
        "organization:devnull"
      ]

      for token in tokens do
        let state = stateOf token

        Expect.equal
          (WorkbenchSettings.store state)
          token
          $"the stored token {token}"

        Expect.equal
          (stateOf(WorkbenchSettings.store state))
          state
          $"the round trip {token}"

    testCase "a checkout id survives as its normalized id"
    <| fun () ->
      let state = stateOf("trending|" + commitId.ToUpperInvariant())

      Expect.equal (Ref.log(refOf "trending")) (Some Trending) "the log"

      Expect.equal
        (WorkbenchState.checkoutId state)
        (Some commitId)
        "the checkout id"

      Expect.equal
        (WorkbenchSettings.store state)
        ("trending|" + commitId)
        "the stored checkout"

    testCase "a repository ref keeps its parsed handle"
    <| fun () ->
      let state = stateOf("repository:@ana|" + commitId)

      Expect.equal (Ref.label(refOf "repository:ana")) "@ana" "the label"

      Expect.equal
        (WorkbenchSettings.store state)
        ("repository:ana|" + commitId)
        "the stored handle"

    testCase "an organization ref keeps its parsed handle"
    <| fun () ->
      let state = stateOf("organization:@devnull|" + commitId)
      let orgRef = refOf "organization:devnull"

      Expect.equal (Ref.label orgRef) "@devnull" "the label"
      Expect.equal (Ref.organization orgRef) (Some "devnull") "the org handle"
      Expect.isNone (Ref.repository orgRef) "not a user repository"
      Expect.equal orgRef (Build.organization "devnull") "built ref matches"

      Expect.equal
        (WorkbenchSettings.store state)
        ("organization:devnull|" + commitId)
        "the stored handle"

    testCase "a guild ref keeps its parsed handle"
    <| fun () ->
      let state = stateOf "guild:rust"

      Expect.equal (Ref.label(refOf "guild:rust")) "#rust" "the label"

      Expect.equal (Ref.guild(refOf "guild:rust")) (Some "rust") "the handle"

      Expect.equal
        (WorkbenchSettings.store(stateOf("guild:@rust|" + commitId)))
        ("guild:rust|" + commitId)
        "the stored handle"

    testCase "the directory ref names its row"
    <| fun () ->
      Expect.isTrue (Ref.guilds(refOf "guilds")) "the directory ref"

      Expect.equal (Ref.label(refOf "guilds")) "Guilds" "the label"

    testCase "a stored ref is trimmed before it is read"
    <| fun () ->
      Expect.equal
        (WorkbenchSettings.store(stateOf "  saved  "))
        "saved"
        "the trimmed ref"
  ]
