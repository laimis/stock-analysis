/// Same numbers as the overview tab of the stock dashboard. Values that depend on
/// the brokerage are None when it is not available
module core.fs.Mcp.AccountSummary

open core.fs.Accounts
open core.fs.Portfolio
open core.fs.Stocks

let private strategy (position: StockPositionWithCalculations) =
    position.TryGetLabelValue "strategy" |> Option.defaultValue "none"

let private isLongTerm position =
    let strategy = strategy position
    strategy = "longterm" || strategy = "longterminterest"

let private cost (position: StockPositionWithCalculations) =
    position.AverageCostPerShare * position.NumberOfShares

let private toDailyBalance (balance: AccountBalancesSnapshot) : McpDailyBalance =
    {
        Date = balance.Date
        Cash = balance.Cash
        Equity = balance.Equity
        LongValue = balance.LongValue
        ShortValue = balance.ShortValue
    }

let create includeDailyBalances (cashTransferred: decimal) (entries: TradingEntriesView) : McpAccountSummary =

    let account = entries.brokerageAccount
    let positions = entries.current |> Array.toList

    let profit (position: StockPositionWithCalculations) =
        match entries.prices |> Map.tryFind position.Ticker.Value with
        | Some quote -> (quote.Price - position.AverageCostPerShare) * position.NumberOfShares + position.ProfitWithoutDividendsAndFees
        | None -> 0m

    let whenConnected value = if account.Connected then value else None

    let totalProfit positions = positions |> List.sumBy profit |> Some |> whenConnected

    let toStrategySummary (name, positions: StockPositionWithCalculations list) : McpStrategySummary =
        let profit = totalProfit positions
        let acquiredCost = positions |> List.sumBy _.TotalAcquiredCost
        {
            Strategy = name
            Profit = profit
            Invested = positions |> List.filter (fun p -> p.IsShort |> not) |> List.sumBy cost
            Risked = positions |> List.sumBy (fun p -> p.CostAtRiskBasedOnStopPrice |> Option.defaultValue 0m)
            Positions = positions.Length
            GainPct = profit |> Option.map (fun p -> if acquiredCost = 0m then 0m else p / acquiredCost)
        }

    let longs, shorts = positions |> List.partition (fun p -> p.IsShort |> not)
    let notLongTerm = List.filter (fun p -> p |> isLongTerm |> not)

    let groups =
        [
            "allbutlongterm", positions |> notLongTerm
            "long", longs |> notLongTerm
            "short", shorts |> notLongTerm
            yield! positions |> List.groupBy strategy
        ]

    {
        BrokerageConnected = account.Connected
        Equity = account.Equity |> whenConnected
        AdjustedEquity = account.Equity |> whenConnected |> Option.map (fun equity -> equity - cashTransferred)
        CashTransferred = cashTransferred
        Cash = account.CashBalance |> whenConnected
        Profit = totalProfit positions
        LongPositions = longs.Length
        ShortPositions = shorts.Length
        LongInvested = longs |> List.sumBy cost
        ShortInvested = shorts |> List.sumBy cost
        Strategies = groups |> List.map toStrategySummary
        TickersWithoutQuote =
            positions
            |> List.map _.Ticker.Value
            |> List.filter (fun ticker -> entries.prices |> Map.containsKey ticker |> not)
        DailyBalances =
            match includeDailyBalances with
            | false -> None
            | true -> entries.dailyBalances |> Seq.map toDailyBalance |> Seq.toList |> Some
    }
