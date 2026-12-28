namespace web.Mcp

open System.ComponentModel
open System.Runtime.InteropServices
open System.Threading.Tasks
open Microsoft.AspNetCore.Http
open ModelContextProtocol
open ModelContextProtocol.Server
open core.fs
open core.fs.Mcp
open web.Utils

module McpInstructions =

    /// sent to the clients when they connect, covers what is not specific to a single tool
    [<Literal>]
    let Text = """Nightingale Trading is the user's stock and option trading journal. All tools are read-only and return only the signed-in user's data.

Choosing a tool:
- For the overall picture (equity, cash, unrealized profit, exposure by strategy) start with get_account_summary.
- A position is a whole trade from open to close, use positions to evaluate trades and performance. Transactions are the individual fills, dividends and fees within them.
- Stocks and options are separate. For everything the user has in a ticker, check both.
- Position tools return only open positions by default, pass status "closed" or "all" for past trades.

Conventions:
- Position and transaction results are pages, most recent first. If total is larger than the number of items, get the remaining pages before calculating totals or statistics.
- Percentages are fractions (0.05 is 5%). Dates are yyyy-MM-dd.
- Short stock positions have positionType "Short". RR is profit divided by the risked amount.
- A missing value means that it is not known or does not apply, do not treat it as zero.
- Account summary and price bars come from the brokerage. If they fail or brokerageConnected is false, ask the user to reconnect the brokerage on their profile page.
- Positions are entered into the journal, they can differ from what the brokerage holds."""

/// Describes the tools to the clients, the work is done by the handler
[<McpServerToolType>]
type McpTools(handler: McpHandler, httpContextAccessor: IHttpContextAccessor) =

    let userId () = httpContextAccessor.HttpContext.User.Identifier()

    let orFail (response: Task<Result<'T, ServiceError>>) = task {
        match! response with
        | Ok value -> return value
        | Error error -> return raise (McpException error.Message)
    }

    let filter ticker startDate endDate offset limit =
        { Ticker = ticker; StartDate = startDate; EndDate = endDate; Offset = offset; Limit = limit }

    [<McpServerTool(Name = "get_alerts", Title = "Get active alerts", ReadOnly = true)>]
    [<Description("Get all active monitoring alerts shown on the dashboard, including ticker, group, description, watched and triggered values, trigger time, sentiment and source lists. ValueFormat describes how to interpret the values; Percentage values are fractions. Does not include saved price-alert rules or past triggers.")>]
    member _.GetAlerts() : Task<McpAlert list> =
        handler.Handle { GetAlerts.UserId = userId () }
        |> orFail

    [<McpServerTool(Name = "get_stock_positions", Title = "Get stock positions", ReadOnly = true)>]
    [<Description("Get user's stock positions, one entry per position, with cost, realized profit, risk, return, strategy and grade. Percentages are fractions, 0.05 is 5%. Use get_account_summary for unrealized profit.")>]
    member _.GetStockPositions(
        [<Description("open (default), closed, or all"); Optional; DefaultParameterValue("open")>] status: string,
        [<Description("Only this ticker"); Optional; DefaultParameterValue(null: string)>] ticker: string,
        [<Description("Only positions with this strategy label"); Optional; DefaultParameterValue(null: string)>] strategy: string,
        [<Description("yyyy-MM-dd, inclusive. Compared to the close date of closed positions and open date of open positions"); Optional; DefaultParameterValue(null: string)>] startDate: string,
        [<Description("yyyy-MM-dd, inclusive"); Optional; DefaultParameterValue(null: string)>] endDate: string,
        [<Description("Number of entries to skip"); Optional; DefaultParameterValue(0)>] offset: int,
        [<Description("Maximum number of entries to return, up to 200"); Optional; DefaultParameterValue(50)>] limit: int)
        : Task<McpPage<McpStockPosition>> =
        handler.Handle {
            GetStockPositions.UserId = userId ()
            Status = status
            Strategy = strategy
            Filter = filter ticker startDate endDate offset limit
        }
        |> orFail

    [<McpServerTool(Name = "get_option_positions", Title = "Get option positions", ReadOnly = true)>]
    [<Description("Get user's option positions, one entry per position, with contracts, cost and risk. Profit is only available for closed positions. Cost, spread, risk and profit are not multiplied by 100 (contract size), gainPct is a fraction.")>]
    member _.GetOptionPositions(
        [<Description("open (default), closed, pending, or all"); Optional; DefaultParameterValue("open")>] status: string,
        [<Description("Only this underlying ticker"); Optional; DefaultParameterValue(null: string)>] ticker: string,
        [<Description("yyyy-MM-dd, inclusive. Compared to the close date of closed positions and open date of open positions"); Optional; DefaultParameterValue(null: string)>] startDate: string,
        [<Description("yyyy-MM-dd, inclusive"); Optional; DefaultParameterValue(null: string)>] endDate: string,
        [<Description("Number of entries to skip"); Optional; DefaultParameterValue(0)>] offset: int,
        [<Description("Maximum number of entries to return, up to 200"); Optional; DefaultParameterValue(50)>] limit: int)
        : Task<McpPage<McpOptionPosition>> =
        handler.Handle {
            GetOptionPositions.UserId = userId ()
            Status = status
            Filter = filter ticker startDate endDate offset limit
        }
        |> orFail

    [<McpServerTool(Name = "get_stock_transactions", Title = "Get stock transactions", ReadOnly = true)>]
    [<Description("Get user's stock buys, sells, dividends and fees, most recent first. Dividends and fees have netAmount instead of quantity and price.")>]
    member _.GetStockTransactions(
        [<Description("Only this ticker"); Optional; DefaultParameterValue(null: string)>] ticker: string,
        [<Description("yyyy-MM-dd, inclusive"); Optional; DefaultParameterValue(null: string)>] startDate: string,
        [<Description("yyyy-MM-dd, inclusive"); Optional; DefaultParameterValue(null: string)>] endDate: string,
        [<Description("Number of entries to skip"); Optional; DefaultParameterValue(0)>] offset: int,
        [<Description("Maximum number of entries to return, up to 200"); Optional; DefaultParameterValue(50)>] limit: int)
        : Task<McpPage<McpStockTransaction>> =
        handler.Handle {
            GetStockTransactions.UserId = userId ()
            Filter = filter ticker startDate endDate offset limit
        }
        |> orFail

    [<McpServerTool(Name = "get_option_transactions", Title = "Get option transactions", ReadOnly = true)>]
    [<Description("Get user's option fills, most recent first. Premium is per share. Expirations and assignments are not included.")>]
    member _.GetOptionTransactions(
        [<Description("Only this underlying ticker"); Optional; DefaultParameterValue(null: string)>] ticker: string,
        [<Description("yyyy-MM-dd, inclusive"); Optional; DefaultParameterValue(null: string)>] startDate: string,
        [<Description("yyyy-MM-dd, inclusive"); Optional; DefaultParameterValue(null: string)>] endDate: string,
        [<Description("Number of entries to skip"); Optional; DefaultParameterValue(0)>] offset: int,
        [<Description("Maximum number of entries to return, up to 200"); Optional; DefaultParameterValue(50)>] limit: int)
        : Task<McpPage<McpOptionTransaction>> =
        handler.Handle {
            GetOptionTransactions.UserId = userId ()
            Filter = filter ticker startDate endDate offset limit
        }
        |> orFail

    [<McpServerTool(Name = "get_price_bars", Title = "Get price bars", ReadOnly = true)>]
    [<Description("Get open, high, low, close and volume price bars for a ticker, oldest first. Defaults to the last 6 months of daily bars, returns 500 bars at most.")>]
    member _.GetPriceBars(
        [<Description("Stock ticker")>] ticker: string,
        [<Description("yyyy-MM-dd, defaults to 6 months before the end date"); Optional; DefaultParameterValue(null: string)>] startDate: string,
        [<Description("yyyy-MM-dd, inclusive, defaults to today"); Optional; DefaultParameterValue(null: string)>] endDate: string,
        [<Description("daily (default), weekly, or monthly"); Optional; DefaultParameterValue("daily")>] frequency: string)
        : Task<McpPriceBars> =
        handler.Handle {
            GetPriceBars.UserId = userId ()
            Ticker = ticker
            StartDate = startDate
            EndDate = endDate
            Frequency = frequency
        }
        |> orFail

    [<McpServerTool(Name = "get_account_summary", Title = "Get account summary", ReadOnly = true)>]
    [<Description("Get user's account equity, cash, profit of open positions, and the breakdown of open stock positions by strategy. adjustedEquity is equity without the cash transferred in. The strategies allbutlongterm, long and short are groups that overlap with the rest. Equity, cash and profit are null when brokerage is not connected. Profit of tickersWithoutQuote is counted as zero.")>]
    member _.GetAccountSummary(
        [<Description("Include the past year of daily cash and equity balances"); Optional; DefaultParameterValue(false)>] includeDailyBalances: bool)
        : Task<McpAccountSummary> =
        handler.Handle {
            GetAccountSummary.UserId = userId ()
            IncludeDailyBalances = includeDailyBalances
        }
        |> orFail
