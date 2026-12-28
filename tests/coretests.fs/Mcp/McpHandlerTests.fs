module coretests.fs.Mcp.McpHandlerTests

open System
open System.Threading.Tasks
open FsUnit
open Moq
open Xunit
open core.Shared
open core.fs
open core.fs.Accounts
open core.fs.Adapters.Brokerage
open core.fs.Adapters.CSV
open core.fs.Adapters.Email
open core.fs.Adapters.Logging
open core.fs.Adapters.SEC
open core.fs.Adapters.SMS
open core.fs.Adapters.Stocks
open core.fs.Adapters.Storage
open core.fs.Alerts
open core.fs.Alerts.MonitoringServices
open core.fs.Mcp
open core.fs.Options
open core.fs.Portfolio
open core.fs.Stocks

let private userId = UserId(Guid.NewGuid())

let private date (value: string) = DateTimeOffset.Parse(value + "T00:00:00Z")

let private stockPositions =
    [
        StockPosition.openLong (Ticker "AAA") (date "2024-01-02")
        |> StockPosition.buy 10m 100m (date "2024-01-02")
        |> StockPosition.setStop (Some 90m) (date "2024-01-02")
        |> StockPosition.setLabel "strategy" "swing" (date "2024-01-02")
        |> StockPosition.setLabel "mae" "-0.05" (date "2024-01-02")
        |> StockPosition.sell 10m 110m (date "2024-02-01")

        StockPosition.openLong (Ticker "BBB") (date "2024-01-10")
        |> StockPosition.buy 2m 50m (date "2024-01-10")
        |> StockPosition.processDividend "dividend" (date "2024-03-01") "dividend" 1.25m

        StockPosition.openShort (Ticker "CCC") (date "2024-01-20")
        |> StockPosition.sell 4m 20m (date "2024-01-20")
        |> StockPosition.setLabel "strategy" "swing" (date "2024-01-20")
    ]

let private expiration = OptionExpiration.create "2024-06-21"

let private optionPositions =
    [
        OptionPosition.``open`` (Ticker "AAA") (date "2024-01-02")
        |> OptionPosition.buyToOpen expiration 120m OptionType.Put 1 6m (date "2024-01-02")
        |> OptionPosition.sellToClose expiration 120m OptionType.Put 1 8m (date "2024-01-05")

        OptionPosition.``open`` (Ticker "BBB") (date "2024-01-03")
        |> OptionPosition.sellToOpen expiration 60m OptionType.Call 1 2m (date "2024-01-03")
    ]

let private bars =
    [| 0..599 |]
    |> Array.map (fun i -> PriceBar((date "2022-01-01").AddDays(float i), 10m, 12m, 9m, 11m, 100L))

let private createHandlerWithAlerts (user: User option) (container: StockAlertContainer) =
    let accounts = Mock<IAccountStorage>()
    accounts.Setup(fun x -> x.GetUser(It.IsAny<UserId>())).Returns(Task.FromResult user) |> ignore

    let portfolio = Mock<IPortfolioStorage>()
    portfolio.Setup(fun x -> x.GetStockPositions userId).Returns(Task.FromResult(stockPositions |> List.toSeq)) |> ignore
    portfolio.Setup(fun x -> x.GetOptionPositions userId).Returns(Task.FromResult(optionPositions |> List.toSeq)) |> ignore

    let brokerage = Mock<IBrokerage>()
    brokerage.SetReturnsDefault(Task.FromResult<Result<PriceBars, ServiceError>>(Ok(PriceBars bars)))

    let stockPositionHandler =
        StockPositionHandler(
            accounts.Object, brokerage.Object, Mock.Of<ICSVWriter>(), portfolio.Object,
            Mock.Of<IMarketHours>(), Mock.Of<ICSVParser>(), Mock.Of<ILogger>())

    let stocksHandler = StocksHandler(accounts.Object, brokerage.Object, Mock.Of<ISECFilings>())

    let alertEmailService =
        AlertEmailService(
            accounts.Object, Mock.Of<IBlobStorage>(), container, Mock.Of<IEmailService>(),
            Mock.Of<ILogger>(), Mock.Of<IMarketHours>())
    let alertsHandler = Handler(container, Mock.Of<ISMSClient>(), alertEmailService, Mock.Of<ILogger>(), accounts.Object)

    McpHandler(accounts.Object, portfolio.Object, stockPositionHandler, stocksHandler, alertsHandler)

let private createHandler user = createHandlerWithAlerts user (StockAlertContainer())
let private handler = User.Create("user@example.com", "first", "last") |> Some |> createHandler

let private noFilter = { Ticker = null; StartDate = null; EndDate = null; Offset = 0; Limit = 50 }

let private getStockPositions = { GetStockPositions.UserId = userId; Status = null; Strategy = null; Filter = noFilter }

let private getOptionPositions = { GetOptionPositions.UserId = userId; Status = null; Filter = noFilter }

let private getPriceBars = { GetPriceBars.UserId = userId; Ticker = "aaa"; StartDate = null; EndDate = null; Frequency = null }

let private ok (result: Result<'T, ServiceError>) =
    match result with
    | Ok value -> value
    | Error error -> failwith error.Message

let private assertError (expected: string) (result: Result<'T, ServiceError>) =
    match result with
    | Ok _ -> failwith $"Expected error: {expected}"
    | Error error -> Assert.Contains(expected, error.Message)

let private stockTickers query = task {
    let! result = handler.Handle(query: GetStockPositions)
    return (ok result).Items |> List.map _.Ticker
}

[<Fact>]
let ``Active alerts match the dashboard and are isolated by user`` () = task {
    let container = StockAlertContainer()
    let whenTriggered = date "2024-01-02"
    let alert =
        { TriggeredAlert.StopPriceAlert (Ticker "BBB") 100m 105m whenTriggered userId with
            identifier = "Example"
            description = "Example description"
            sourceLists = ["Watchlist"; "Portfolio"]
            alertType = SentimentType.Positive
            valueFormat = ValueFormat.Percentage }
    container.Register alert
    container.Register (TriggeredAlert.StopPriceAlert (Ticker "AAA") 10m 9m whenTriggered userId)
    container.Register (TriggeredAlert.StopPriceAlert (Ticker "OTHER") 1m 2m whenTriggered (UserId(Guid.NewGuid())))

    let handler = createHandlerWithAlerts (Some(User.Create("user@example.com", "first", "last"))) container
    let! result = handler.Handle { GetAlerts.UserId = userId }
    let alerts = ok result

    alerts |> List.map _.Ticker |> should equal ["AAA"; "BBB"]
    let actual = alerts |> List.last
    actual.Identifier |> should equal "Example"
    actual.Description |> should equal "Example description"
    actual.WatchedValue |> should equal 105m
    actual.TriggeredValue |> should equal 100m
    actual.When |> should equal whenTriggered
    actual.SourceLists |> should equal ["Watchlist"; "Portfolio"]
    actual.AlertType |> should equal "Positive"
    actual.ValueFormat |> should equal "Percentage"
}

[<Fact>]
let ``No active alerts returns an empty list`` () = task {
    let! result = handler.Handle { GetAlerts.UserId = userId }
    (ok result).IsEmpty |> should equal true
}

[<Fact>]
let ``Stock positions default to open, most recent first`` () = task {
    let! tickers = stockTickers getStockPositions
    tickers |> should equal ["CCC"; "BBB"]
}

[<Fact>]
let ``Stock positions are filtered`` () = task {
    let! all = stockTickers { getStockPositions with Status = "ALL" }
    let! closed = stockTickers { getStockPositions with Status = "closed" }
    let! swing = stockTickers { getStockPositions with Strategy = "swing" }
    let! ticker = stockTickers { getStockPositions with Filter = { noFilter with Ticker = " bbb " } }

    all |> should equal ["AAA"; "CCC"; "BBB"]
    closed |> should equal ["AAA"]
    swing |> should equal ["CCC"]
    ticker |> should equal ["BBB"]
}

[<Fact>]
let ``Date range is inclusive, and uses close date for closed positions`` () = task {
    let range startDate endDate =
        stockTickers { getStockPositions with Status = "all"; Filter = { noFilter with StartDate = startDate; EndDate = endDate } }

    let! closeDate = range "2024-02-01" "2024-02-01"
    let! openDates = range "2024-01-10" "2024-01-20"

    closeDate |> should equal ["AAA"]
    openDates |> should equal ["CCC"; "BBB"]
}

[<Fact>]
let ``Pages report the total`` () = task {
    let page offset limit = handler.Handle { getStockPositions with Status = "all"; Filter = { noFilter with Offset = offset; Limit = limit } }

    let! second = page 1 1
    let! pastTheEnd = page 10 1

    (ok second).Total |> should equal 3
    (ok second).Items |> List.map _.Ticker |> should equal ["CCC"]
    (ok pastTheEnd).Total |> should equal 3
    (ok pastTheEnd).Items.IsEmpty |> should equal true
}

[<Fact>]
let ``Stock position values`` () = task {
    let! result = handler.Handle { getStockPositions with Status = "closed" }
    let position = (ok result).Items |> List.exactlyOne

    position.Status |> should equal "closed"
    position.PositionType |> should equal "Long"
    position.NumberOfShares |> should equal 10m
    position.Opened |> should equal "2024-01-02"
    position.Closed |> should equal (Some "2024-02-01")
    position.RealizedProfit |> should equal 100m
    position.ReturnPct |> should equal (Some 0.1m)
    position.LastSellCostPerShare |> should equal (Some 110m)
    position.Strategy |> should equal (Some "swing")
    position.MaxDrawdown |> should equal (Some -0.05m)
    position.MaxGain |> should equal None
}

[<Fact>]
let ``Closed option position has profit`` () = task {
    let! result = handler.Handle { getOptionPositions with Status = "closed" }
    let position = (ok result).Items |> List.exactlyOne

    position.Ticker |> should equal "AAA"
    position.Closed |> should equal (Some "2024-01-05")
    position.Profit |> should equal (Some 2m)
    position.Contracts |> List.map _.Strike |> should equal [120m]
    position.Contracts |> List.map _.OptionType |> should equal ["Put"]
    position.Contracts |> List.map _.Expiration |> should equal ["2024-06-21"]
}

[<Fact>]
let ``Open option position has no profit, and naked call has no risk value`` () = task {
    let! result = handler.Handle getOptionPositions
    let position = (ok result).Items |> List.exactlyOne

    position.Ticker |> should equal "BBB"
    position.Status |> should equal "open"
    position.Profit |> should equal None
    position.GainPct |> should equal None
    position.Risked |> should equal None
    position.Contracts |> List.map _.Side |> should equal ["short"]
}

[<Fact>]
let ``Stock transactions are most recent first, dividends have net amount`` () = task {
    let! result = handler.Handle { GetStockTransactions.UserId = userId; Filter = noFilter }
    let transactions = (ok result).Items

    transactions |> List.map _.Side |> should equal ["dividend"; "sell"; "sell"; "buy"; "buy"]

    let dividend = transactions.Head
    dividend.NetAmount |> should equal (Some 1.25m)
    dividend.Quantity |> should equal None
    dividend.Price |> should equal None

    let sell = transactions[1]
    sell.Ticker |> should equal "AAA"
    sell.Quantity |> should equal (Some 10m)
    sell.Price |> should equal (Some 110m)
    sell.NetAmount |> should equal None
}

[<Fact>]
let ``Option transactions are most recent first`` () = task {
    let! all = handler.Handle { GetOptionTransactions.UserId = userId; Filter = noFilter }
    let! filtered = handler.Handle { GetOptionTransactions.UserId = userId; Filter = { noFilter with Ticker = "BBB" } }

    (ok all).Items |> List.map (fun t -> t.Ticker, t.Type, t.Premium) |> should equal ["AAA", "sell", 8m; "BBB", "sell", 2m; "AAA", "buy", 6m]
    (ok filtered).Items |> List.map _.Ticker |> should equal ["BBB"]
}

[<Fact>]
let ``Price bars keep the most recent when there are too many`` () = task {
    let! result = handler.Handle getPriceBars
    let prices = ok result

    prices.Ticker |> should equal "AAA"
    prices.Frequency |> should equal "Daily"
    prices.Truncated |> should equal true
    prices.Bars.Length |> should equal 500
    (prices.Bars |> List.last).Date |> should equal (bars |> Array.last).DateStr
}

[<Fact>]
let ``Invalid inputs are rejected`` () = task {
    let! status = handler.Handle { getStockPositions with Status = "bogus" }
    let! pendingStock = handler.Handle { getStockPositions with Status = "pending" }
    let! date = handler.Handle { getStockPositions with Filter = { noFilter with StartDate = "1/1/2024" } }
    let! range = handler.Handle { getStockPositions with Filter = { noFilter with StartDate = "2024-02-01"; EndDate = "2024-01-01" } }
    let! offset = handler.Handle { getOptionPositions with Filter = { noFilter with Offset = -1 } }
    let! limit = handler.Handle { GetStockTransactions.UserId = userId; Filter = { noFilter with Limit = 201 } }
    let! ticker = handler.Handle { getPriceBars with Ticker = " " }
    let! frequency = handler.Handle { getPriceBars with Frequency = "hourly" }
    let! future = handler.Handle { getPriceBars with StartDate = "2999-01-01" }

    status |> assertError "status has to be one of: open, closed, all"
    pendingStock |> assertError "status has to be one of"
    date |> assertError "startDate has to be in yyyy-MM-dd format"
    range |> assertError "startDate has to be before endDate"
    offset |> assertError "offset"
    limit |> assertError "limit"
    ticker |> assertError "ticker is required"
    frequency |> assertError "frequency has to be one of"
    future |> assertError "startDate has to be before endDate"
}

[<Fact>]
let ``User has to exist`` () = task {
    let handler = createHandler None

    let! stockPositions = handler.Handle getStockPositions
    let! optionPositions = handler.Handle getOptionPositions
    let! stockTransactions = handler.Handle { GetStockTransactions.UserId = userId; Filter = noFilter }
    let! optionTransactions = handler.Handle { GetOptionTransactions.UserId = userId; Filter = noFilter }
    let! bars = handler.Handle getPriceBars
    let! summary = handler.Handle { GetAccountSummary.UserId = userId; IncludeDailyBalances = false }
    let! alerts = handler.Handle { GetAlerts.UserId = userId }

    stockPositions |> assertError "User not found"
    optionPositions |> assertError "User not found"
    stockTransactions |> assertError "User not found"
    optionTransactions |> assertError "User not found"
    bars |> assertError "User not found"
    summary |> assertError "User not found"
    alerts |> assertError "User not found"
}
