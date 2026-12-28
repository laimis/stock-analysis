namespace core.fs.Mcp

open System
open System.Globalization
open core.Shared
open core.fs
open core.fs.Accounts
open core.fs.Adapters.Stocks
open core.fs.Adapters.Storage
open core.fs.Alerts
open core.fs.Options
open core.fs.Portfolio
open core.fs.Services
open core.fs.Stocks

/// values are as they were sent by the client, blank means not specified
type McpListFilter =
    {
        Ticker: string
        StartDate: string
        EndDate: string
        Offset: int
        Limit: int
    }

type GetStockPositions =
    {
        UserId: UserId
        Status: string
        Strategy: string
        Filter: McpListFilter
    }

type GetOptionPositions =
    {
        UserId: UserId
        Status: string
        Filter: McpListFilter
    }

type GetStockTransactions = { UserId: UserId; Filter: McpListFilter }

type GetOptionTransactions = { UserId: UserId; Filter: McpListFilter }

type GetPriceBars =
    {
        UserId: UserId
        Ticker: string
        StartDate: string
        EndDate: string
        Frequency: string
    }

type GetAccountSummary =
    {
        UserId: UserId
        IncludeDailyBalances: bool
    }

type GetAlerts = { UserId: UserId }

module private McpInputs =

    let fail message = message |> ServiceError |> Error

    let notBlank (value: string) =
        if String.IsNullOrWhiteSpace value then None else Some(value.Trim())

    let date name value =
        match notBlank value with
        | None -> Ok None
        | Some v ->
            match DateTimeOffset.TryParseExact(v, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal) with
            | true, parsed -> parsed |> Some |> Ok
            | _ -> fail $"{name} has to be in yyyy-MM-dd format"

    let dateRange startDate endDate =
        date "startDate" startDate
        |> Result.bind (fun startDate ->
            date "endDate" endDate
            |> Result.bind (fun endDate ->
                match startDate, endDate with
                | Some s, Some e when s > e -> fail "startDate has to be before endDate"
                | _ -> Ok(startDate, endDate)))

    let status allowed value =
        match value |> notBlank |> Option.map _.ToLowerInvariant() |> Option.defaultValue "open" with
        | "all" -> Ok(fun _ -> true)
        | x when allowed |> List.contains x -> Ok(fun actual -> actual = x)
        | _ ->
            let options = allowed @ ["all"] |> String.concat ", "
            fail $"status has to be one of: {options}"

    let frequency value =
        match value |> notBlank |> Option.defaultValue "daily" |> _.ToLowerInvariant() with
        | "daily" -> Ok Daily
        | "weekly" -> Ok Weekly
        | "monthly" -> Ok Monthly
        | _ -> fail "frequency has to be one of: daily, weekly, monthly"

    /// returns function that selects requested page of the items, ticker and date are used to match an item to the filter
    let list (filter: McpListFilter) (ticker: 'T -> string) (date: 'T -> string option) =
        dateRange filter.StartDate filter.EndDate
        |> Result.bind (fun (startDate, endDate) ->
            match filter.Offset >= 0 && filter.Limit >= 1 && filter.Limit <= 200 with
            | false -> fail "offset can't be negative and limit has to be between 1 and 200"
            | true ->
                let requestedTicker = filter.Ticker |> notBlank |> Option.map _.ToUpper()
                // dates are yyyy-MM-dd strings, comparing them as such keeps the range inclusive
                let startDate = startDate |> Option.map _.ToString("yyyy-MM-dd")
                let endDate = endDate |> Option.map _.ToString("yyyy-MM-dd")

                let matches item =
                    let inRange (value: string) =
                        startDate |> Option.forall (fun s -> String.CompareOrdinal(value, s) >= 0)
                        && endDate |> Option.forall (fun e -> String.CompareOrdinal(value, e) <= 0)

                    requestedTicker |> Option.forall (fun t -> ticker item = t)
                    && date item |> Option.forall inRange

                Ok(List.filter matches >> McpMapping.toPage filter.Offset filter.Limit))

/// Everything that is available over the MCP endpoint
type McpHandler(accounts: IAccountStorage, portfolio: IPortfolioStorage, stockPositions: StockPositionHandler, stocks: StocksHandler, alerts: Handler) =

    let maxBars = 500

    let withUser userId (action: User -> System.Threading.Tasks.Task<Result<'T, ServiceError>>) = task {
        let! user = accounts.GetUser userId
        match user with
        | None -> return "User not found" |> ServiceError |> Error
        | Some user -> return! action user
    }

    interface IApplicationService

    member _.Handle(query: GetAlerts) =
        withUser query.UserId (fun _ -> task {
            return
                alerts.Handle({ QueryAlerts.UserId = query.UserId }).alerts
                |> List.map McpMapping.toAlert
                |> Ok
        })

    member _.Handle(query: GetStockPositions) =
        withUser query.UserId (fun _ -> task {
            let strategy = McpInputs.notBlank query.Strategy
            let status = McpInputs.status ["open"; "closed"] query.Status
            let date (p: McpStockPosition) = p.Closed |> Option.defaultValue p.Opened
            let list = McpInputs.list query.Filter (fun (p: McpStockPosition) -> p.Ticker) (date >> Some)

            match status, list with
            | Error error, _ | _, Error error -> return Error error
            | Ok hasStatus, Ok list ->
                let! positions = portfolio.GetStockPositions query.UserId

                return
                    positions
                    |> Seq.map StockPositionWithCalculations
                    |> Seq.sortBy (fun p -> p.Closed |> Option.defaultValue p.Opened)
                    |> Seq.map McpMapping.toStockPosition
                    |> Seq.filter (fun p -> hasStatus p.Status && (strategy.IsNone || p.Strategy = strategy))
                    |> Seq.toList
                    |> List.rev
                    |> list
                    |> Ok
        })

    member _.Handle(query: GetOptionPositions) =
        withUser query.UserId (fun _ -> task {
            let status = McpInputs.status ["open"; "closed"; "pending"] query.Status
            let date (p: McpOptionPosition) = p.Closed |> Option.orElse p.Opened
            let list = McpInputs.list query.Filter (fun (p: McpOptionPosition) -> p.Ticker) date

            match status, list with
            | Error error, _ | _, Error error -> return Error error
            | Ok hasStatus, Ok list ->
                let! positions = portfolio.GetOptionPositions query.UserId

                return
                    positions
                    |> Seq.filter (fun p -> not p.IsPendingClosed)
                    |> Seq.map (fun p -> OptionPositionView(p, None) |> McpMapping.toOptionPosition)
                    |> Seq.filter (fun p -> hasStatus p.Status)
                    |> Seq.sortByDescending date
                    |> Seq.toList
                    |> list
                    |> Ok
        })

    member _.Handle(query: GetStockTransactions) =
        withUser query.UserId (fun _ -> task {
            match McpInputs.list query.Filter (fun (t: McpStockTransaction) -> t.Ticker) (fun t -> Some t.Date) with
            | Error error -> return Error error
            | Ok list ->
                let! positions = portfolio.GetStockPositions query.UserId

                return
                    CSVExport.stockTransactionRecords positions None
                    |> Seq.map McpMapping.toStockTransaction
                    |> Seq.toList
                    |> List.rev
                    |> list
                    |> Ok
        })

    member _.Handle(query: GetOptionTransactions) =
        withUser query.UserId (fun _ -> task {
            match McpInputs.list query.Filter (fun (t: McpOptionTransaction) -> t.Ticker) (fun t -> Some t.Filled) with
            | Error error -> return Error error
            | Ok list ->
                let! positions = portfolio.GetOptionPositions query.UserId

                return
                    CSVExport.optionRecords positions
                    |> Seq.map McpMapping.toOptionTransaction
                    |> Seq.toList
                    |> List.rev
                    |> list
                    |> Ok
        })

    member _.Handle(query: GetPriceBars) = task {
        let range = McpInputs.dateRange query.StartDate query.EndDate

        match McpInputs.notBlank query.Ticker, range, McpInputs.frequency query.Frequency with
        | None, _, _ -> return McpInputs.fail "ticker is required"
        | _, Error error, _ | _, _, Error error -> return Error error
        | Some ticker, Ok(startDate, endDate), Ok frequency ->
            let endDate = endDate |> Option.defaultValue DateTimeOffset.UtcNow
            let startDate = startDate |> Option.defaultValue (endDate.AddMonths -6)

            match startDate > endDate with
            | true -> return McpInputs.fail "startDate has to be before endDate"
            | false ->
                let ticker = Ticker ticker
                let! prices =
                    stocks.Handle {
                        PricesQuery.UserId = query.UserId
                        Ticker = ticker
                        Start = Some startDate
                        End = Some endDate
                        Frequency = frequency
                    }

                return prices |> Result.map (fun p -> p.Prices |> McpMapping.toPriceBars ticker.Value frequency maxBars)
    }

    member _.Handle(query: GetAccountSummary) =
        withUser query.UserId (fun user -> task {
            let! entries = stockPositions.Handle { QueryTradingEntries.UserId = query.UserId }

            return entries |> Result.map (AccountSummary.create query.IncludeDailyBalances user.State.CashTransferred)
        })
