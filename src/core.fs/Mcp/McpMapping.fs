module core.fs.Mcp.McpMapping

open System
open core.fs.Accounts
open core.fs.Adapters.Stocks
open core.fs.Alerts
open core.fs.Options
open core.fs.Portfolio
open core.fs.Services
open core.fs.Stocks

let private date (value: DateTimeOffset) = value.ToString "yyyy-MM-dd"

let toPage offset limit (items: 'T list) =
    {
        Total = items.Length
        Offset = offset
        Items = items |> List.skip (min offset items.Length) |> List.truncate limit
    }

let toAlert (alert: TriggeredAlert) : McpAlert =
    {
        Identifier = alert.identifier
        Ticker = alert.ticker.Value
        Description = alert.description
        WatchedValue = alert.watchedValue
        TriggeredValue = alert.triggeredValue
        When = alert.``when``
        SourceLists = alert.sourceLists
        AlertType = alert.alertType.ToString()
        ValueFormat = alert.valueFormat.ToString()
    }

let toStockPosition (p: StockPositionWithCalculations) : McpStockPosition =
    let decimalLabel name =
        p.TryGetLabelValue name
        |> Option.bind (fun value ->
            match Decimal.TryParse value with
            | true, parsed -> Some parsed
            | _ -> None)
    {
        Ticker = p.Ticker.Value
        Status = if p.IsClosed then "closed" else "open"
        PositionType = p.StockPositionType
        NumberOfShares = if p.IsClosed then p.CompletedPositionShares else p.NumberOfShares
        Opened = date p.Opened
        Closed = p.Closed |> Option.map date
        DaysHeld = p.DaysHeld
        AverageCostPerShare = p.AverageCostPerShare
        LastSellCostPerShare = p.ClosePrice
        AverageBuyCostPerShare = p.AverageBuyCostPerShare
        AverageSaleCostPerShare = p.AverageSaleCostPerShare
        CompletedPositionCostPerShare = p.CompletedPositionCostPerShare
        StopPrice = p.StopPrice
        Cost = p.Cost
        RealizedProfit = p.Profit
        ReturnPct = p.GainPct
        RR = p.RR
        InitialRiskedAmount = p.InitialRiskedAmount
        RiskAmount = p.RiskedAmount
        MaxDrawdown = decimalLabel "mae"
        MaxGain = decimalLabel "mfe"
        MaxDrawdownFirst10Bars = decimalLabel "mae10"
        MaxGainFirst10Bars = decimalLabel "mfe10"
        Strategy = p.TryGetLabelValue "strategy"
        Grade = p.Grade |> Option.map _.Value
        EntryNote = p.Notes |> List.tryHead |> Option.map _.content
        GradeNote = p.GradeNote
        LastTransactionDate = p.LastTransaction |> Option.map date
    }

let private toOptionContract (c: OptionContractView) : McpOptionContract =
    {
        Side = if c.IsShort then "short" else "long"
        Quantity = c.Quantity
        OptionType = c.OptionType.ToString()
        Strike = c.StrikePrice
        Expiration = c.Expiration.ToDateTimeOffset() |> date
    }

let toOptionPosition (p: OptionPositionView) : McpOptionPosition =
    // naked short calls have unbounded risk
    let risked = if p.Risked = Decimal.MaxValue then None else Some p.Risked

    // open positions are not priced, so there is no profit to report for them
    let whenClosed value = if p.IsClosed then Some value else None
    {
        Ticker = p.UnderlyingTicker.Value
        Status =
            if p.IsClosed then "closed"
            elif p.IsOpen then "open"
            else "pending"
        Strategy = p.Labels |> Array.tryFind (fun l -> l.Key = "strategy") |> Option.map _.Value
        Contracts = (if p.IsClosed then p.ClosedContracts else p.Contracts) |> List.map toOptionContract
        Opened = p.Opened |> Option.map date
        Closed = p.Closed |> Option.map date
        DaysHeld = p.DaysHeld
        Cost = p.Cost
        ClosingCost = p.ClosingCost
        Spread = p.Spread
        Risked = risked
        Profit = whenClosed p.Profit
        GainPct = risked |> Option.bind (fun _ -> whenClosed p.GainPct)
        Notes = p.Notes |> List.map _.content
    }

let toStockTransaction (t: CSVExport.StockTransactionRecord) : McpStockTransaction =
    {
        Ticker = t.Symbol
        Side = t.Side.ToLowerInvariant()
        Quantity = t.FillPrice |> Option.map (fun _ -> t.Quantity)
        Price = t.FillPrice
        NetAmount = if t.FillPrice.IsNone then Some t.Quantity else None
        Date = date t.ClosingTime
    }

let toOptionTransaction (t: CSVExport.OptionRecord) : McpOptionTransaction =
    {
        Ticker = t.Ticker
        Type = t.Type
        Strike = t.Strike
        OptionType = t.OptionType
        Expiration = t.Expiration
        Quantity = t.Amount
        Premium = t.Premium
        Filled = t.Filled
    }

let toPriceBars (ticker: string) (frequency: PriceFrequency) limit (bars: PriceBar array) : McpPriceBars =
    {
        Ticker = ticker
        Frequency = frequency.ToString()
        Truncated = bars.Length > limit
        Bars =
            bars
            |> Array.skip (max 0 (bars.Length - limit))
            |> Array.map (fun b ->
                { Date = b.DateStr; Open = b.Open; High = b.High; Low = b.Low; Close = b.Close; Volume = b.Volume })
            |> Array.toList
    }
