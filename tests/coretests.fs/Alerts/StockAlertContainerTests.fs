module coretests.fs.Alerts.StockAlertContainerTests

open System
open Xunit
open core.fs.Accounts
open core.fs.Alerts
open core.Shared

let private setup () =
    let userId = UserId(Guid.NewGuid())
    let container = StockAlertContainer()

    // registering the same alert twice should be idempotent
    for _ in 1..2 do
        TriggeredAlert.StopPriceAlert (Ticker("AMD")) 100m 105m DateTimeOffset.UtcNow userId
        |> container.Register

    userId, container

[<Fact>]
let ``Alerts for user not empty`` () =
    let userId, container = setup ()
    Assert.NotEmpty(container.GetAlerts userId)

[<Fact>]
let ``Alerts for user only one`` () =
    let userId, container = setup ()
    Assert.Single(container.GetAlerts userId) |> ignore

[<Fact>]
let ``Alerts for different user empty`` () =
    let _, container = setup ()
    Assert.Empty(container.GetAlerts(UserId(Guid.NewGuid())))
