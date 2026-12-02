module Tests.Program

open Expecto

[<EntryPoint>]
let main args =
  runTestsWithCLIArgs
    []
    args
    (testList "all" [
      Tests.Types.tests
      Tests.PkceTests.tests
      Tests.Payload.tests
      Tests.Completion.tests
      Tests.Emoji.tests
      Tests.Api.tests
      Tests.Api.deviceTests
      Tests.Api.redeemDeviceTests
      Tests.Api.commitApiTests
      Tests.Api.richCommitTests
      Tests.Api.authorTests
      Tests.Api.membershipTests
      Tests.Api.notificationOrgTests
      Tests.Api.liveTests
      Tests.Api.imageCommitTests
      Tests.Api.pollTests
      Tests.Api.accountApiTests
      Tests.Api.devicesTests
      Tests.Api.settingsTests
      Tests.Api.listApiTests
      Tests.Api.actionApiTests
      Tests.Api.guildApiTests
      Tests.GuildForm.domainTests
      Tests.GuildForm.apiTests
      Tests.RemotesApi.tests
      Tests.Scheduled.momentTests
      Tests.Scheduled.apiTests
      Tests.Commit.tests
    ])
