[<Xunit.Trait("Category", "Integration")>]
module clienttests.SchwabClientTests

open Microsoft.Extensions.Logging
open Moq
open Xunit
open core.fs.Accounts
open core.fs.Adapters.Brokerage
open core.Shared

[<Fact(Skip = "Run only when testing and have token available")>]
let ``Schwab`` () = task {
    let user = User.Create("test", "test", "test")
    user.ConnectToBrokerage "access" "refresh" "type" 1000000L "name"

    let schwab =
        SchwabClient.SchwabClient(
            Mock.Of<IBlobStorage>(),
            "client",
            "secret",
            "redirect",
            Some(Mock.Of<ILogger<SchwabClient.SchwabClient>>())
        )
        :> IBrokerage

    let! quote = schwab.Search user.State SearchQueryType.Symbol "NET" 15

    match quote with
    | Error e -> failwith e.Message
    | Ok results ->
        Assert.NotEmpty(results)
        Assert.True(results.Length > 1)
}
