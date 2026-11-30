module coretests.fs.Cryptos.OwnedCryptoTests

open System
open Xunit
open FsUnit
open core.Cryptos

let create symbol = OwnedCrypto(Token(symbol), Guid.NewGuid())
let day n = DateTimeOffset(2024, 1, n, 10, 0, 0, TimeSpan.Zero)

let shouldFail (f: unit -> unit) =
    Assert.Throws<InvalidOperationException>(f) |> ignore

[<Fact>]
let ``Btc end to end`` () =
    let btc = create "BTC"

    btc.Purchase(0.05437703m, 985.32m, DateTimeOffset.Parse("2017-12-19T15:05:38Z"))

    btc.State.Quantity |> should equal 0.05437703m
    btc.State.Cost |> should equal 985.32m

    btc.Sell(0.004m, 74m, DateTimeOffset.UtcNow)

    btc.State.Quantity |> should equal 0.05037703m
    btc.State.Transactions |> should haveCount 2
    btc.State.PositionInstances |> should haveCount 1

[<Fact>]
let ``Airdrops add quantity without cost`` () =
    let xlm = create "xlm"

    xlm.Reward(0.012m, 2.0m, DateTimeOffset.UtcNow, "Received 4.9954541 XLM from Coinbase Earn")

    xlm.State.Token |> should equal "XLM"
    xlm.State.Quantity |> should equal 0.012m
    xlm.State.Cost |> should equal 0m
    xlm.State.PositionInstances |> should be Empty
    xlm.State.Transactions |> should be Empty
    xlm.State.Awards |> should haveCount 1

[<Fact>]
let ``Yields add quantity without cost`` () =
    let algo = create "ALGO"

    algo.Yield(0.080861m, 0.11m, DateTimeOffset.UtcNow, "Received 0.080861 ALGO from Coinbase Rewards")

    algo.State.Token |> should equal "ALGO"
    algo.State.Quantity |> should equal 0.080861m
    algo.State.Cost |> should equal 0m
    algo.State.PositionInstances |> should be Empty
    algo.State.Transactions |> should be Empty
    algo.State.Yields |> should haveCount 1

[<Fact>]
let ``Partial sell reduces quantity and cost`` () =
    let btc = create "BTC"
    btc.Purchase(1.5m, 30000m, day 2)
    btc.Purchase(0.5m, 12000m, day 3)

    btc.Sell(1m, 25000m, day 5)

    btc.State.Quantity |> should equal 1m
    btc.State.Cost |> should equal 17000m
    btc.State.AverageCost |> should equal 17000m
    btc.State.Description |> should equal "1.0 tokens at avg cost 17000"

    let tx = btc.State.Transactions[2]
    tx.Description |> should equal "Sold 1 for $25000"
    tx.Credit |> should equal 25000m
    tx.Debit |> should equal 0m
    tx.Price |> should equal 25000m

    let position = btc.State.PositionInstances |> Seq.exactlyOne
    position.Cost |> should equal 42000m
    position.Return |> should equal 25000m
    position.IsClosed |> should equal false

[<Fact>]
let ``Selling everything closes the position and resets cost`` () =
    let btc = create "BTC"
    btc.Purchase(1m, 100m, day 2)

    btc.Sell(1m, 150m, day 3)

    btc.State.Quantity |> should equal 0m
    btc.State.Cost |> should equal 0m
    btc.State.DaysHeld |> should equal 0

    let position = btc.State.PositionInstances |> Seq.exactlyOne
    position.IsClosed |> should equal true
    position.Closed |> should equal (Nullable (day 3))
    position.Profit |> should equal 50m
    position.Percentage |> should equal 0.5m

[<Fact>]
let ``Buying again after selling everything starts a new position`` () =
    let btc = create "BTC"
    btc.Purchase(1m, 100m, day 2)
    btc.Sell(1m, 150m, day 3)

    btc.Purchase(2m, 300m, day 4)

    btc.State.Quantity |> should equal 2m
    btc.State.Cost |> should equal 300m
    btc.State.PositionInstances |> should haveCount 2
    btc.State.PositionInstances[1].IsClosed |> should equal false

[<Fact>]
let ``Transactions are processed by date, keeping order for equal dates`` () =
    let btc = create "BTC"
    btc.Purchase(1m, 100m, day 5)
    btc.Purchase(1m, 200m, day 2)
    btc.Sell(1m, 120m, day 2)

    let descriptions = btc.State.Transactions |> Seq.map _.Description |> Seq.toList

    descriptions |> should equal [ "Purchased 1 for $200"; "Sold 1 for $120"; "Purchased 1 for $100" ]
    btc.State.PositionInstances |> should haveCount 2

[<Fact>]
let ``Deleting a transaction removes it from state`` () =
    let btc = create "BTC"
    btc.Purchase(1.5m, 30000m, day 2)
    btc.Purchase(1m, 10m, day 3)
    let firstId = (btc.State.UndeletedBuysOrSells |> Seq.head).Id

    btc.DeleteTransaction(firstId)

    btc.State.Quantity |> should equal 1m
    btc.State.Cost |> should equal 10m
    btc.State.Transactions |> should haveCount 1
    btc.State.UndeletedBuysOrSells |> Seq.length |> should equal 1

[<Fact>]
let ``Deleting unknown transaction fails`` () =
    let btc = create "BTC"
    btc.Purchase(1m, 10m, day 2)
    shouldFail (fun () -> btc.DeleteTransaction(Guid.NewGuid()))

[<Fact>]
let ``Deleting the crypto removes all buys and sells`` () =
    let btc = create "BTC"
    btc.Purchase(1m, 100m, day 2)
    btc.Purchase(1m, 100m, day 3)

    btc.Delete()

    btc.State.Quantity |> should equal 0m
    btc.State.Transactions |> should be Empty
    btc.State.UndeletedBuysOrSells |> should be Empty

[<Fact>]
let ``Create with empty user fails`` () =
    shouldFail (fun () -> OwnedCrypto(Token("ETH"), Guid.Empty) |> ignore)

[<Fact>]
let ``Purchase validation`` () =
    let eth = create "ETH"
    shouldFail (fun () -> eth.Purchase(0m, 10m, day 2))
    shouldFail (fun () -> eth.Purchase(1m, 0m, day 2))

[<Fact>]
let ``Reward and yield validation`` () =
    let eth = create "ETH"
    shouldFail (fun () -> eth.Reward(-1m, 10m, day 2, null))
    shouldFail (fun () -> eth.Reward(1m, -10m, day 2, null))
    shouldFail (fun () -> eth.Yield(-1m, 10m, day 2, null))
    shouldFail (fun () -> eth.Yield(1m, -10m, day 2, null))

[<Fact>]
let ``Selling more than owned fails`` () =
    let eth = create "ETH"
    eth.Purchase(1m, 10m, day 2)
    shouldFail (fun () -> eth.Sell(2m, 30m, day 3))

[<Fact>]
let ``Purchase records event details`` () =
    let eth = create "eth"

    eth.Purchase(1m, 10m, day 2, "note")

    let purchased = eth.Events |> Seq.last :?> CryptoPurchased
    purchased.Token |> should equal "ETH"
    purchased.Notes |> should equal "note"
    purchased.DollarAmount |> should equal 10m
    purchased.When |> should equal (day 2)

[<Fact>]
let ``Rebuilding from events restores state`` () =
    let btc = create "BTC"
    btc.Purchase(1.5m, 30000m, day 2)
    btc.Purchase(0.5m, 12000m, day 3)
    btc.Sell(1m, 25000m, day 5)
    btc.Reward(0.1m, 0m, day 6, null)
    btc.Yield(0.01m, 0m, day 7, null)

    let rebuilt = OwnedCrypto(btc.Events)

    rebuilt.Id |> should equal btc.Id
    rebuilt.State.Token |> should equal "BTC"
    rebuilt.State.Quantity |> should equal 1.11m
    rebuilt.State.Cost |> should equal btc.State.Cost
    rebuilt.State.Transactions |> should haveCount 3
    rebuilt.State.PositionInstances |> should haveCount 1
    rebuilt.State.Awards |> should haveCount 1
    rebuilt.State.Yields |> should haveCount 1
