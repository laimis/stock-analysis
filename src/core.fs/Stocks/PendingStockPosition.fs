// Ported from the C# core project. Namespace and type names are kept as-is because stored
// event JSON references them via "$type" (see storage.shared EventTypeBinder).
namespace core.Stocks

open System
open System.Collections.Generic
open core.Shared

// legacy: superseded by PendingStockPositionCreatedWithStrategy
type PendingStockPositionCreated(id, aggregateId, ``when``, userId: Guid, ticker: string, price: decimal, numberOfShares: decimal, stopPrice: Nullable<decimal>, notes: string) =
    inherit AggregateEvent(id, aggregateId, ``when``)
    member _.UserId = userId
    member _.Ticker = ticker
    member _.Price = price
    member _.NumberOfShares = numberOfShares
    member _.StopPrice = stopPrice
    member _.Notes = notes

// legacy: superseded by PendingStockPositionCreatedWithStrategyAndSizeStop
type PendingStockPositionCreatedWithStrategy(id, aggregateId, ``when``, notes: string, numberOfShares: decimal, price: decimal, stopPrice: Nullable<decimal>, strategy: string, ticker: string, userId: Guid) =
    inherit AggregateEvent(id, aggregateId, ``when``)
    member _.UserId = userId
    member _.Ticker = ticker
    member _.Price = price
    member _.NumberOfShares = numberOfShares
    member _.StopPrice = stopPrice
    member _.Notes = notes
    member _.Strategy = strategy

type PendingStockPositionCreatedWithStrategyAndSizeStop(id, aggregateId, ``when``, notes: string, numberOfShares: decimal, price: decimal, stopPrice: Nullable<decimal>, sizeStopPrice: Nullable<decimal>, strategy: string, ticker: string, userId: Guid) =
    inherit AggregateEvent(id, aggregateId, ``when``)
    member _.UserId = userId
    member _.Ticker = ticker
    member _.Price = price
    member _.NumberOfShares = numberOfShares
    member _.StopPrice = stopPrice
    member _.SizeStopPrice = sizeStopPrice
    member _.Notes = notes
    member _.Strategy = strategy

type PendingStockPositionRealized(id, aggregateId, ``when``, price: decimal) =
    inherit AggregateEvent(id, aggregateId, ``when``)
    member _.Price = price

type PendingStockPositionOrderDetailsAdded(id, aggregateId, ``when``, orderType: string, orderDuration: string) =
    inherit AggregateEvent(id, aggregateId, ``when``)
    member _.OrderType = orderType
    member _.OrderDuration = orderDuration

// legacy: superseded by PendingStockPositionRealized / PendingStockPositionClosedWithReason
type PendingStockPositionClosed(id, aggregateId, ``when``, purchased: bool, price: Nullable<decimal>) =
    inherit AggregateEvent(id, aggregateId, ``when``)
    member _.Purchased = purchased
    member _.Price = price

type PendingStockPositionClosedWithReason(id, aggregateId, ``when``, reason: string) =
    inherit AggregateEvent(id, aggregateId, ``when``)
    member _.Reason = reason

type PendingStockPositionState() =
    let mutable id = Guid.Empty
    let mutable ticker = Unchecked.defaultof<Ticker>
    let mutable userId = Guid.Empty
    let mutable bid = 0m
    let mutable price = Nullable<decimal>()
    let mutable numberOfShares = 0m
    let mutable stopPrice: decimal option = None
    let mutable sizeStopPrice: decimal option = None
    let mutable notes: string = null
    let mutable strategy: string = null
    let mutable created = DateTimeOffset.MinValue
    let mutable closed: DateTimeOffset option = None
    let mutable purchased = false
    let mutable closeReason: string = null
    let mutable orderDuration: string = null
    let mutable orderType: string = null

    let applyCreated (e: PendingStockPositionCreatedWithStrategyAndSizeStop) =
        created <- e.When
        id <- e.AggregateId
        notes <- e.Notes
        numberOfShares <- e.NumberOfShares
        bid <- e.Price
        stopPrice <- e.StopPrice |> Option.ofNullable
        sizeStopPrice <- e.SizeStopPrice |> Option.ofNullable
        strategy <- e.Strategy
        ticker <- Ticker(e.Ticker)
        userId <- e.UserId

    let applyClosedWithReason (e: PendingStockPositionClosedWithReason) =
        closed <- Some e.When
        closeReason <- e.Reason

    let applyRealized (e: PendingStockPositionRealized) =
        price <- Nullable e.Price
        purchased <- true
        closed <- Some e.When

    // property order matches the C# version so API JSON is unchanged
    member _.Id = id
    member _.Ticker = ticker
    member _.UserId = userId
    member _.Bid = bid
    member _.Price = price
    member _.NumberOfShares = numberOfShares
    member _.StopPrice = stopPrice
    member _.SizeStopPrice = sizeStopPrice
    member _.Notes = notes
    member _.Strategy = strategy
    member _.Created = created
    member _.Closed = closed
    member _.IsClosed = closed.IsSome
    member _.HasStopPrice = stopPrice.IsSome
    member this.IsOpen = not this.IsClosed
    member _.Purchased = purchased
    member _.CloseReason = closeReason
    member _.NumberOfDaysActive =
        let until = closed |> Option.defaultValue DateTimeOffset.UtcNow
        int (until - created).TotalDays
    member _.StopLossAmount =
        match stopPrice with
        | Some stop -> numberOfShares * (stop - bid)
        | None -> 0m
    member _.OrderDuration = orderDuration
    member _.OrderType = orderType

    member _.Apply(e: AggregateEvent) =
        match e with
        | :? PendingStockPositionCreated as c ->
            PendingStockPositionCreatedWithStrategyAndSizeStop(
                c.Id, c.AggregateId, c.When, c.Notes, c.NumberOfShares, c.Price, c.StopPrice,
                Nullable(), null, c.Ticker, c.UserId) |> applyCreated
        | :? PendingStockPositionCreatedWithStrategy as c ->
            PendingStockPositionCreatedWithStrategyAndSizeStop(
                c.Id, c.AggregateId, c.When, c.Notes, c.NumberOfShares, c.Price, c.StopPrice,
                Nullable(), c.Strategy, c.Ticker, c.UserId) |> applyCreated
        | :? PendingStockPositionCreatedWithStrategyAndSizeStop as c -> applyCreated c
        | :? PendingStockPositionOrderDetailsAdded as d ->
            orderType <- d.OrderType
            orderDuration <- d.OrderDuration
        | :? PendingStockPositionClosed as c ->
            // legacy close event, mapped to the realized / closed-with-reason it represents
            if c.Price.HasValue then
                PendingStockPositionRealized(c.Id, c.AggregateId, c.When, c.Price.Value) |> applyRealized
            else
                PendingStockPositionClosedWithReason(c.Id, c.AggregateId, c.When, "Reason not provided") |> applyClosedWithReason
        | :? PendingStockPositionClosedWithReason as c -> applyClosedWithReason c
        | :? PendingStockPositionRealized as r -> applyRealized r
        | _ -> failwith $"Unknown pending stock position event type: {e.GetType().FullName}"

    interface IAggregateState with
        member this.Id = this.Id
        member this.Apply e = this.Apply e

type PendingStockPosition =
    inherit Aggregate<PendingStockPositionState>

    new(events: IEnumerable<AggregateEvent>) = { inherit Aggregate<PendingStockPositionState>(events) }

    new(notes: string, numberOfShares: decimal, price: decimal, stopPrice: decimal, sizeStopPrice: decimal, strategy: string, ticker: Ticker, userId: Guid) as this =
        { inherit Aggregate<PendingStockPositionState>() }
        then
            let fail (msg: string) = raise (InvalidOperationException(msg))

            if userId = Guid.Empty then fail "Missing user id"
            if price <= 0m then fail "Price cannot be negative or zero"
            if numberOfShares = 0m then fail "Number of shares cannot be zero"
            if stopPrice < 0m then fail "Stop price cannot be negative or zero"
            if sizeStopPrice < 0m then fail "Size stop price cannot be negative or zero"
            if String.IsNullOrWhiteSpace(notes) then fail "Notes cannot be blank"
            if String.IsNullOrWhiteSpace(strategy) then fail "Strategy cannot be blank"

            this.Apply(
                PendingStockPositionCreatedWithStrategyAndSizeStop(
                    Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow,
                    notes = notes,
                    numberOfShares = numberOfShares,
                    price = price,
                    stopPrice = Nullable stopPrice,
                    sizeStopPrice = Nullable sizeStopPrice,
                    strategy = strategy,
                    ticker = ticker.Value,
                    userId = userId))

    member this.Purchase(price: decimal) =
        if price <= 0m then
            raise (InvalidOperationException("Price cannot be negative or zero"))

        this.Apply(PendingStockPositionRealized(Guid.NewGuid(), this.State.Id, DateTimeOffset.UtcNow, price))

    member this.AddOrderDetails(orderType: string, orderDuration: string) =
        if String.IsNullOrWhiteSpace(orderType) then
            raise (InvalidOperationException("Order type cannot be blank"))

        if String.IsNullOrWhiteSpace(orderDuration) then
            raise (InvalidOperationException("Order duration cannot be blank"))

        this.Apply(PendingStockPositionOrderDetailsAdded(Guid.NewGuid(), this.State.Id, DateTimeOffset.UtcNow, orderType, orderDuration))

    member this.Close(reason: string) =
        if not this.State.IsClosed then
            if String.IsNullOrWhiteSpace(reason) then
                raise (InvalidOperationException("Reason cannot be blank"))

            this.Apply(PendingStockPositionClosedWithReason(Guid.NewGuid(), this.State.Id, DateTimeOffset.UtcNow, reason))
