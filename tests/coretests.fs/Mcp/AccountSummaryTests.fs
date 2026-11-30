module coretests.fs.Mcp.AccountSummaryTests

open System
open Xunit
open FsUnit
open core.Shared
open core.fs.Adapters.Brokerage
open core.fs.Mcp
open core.fs.Portfolio
open core.fs.Stocks

let private now = DateTimeOffset.UtcNow

let private label strategy position = position |> StockPosition.setLabel "strategy" strategy now

let private quote (ticker: string) price =
    ticker,
    {
        symbol = Ticker ticker
        bidPrice = price
        bidSize = 0m
        askPrice = price
        askSize = 0m
        lastPrice = price
        closePrice = price
        lastSize = 0m
        mark = price
        exchange = ""
        exchangeName = ""
        volatility = 0m
        regularMarketLastPrice = price
    }

let private positions =
    [|
        // 5 of 10 shares already sold
        StockPosition.openLong (Ticker "AAA") now
        |> StockPosition.buy 10m 100m now
        |> StockPosition.sell 5m 120m now
        |> StockPosition.setStop (Some 90m) now
        |> label "swing"

        StockPosition.openLong (Ticker "BBB") now |> StockPosition.buy 2m 50m now |> label "longterm"

        StockPosition.openShort (Ticker "CCC") now |> StockPosition.sell 4m 20m now |> label "swing"

        StockPosition.openLong (Ticker "DDD") now |> StockPosition.buy 1m 10m now
    |]
    |> Array.map StockPositionWithCalculations

let private entries connected =
    let account = BrokerageAccount()
    account.Connected <- connected
    account.Equity <- Some 1000m
    account.CashBalance <- Some 200m
    {
        current = positions
        violations = [||]
        brokerageAccount = account
        prices = Map.ofList [quote "AAA" 130m; quote "BBB" 60m; quote "CCC" 15m]
        dailyBalances = []
    }

let private group name (overview: McpAccountSummary) =
    overview.Strategies |> List.find (fun s -> s.Strategy = name)

[<Fact>]
let ``Totals match dashboard formulas`` () =
    let overview = entries true |> AccountSummary.create false 300m

    overview.Equity |> should equal (Some 1000m)
    overview.AdjustedEquity |> should equal (Some 700m)
    overview.Cash |> should equal (Some 200m)
    overview.LongPositions |> should equal 3
    overview.ShortPositions |> should equal 1
    overview.LongInvested |> should equal 610m

    // AAA: 5 * 30 + 100 realized, BBB: 2 * 10, CCC: short 4 * 5, DDD has no quote
    overview.Profit |> should equal (Some 290m)
    overview.TickersWithoutQuote |> should equal ["DDD"]

[<Fact>]
let ``Strategies are grouped like on the dashboard`` () =
    let overview = entries true |> AccountSummary.create false 0m

    (overview |> group "allbutlongterm").Positions |> should equal 3
    (overview |> group "long").Positions |> should equal 2
    (overview |> group "short").Positions |> should equal 1
    (overview |> group "longterm").Profit |> should equal (Some 20m)
    (overview |> group "none").Positions |> should equal 1

    let swing = overview |> group "swing"
    swing.Profit |> should equal (Some 270m)
    swing.Invested |> should equal 500m
    swing.Risked |> should equal 50m
    swing.GainPct |> should equal (Some (270m / 1080m))

[<Fact>]
let ``Brokerage values are not available when disconnected`` () =
    let overview = entries false |> AccountSummary.create false 300m

    overview.BrokerageConnected |> should equal false
    overview.Equity |> should equal None
    overview.AdjustedEquity |> should equal None
    overview.Cash |> should equal None
    overview.Profit |> should equal None
    overview.LongInvested |> should equal 610m
