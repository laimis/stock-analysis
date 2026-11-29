module coretests.fs.Stocks.PendingStockPositionTests

open System
open Xunit
open FsUnit
open core.Shared
open core.Stocks
open testutils

type Args = {
    Notes: string
    NumberOfShares: decimal
    Price: decimal
    StopPrice: decimal
    SizeStopPrice: decimal
    Strategy: string
    UserId: Guid
}

let defaults = {
    Notes = "this is a note"
    NumberOfShares = 100m
    Price = 10m
    StopPrice = 5m
    SizeStopPrice = 2m
    Strategy = "alltimehigh"
    UserId = Guid.NewGuid()
}

let createWith (a: Args) =
    PendingStockPosition(
        notes = a.Notes,
        numberOfShares = a.NumberOfShares,
        price = a.Price,
        stopPrice = a.StopPrice,
        sizeStopPrice = a.SizeStopPrice,
        strategy = a.Strategy,
        ticker = TestDataGenerator.AMD,
        userId = a.UserId)

let create () = createWith defaults

let shouldFailWith (a: Args) =
    Assert.Throws<InvalidOperationException>(fun () -> createWith a |> ignore) |> ignore

[<Fact>]
let ``Create applies properties`` () =
    let state = create().State

    state.Notes |> should equal "this is a note"
    state.NumberOfShares |> should equal 100m
    state.Bid |> should equal 10m
    state.StopPrice |> should equal (Some 5m)
    state.SizeStopPrice |> should equal (Some 2m)
    state.Strategy |> should equal "alltimehigh"
    state.Ticker |> should equal TestDataGenerator.AMD
    state.StopLossAmount |> should equal -500m
    state.UserId |> should not' (equal Guid.Empty)
    state.IsOpen |> should equal true

[<Fact>]
let ``Create with invalid price throws`` () = shouldFailWith { defaults with Price = 0m }

[<Fact>]
let ``Create with zero shares throws`` () = shouldFailWith { defaults with NumberOfShares = 0m }

[<Fact>]
let ``Create with negative shares for short positions works`` () =
    let position = createWith { defaults with NumberOfShares = -10m }
    position.State.NumberOfShares |> should equal -10m

[<Fact>]
let ``Create with invalid stop price throws`` () = shouldFailWith { defaults with StopPrice = -1m }

[<Fact>]
let ``Create with invalid size stop price throws`` () =
    shouldFailWith { defaults with StopPrice = 15m; SizeStopPrice = -2m }

[<Fact>]
let ``Create with blank notes throws`` () = shouldFailWith { defaults with Notes = "" }

[<Fact>]
let ``Create with empty user id throws`` () = shouldFailWith { defaults with UserId = Guid.Empty }

[<Fact>]
let ``Create with blank strategy throws`` () = shouldFailWith { defaults with Strategy = "" }

[<Fact>]
let ``Close sets closed date and reason`` () =
    let pending = create ()

    pending.Close("provided reason")

    pending.State.Closed.IsSome |> should equal true
    pending.State.CloseReason |> should equal "provided reason"
    pending.State.IsClosed |> should equal true
    pending.State.Purchased |> should equal false

[<Fact>]
let ``Close repeatedly is a no-op`` () =
    let pending = create ()
    pending.Close("first")
    let closed = pending.State.Closed
    let eventCount = pending.Events |> Seq.length

    pending.Close("second")

    pending.State.Closed |> should equal closed
    pending.State.CloseReason |> should equal "first"
    pending.Events |> Seq.length |> should equal eventCount

[<Fact>]
let ``Missing close reason throws`` () =
    let pending = create ()
    Assert.Throws<InvalidOperationException>(fun () -> pending.Close("")) |> ignore

[<Fact>]
let ``Purchase works`` () =
    let pending = create ()

    pending.Purchase(pending.State.Bid + 1m)

    pending.State.Price |> should equal (Nullable 11m)
    pending.State.Closed.IsSome |> should equal true
    pending.State.Purchased |> should equal true

[<Fact>]
let ``Purchase with invalid price throws`` () =
    let pending = create ()
    Assert.Throws<InvalidOperationException>(fun () -> pending.Purchase(0m)) |> ignore

[<Fact>]
let ``Add order details works`` () =
    let pending = create ()

    pending.AddOrderDetails("limit", "gtc")

    pending.State.OrderType |> should equal "limit"
    pending.State.OrderDuration |> should equal "gtc"

[<Fact>]
let ``Rebuilding from events restores state`` () =
    let pending = create ()
    pending.AddOrderDetails("limit", "gtc")
    pending.Purchase(11m)

    let rebuilt = PendingStockPosition(pending.Events)

    rebuilt.Id |> should equal pending.Id
    rebuilt.State.Ticker |> should equal pending.State.Ticker
    rebuilt.State.StopPrice |> should equal pending.State.StopPrice
    rebuilt.State.SizeStopPrice |> should equal pending.State.SizeStopPrice
    rebuilt.State.OrderType |> should equal "limit"
    rebuilt.State.Price |> should equal (Nullable 11m)
    rebuilt.State.Closed |> should equal pending.State.Closed

// legacy event versions still present in stored data

let aggregateId = Guid.NewGuid()
let userId = Guid.NewGuid()
let day n = DateTimeOffset(2024, 1, n, 10, 0, 0, TimeSpan.Zero)

[<Fact>]
let ``Legacy created event without strategy or size stop loads`` () =
    let created = PendingStockPositionCreated(Guid.NewGuid(), aggregateId, day 1, userId, "amd", 10m, 3m, Nullable(), "n")

    let state = PendingStockPosition([ created :> AggregateEvent ]).State

    state.Id |> should equal aggregateId
    state.Ticker |> should equal (Ticker("AMD"))
    state.StopPrice |> should equal None
    state.SizeStopPrice |> should equal None
    state.Strategy |> should be Null
    state.StopLossAmount |> should equal 0m

[<Fact>]
let ``Legacy created with strategy event loads`` () =
    let created = PendingStockPositionCreatedWithStrategy(Guid.NewGuid(), aggregateId, day 1, "n", 3m, 10m, Nullable 9m, "s", "amd", userId)

    let state = PendingStockPosition([ created :> AggregateEvent ]).State

    state.StopPrice |> should equal (Some 9m)
    state.SizeStopPrice |> should equal None
    state.Strategy |> should equal "s"
    state.StopLossAmount |> should equal -3m

[<Fact>]
let ``Legacy closed event with price is treated as realized`` () =
    let events: AggregateEvent list = [
        PendingStockPositionCreated(Guid.NewGuid(), aggregateId, day 1, userId, "amd", 10m, 3m, Nullable(), "n")
        PendingStockPositionClosed(Guid.NewGuid(), aggregateId, day 2, true, Nullable 11m)
    ]

    let state = PendingStockPosition(events).State

    state.Purchased |> should equal true
    state.Price |> should equal (Nullable 11m)
    state.Closed |> should equal (Some (day 2))
    state.CloseReason |> should be Null

[<Fact>]
let ``Legacy closed event without price is treated as closed with default reason`` () =
    let events: AggregateEvent list = [
        PendingStockPositionCreated(Guid.NewGuid(), aggregateId, day 1, userId, "amd", 10m, 3m, Nullable(), "n")
        PendingStockPositionClosed(Guid.NewGuid(), aggregateId, day 2, false, Nullable())
    ]

    let state = PendingStockPosition(events).State

    state.Purchased |> should equal false
    state.Closed |> should equal (Some (day 2))
    state.CloseReason |> should equal "Reason not provided"
    state.NumberOfDaysActive |> should equal 1
