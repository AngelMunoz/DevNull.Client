module DevNull.Client.UI.Tests.Palette

open Expecto
open DevNull.Client.Editor

let tests =
  testList "editor palette" [
    testCase "the command list names only real commands" (fun () ->
      Expect.equal
        (Palette.commands |> List.map Palette.label)
        [
          "switch ref: Latest"
          "switch ref: Following"
          "switch ref: Trending"
          "open buffer: GUILDS"
          "new guild"
          "open panel: NOTIFICATIONS"
          "open panel: ACTIVITY"
          "open panel: REMOTES"
          "open panel: TERMINAL"
          "use default layout"
        ]
        "the command list")
  ]
