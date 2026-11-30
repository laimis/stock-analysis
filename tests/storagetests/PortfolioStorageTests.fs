[<Xunit.Trait("Category", "Postgres")>]
module storagetests.PortfolioStorageTests

open System
open Xunit
open core.Cryptos
open core.fs.Accounts
open core.fs.Adapters.Storage
open core.fs.Options
open core.fs.Stocks
open core.Routines
open core.Shared
open core.Stocks
open storage.postgres
open storage.shared
open testutils

// shared by every test in this module; xunit runs them one at a time
let private userId = UserId(Guid.NewGuid())

let private createStorage () =
    PortfolioStorage(PostgresAggregateStorage(FakeOutbox(), CredsHelper.GetDbCreds()), null) :> IPortfolioStorage

let private generateTestTicker () = Ticker($"test-{Guid.NewGuid():N}".Substring(0, 9))

[<Fact>]
let NonExistingStockReturnsNullAsync () = task {
    let storage = createStorage ()

    let! position = storage.GetStockPosition (StockPositionId(Guid.NewGuid())) userId

    Assert.True(position.IsNone)
}

[<Fact>]
let NonExistingOptionReturnsNullAsync () = task {
    let storage = createStorage ()

    let! position = storage.GetOptionPosition (OptionPositionId(Guid.NewGuid())) userId

    Assert.True(position.IsNone)
}

[<Fact>]
let StockPosition_Works () = task {
    let assertPositions (expected: StockPositionState) (actual: StockPositionState option) =
        Assert.Equal(expected.NumberOfShares, actual.Value.NumberOfShares)
        Assert.Equal(expected.Ticker, actual.Value.Ticker)
        Assert.Equal(expected.PositionId, actual.Value.PositionId)
        Assert.Equal(expected.Opened, actual.Value.Opened)

    let position =
        StockPosition.openLong (generateTestTicker ()) DateTimeOffset.UtcNow
        |> StockPosition.buy 10m 2.1m DateTimeOffset.UtcNow

    let storage = createStorage ()

    do! storage.SaveStockPosition userId None position

    let! loadedList = storage.GetStockPositions userId

    Assert.NotEmpty(loadedList)

    let! loaded = storage.GetStockPosition position.PositionId userId

    assertPositions position loaded

    let afterPurchase = StockPosition.buy 5m 5m DateTimeOffset.UtcNow loaded.Value

    do! storage.SaveStockPosition userId loaded afterPurchase

    let afterDividend =
        StockPosition.processDividend "activityid" DateTimeOffset.UtcNow "some divident" 1m afterPurchase

    do! storage.SaveStockPosition userId (Some afterPurchase) afterDividend

    let afterFee = StockPosition.processFee "activityid" DateTimeOffset.UtcNow "some fee" 1m afterDividend

    do! storage.SaveStockPosition userId (Some afterDividend) afterFee

    let! reloaded = storage.GetStockPosition afterPurchase.PositionId userId

    assertPositions afterFee reloaded

    do! storage.Delete userId

    let! afterDelete = storage.GetStockPositions userId

    Assert.Empty(afterDelete)
}

[<Fact>]
let StockPosition_ExplicitDelete_Works () = task {
    let position =
        StockPosition.openLong (generateTestTicker ()) DateTimeOffset.UtcNow
        |> StockPosition.buy 10m 2.1m DateTimeOffset.UtcNow

    let storage = createStorage ()

    do! storage.SaveStockPosition userId None position

    let! loaded = storage.GetStockPosition position.PositionId userId

    Assert.True(loaded.IsSome)

    let deleted = StockPosition.delete loaded.Value

    do! storage.DeleteStockPosition userId loaded deleted

    let! afterDelete = storage.GetStockPosition loaded.Value.PositionId userId

    Assert.True(afterDelete.IsNone)
}

[<Fact>]
let OwnedOption_WorksAsync () = task {
    let option = OptionPosition.``open`` (generateTestTicker ()) DateTimeOffset.UtcNow

    let storage = createStorage ()

    do! storage.SaveOptionPosition userId None option

    let! loaded = storage.GetOptionPosition option.PositionId userId

    Assert.True(loaded.IsSome)
    Assert.Equal(option.UnderlyingTicker, loaded.Value.UnderlyingTicker)

    let! list = storage.GetOptionPositions userId

    list |> Seq.filter (fun o -> o.UnderlyingTicker.Equals(option.UnderlyingTicker)) |> Seq.exactlyOne |> ignore

    do! storage.Delete userId

    let! afterDelete = storage.GetOptionPositions userId

    Assert.Empty(afterDelete)
}

[<Fact>]
let OwnedCryptoWorksAsync () = task {
    let crypto = OwnedCrypto(Token("BTC"), IdentifierHelper.getUserId userId)

    crypto.Purchase(10m, 2.1m, DateTimeOffset.UtcNow)

    let storage = createStorage ()

    do! storage.SaveCrypto crypto userId

    let! loadedList = storage.GetCryptos userId

    Assert.NotEmpty(loadedList)

    let! loaded = storage.GetCrypto crypto.State.Token userId

    Assert.Equal(loaded.State.Quantity, crypto.State.Quantity)

    loaded.Purchase(5m, 5m, DateTimeOffset.UtcNow)

    do! storage.SaveCrypto loaded userId

    let! loaded = storage.GetCrypto loaded.State.Token (UserId loaded.State.UserId)

    Assert.NotEqual(loaded.State.Quantity, crypto.State.Quantity)

    do! storage.Delete userId

    let! afterDelete = storage.GetCryptos userId

    Assert.Empty(afterDelete)
}

[<Fact>]
let StockPosition_Grading_Works () = task {
    let afterPurchase =
        StockPosition.openLong (generateTestTicker ()) DateTimeOffset.UtcNow
        |> StockPosition.buy 10m 2.1m DateTimeOffset.UtcNow

    let storage = createStorage ()

    do! storage.SaveStockPosition userId None afterPurchase

    let! loaded = storage.GetStockPosition afterPurchase.PositionId userId

    let afterGrading =
        loaded.Value
        |> StockPosition.sell 10m 2.2m DateTimeOffset.UtcNow
        |> StockPosition.assignGrade TestDataGenerator.A (Some "test") DateTimeOffset.UtcNow

    do! storage.SaveStockPosition userId loaded afterGrading

    let! loaded = storage.GetStockPosition afterGrading.PositionId userId

    Assert.Equal(Some TestDataGenerator.A, loaded.Value.Grade)

    do! storage.Delete userId
}

[<Fact>]
let Routines_Works () = task {
    let storage = createStorage ()

    let! existing = storage.GetRoutines userId

    Assert.Empty(existing)

    let routine = Routine("description", "name", IdentifierHelper.getUserId userId)

    routine.AddStep("step", "url")

    do! storage.SaveRoutine routine userId

    let! existing = storage.GetRoutines userId

    Assert.NotEmpty(existing)

    let! loaded = storage.GetRoutine routine.State.Id userId

    Assert.Equal(routine.State.Name, loaded.State.Name)

    let step = loaded.State.Steps |> Seq.filter (fun s -> s.label = "step") |> Seq.exactlyOne

    Assert.NotNull(step.label)

    do! storage.DeleteRoutine loaded userId

    let! existing = storage.GetRoutines userId

    Assert.Empty(existing)
}

[<Fact>]
let PendingStockPosition_Works () = task {
    let storage = createStorage ()

    let! existing = storage.GetPendingStockPositions userId

    Assert.Empty(existing)

    let position =
        PendingStockPosition(
            notes = "notes",
            numberOfShares = 10m,
            price = 2.1m,
            stopPrice = 2m,
            sizeStopPrice = 1.9m,
            strategy = "strategy",
            ticker = TestDataGenerator.AMD,
            userId = IdentifierHelper.getUserId userId
        )

    do! storage.SavePendingPosition position userId

    let! existing = storage.GetPendingStockPositions userId

    Assert.Single(existing) |> ignore

    let findAmd (positions: PendingStockPosition seq) =
        positions |> Seq.filter (fun p -> p.State.Ticker.Equals(TestDataGenerator.AMD)) |> Seq.exactlyOne

    let loaded = findAmd existing

    Assert.Equal(position.State.Id, loaded.State.Id)

    loaded.Purchase(price = 2.2m)

    do! storage.SavePendingPosition loaded userId

    let! existing = storage.GetPendingStockPositions userId

    Assert.NotEmpty(existing)

    let loaded = findAmd existing

    Assert.True(loaded.State.IsClosed)
    Assert.True(loaded.State.Closed.IsSome)
    Assert.True(loaded.State.Purchased)

    do! storage.Delete userId
}
