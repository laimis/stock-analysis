[<Xunit.Trait("Category", "Postgres")>]
module storagetests.AccountStorageTests

open System
open Xunit
open core.fs.Accounts
open core.fs.Adapters.Brokerage
open core.fs.Adapters.Storage
open core.fs.Alerts
open core.Shared
open storage.postgres
open testutils

let private createStorage () =
    AccountStorage(FakeOutbox(), CredsHelper.GetDbCreds()) :> IAccountStorage

let private oneSecond = TimeSpan.FromSeconds(1.0)

[<Fact>]
let StoreUserWorks () = task {
    let email = Guid.NewGuid().ToString()
    let user = User.Create(email, "firstname", "lastname")

    let storage = createStorage ()

    let! fromDbOption = storage.GetUserByEmail email
    Assert.True(fromDbOption.IsNone)

    do! storage.Save user

    let! fromDbOption = storage.GetUserByEmail email
    let fromDb = fromDbOption.Value

    Assert.NotEqual(Guid.Empty, fromDb.State.Id)
    Assert.Equal(email, fromDb.State.Email)
    Assert.Equal("firstname", fromDb.State.Firstname)
    Assert.Equal("lastname", fromDb.State.Lastname)

    // change settings, save, reload
    fromDb.SetSetting "maxLoss" "60"

    do! storage.Save fromDb

    let! fromDbOption = storage.GetUserByEmail email
    Assert.Equal(Some 60m, fromDbOption.Value.State.MaxLoss)

    let! users = storage.GetUserEmailIdPairs()
    Assert.Contains(users, fun u -> u.Email = email)

    // make sure you can fetch the events if needed
    match storage with
    | :? PostgresAggregateStorage as postgresStorage ->
        let! events = postgresStorage.GetStoredEvents("users", UserId fromDb.State.Id)
        Assert.NotEmpty(events)
    | _ -> ()

    do! storage.Delete user

    let! fromDbOption = storage.GetUserByEmail email
    Assert.True(fromDbOption.IsNone)

    let! fromDbOption = storage.GetUser(UserId user.Id)
    Assert.True(fromDbOption.IsNone)

    let! users = storage.GetUserEmailIdPairs()
    Assert.DoesNotContain(users, fun u -> u.Email = email)
}

[<Fact>]
let ProcessIdToUserAssociationsWork () = task {
    let storage = createStorage ()

    let r = ProcessIdToUserAssociation(UserId(Guid.NewGuid()), DateTimeOffset.UtcNow)

    do! storage.SaveUserAssociation r

    let! fromDb = storage.GetUserAssociation r.Id

    Assert.Equal(r.UserId, fromDb.Value.UserId)
}

[<Fact>]
let AccountBalancesSnapshotWorks () = task {
    let storage = createStorage ()
    let userId = UserId(Guid.NewGuid())
    let date = DateTimeOffset.UtcNow

    let balances = AccountBalancesSnapshot(100m, 200m, 300m, 400m, date.ToString("yyyy-MM-dd"))

    do! storage.SaveAccountBalancesSnapshot userId balances

    let! fromDb = storage.GetAccountBalancesSnapshots date date userId

    Assert.Single(fromDb) |> ignore

    let first = Seq.head fromDb
    Assert.Equal(balances.Cash, first.Cash)
    Assert.Equal(balances.LongValue, first.LongValue)
    Assert.Equal(balances.ShortValue, first.ShortValue)
    Assert.Equal(balances.Date, first.Date)

    // saving the same snapshot should not blow up but just do update
    do! storage.SaveAccountBalancesSnapshot userId balances
}

[<Fact>]
let AccountOrdersWork () = task {
    let storage = createStorage ()
    let userId = UserId(Guid.NewGuid())

    let order: StockOrder = {
        Instruction = StockOrderInstruction.Sell
        Price = 10m
        Quantity = 1m
        Status = OrderStatus.Working
        StatusDescription = None
        Ticker = Ticker("AAPL")
        Type = StockOrderType.Limit
        EnteredTime = Some DateTimeOffset.UtcNow
        ExpirationTime = Some DateTimeOffset.UtcNow
        ExecutionTime = None
        OrderId = "123"
        CanBeCancelled = true
    }

    do! storage.SaveAccountBrokerageStockOrders userId [ order ]

    let! fromDb = storage.GetAccountBrokerageOrders userId

    Assert.Single(fromDb) |> ignore

    let fromDbOrder = Seq.head fromDb

    Assert.Equal(order.Instruction, fromDbOrder.Instruction)
    Assert.Equal(order.Price, fromDbOrder.Price)
    Assert.Equal(order.Quantity, fromDbOrder.Quantity)
    Assert.Equal(order.Status, fromDbOrder.Status)
    Assert.Equal(order.Ticker.Value, fromDbOrder.Ticker.Value)
    Assert.Equal(order.Type, fromDbOrder.Type)
    Assert.Equal(order.EnteredTime.Value, fromDbOrder.EnteredTime.Value, oneSecond)
    Assert.Equal(order.ExpirationTime.Value, fromDbOrder.ExpirationTime.Value, oneSecond)
    Assert.Equal(order.ExecutionTime, fromDbOrder.ExecutionTime)
    Assert.Equal(order.OrderId, fromDbOrder.OrderId)
    Assert.Equal(order.CanBeCancelled, fromDbOrder.CanBeCancelled)
}

[<Fact>]
let AccountTransactionsWork () = task {
    let storage = createStorage ()
    let userId = UserId(Guid.NewGuid())

    let transaction: AccountTransaction = {
        NetAmount = 10m
        BrokerageType = "DIVIDEND_OR_INTEREST"
        TradeDate = DateTimeOffset.UtcNow
        SettlementDate = DateTimeOffset.UtcNow
        Description = "desc"
        TransactionId = "123"
        InferredTicker = Some(Ticker("AAPL"))
        InferredType = Some AccountTransactionType.Fee
        Inserted = None
        Applied = None
    }

    do! storage.SaveAccountBrokerageTransactions userId [| transaction |]

    let! fromDb = storage.GetAccountBrokerageTransactions userId

    Assert.Single(fromDb) |> ignore

    let fromDbTransaction = Seq.head fromDb

    Assert.Equal(transaction.NetAmount, fromDbTransaction.NetAmount)
    Assert.Equal(transaction.BrokerageType, fromDbTransaction.BrokerageType)
    Assert.Equal(transaction.SettlementDate, fromDbTransaction.SettlementDate, oneSecond)
    Assert.Equal(transaction.TradeDate, fromDbTransaction.TradeDate, oneSecond)
    Assert.Equal(transaction.Description, fromDbTransaction.Description)
    Assert.Equal(transaction.InferredTicker.Value, fromDbTransaction.InferredTicker.Value)
    Assert.Equal(transaction.InferredType, fromDbTransaction.InferredType)
}

[<Fact>]
let StockPriceAlertsWork () = task {
    let storage = createStorage ()
    let userId = UserId(Guid.NewGuid())
    let alertId = Guid.NewGuid()
    let ticker = Ticker("AAPL")

    let alert: StockPriceAlert = {
        AlertId = alertId
        UserId = userId
        Ticker = ticker
        PriceLevel = 150.50m
        AlertType = PriceAlertType.PriceGoesAbove
        Note = "Buy signal if price breaks above"
        State = PriceAlertState.Active
        CreatedAt = DateTimeOffset.UtcNow
        TriggeredAt = None
        LastResetAt = None
    }

    // save new alert
    do! storage.SaveStockPriceAlert alert

    // retrieve alerts
    let! fromDb = storage.GetStockPriceAlerts userId

    Assert.Single(fromDb) |> ignore

    let fromDbAlert = Seq.head fromDb

    Assert.Equal(alert.AlertId, fromDbAlert.AlertId)
    Assert.Equal(alert.UserId, fromDbAlert.UserId)
    Assert.Equal(alert.Ticker.Value, fromDbAlert.Ticker.Value)
    Assert.Equal(alert.PriceLevel, fromDbAlert.PriceLevel)
    Assert.Equal(alert.AlertType, fromDbAlert.AlertType)
    Assert.Equal(alert.Note, fromDbAlert.Note)
    Assert.Equal(alert.State, fromDbAlert.State)
    Assert.Equal(alert.CreatedAt, fromDbAlert.CreatedAt, oneSecond)
    Assert.True(fromDbAlert.TriggeredAt.IsNone)
    Assert.True(fromDbAlert.LastResetAt.IsNone)

    // update alert to triggered state
    let updatedAlert =
        { alert with
            State = PriceAlertState.Triggered
            TriggeredAt = Some DateTimeOffset.UtcNow }

    do! storage.SaveStockPriceAlert updatedAlert

    let! updated = storage.GetStockPriceAlerts userId
    let updatedFromDb = Seq.head updated

    Assert.Equal(PriceAlertState.Triggered, updatedFromDb.State)
    Assert.True(updatedFromDb.TriggeredAt.IsSome)

    // delete alert
    do! storage.DeleteStockPriceAlert alertId userId

    let! afterDelete = storage.GetStockPriceAlerts userId

    Assert.Empty(afterDelete)
}

[<Fact>]
let TickerCikMappingWorks () = task {
    let storage = createStorage ()

    let! allMappings = storage.GetAllTickerCikMappings()

    Assert.NotEmpty(allMappings)

    for mapping in allMappings |> Seq.truncate 5 do
        let! fromDbOption = storage.GetTickerCik mapping.Ticker

        Assert.True(fromDbOption.IsSome)

        let fromDb = fromDbOption.Value
        Assert.Equal(mapping.Ticker, fromDb.Ticker)
        Assert.Equal(mapping.Cik, fromDb.Cik)

    let! searchResults = storage.SearchTickerCik "AAP"

    let aapl = allMappings |> Seq.filter (fun m -> m.Ticker = "AAPL") |> Seq.exactlyOne
    Assert.Contains(aapl, searchResults)
}

[<Fact>]
let RemindersWork () = task {
    let storage = createStorage ()
    let userId = UserId(Guid.NewGuid())
    let reminderId = Guid.NewGuid()
    let ticker = Ticker("TSLA")
    let reminderDate = DateTimeOffset.UtcNow.AddDays(7.0)

    let reminder: Reminder = {
        ReminderId = reminderId
        UserId = userId
        Date = reminderDate
        Message = "Review TSLA position before earnings"
        Ticker = Some ticker
        State = ReminderState.Pending
        CreatedAt = DateTimeOffset.UtcNow
        SentAt = None
    }

    // save new reminder
    do! storage.SaveReminder reminder

    // retrieve reminders
    let! fromDb = storage.GetReminders userId

    Assert.Single(fromDb) |> ignore

    let fromDbReminder = Seq.head fromDb

    Assert.Equal(reminder.ReminderId, fromDbReminder.ReminderId)
    Assert.Equal(reminder.UserId, fromDbReminder.UserId)
    Assert.Equal(reminder.Date, fromDbReminder.Date, oneSecond)
    Assert.Equal(reminder.Message, fromDbReminder.Message)
    Assert.True(fromDbReminder.Ticker.IsSome)
    Assert.Equal(ticker.Value, fromDbReminder.Ticker.Value.Value)
    Assert.Equal(reminder.State, fromDbReminder.State)
    Assert.Equal(reminder.CreatedAt, fromDbReminder.CreatedAt, oneSecond)
    Assert.True(fromDbReminder.SentAt.IsNone)

    // update reminder using send function
    let sentReminder = Reminder.send fromDbReminder

    do! storage.SaveReminder sentReminder

    let! sent = storage.GetReminders userId
    let sentFromDb = Seq.head sent

    Assert.Equal(ReminderState.Sent, sentFromDb.State)
    Assert.True(sentFromDb.SentAt.IsSome)

    // delete reminder
    do! storage.DeleteReminder reminderId userId

    let! afterDelete = storage.GetReminders userId

    Assert.Empty(afterDelete)
}

[<Fact>]
let DeleteSentRemindersBefore_RemovesOnlyOldSentReminders () = task {
    let storage = createStorage ()
    let userId = UserId(Guid.NewGuid())
    let cutoff = DateTimeOffset.UtcNow.AddDays(-7.0)

    let reminder message date state createdAt sentAt : Reminder = {
        ReminderId = Guid.NewGuid()
        UserId = userId
        Date = date
        Message = message
        Ticker = None
        State = state
        CreatedAt = createdAt
        SentAt = sentAt
    }

    // sent reminder older than the cutoff -> should be deleted (sent 1 day before cutoff)
    let oldSentReminder =
        reminder "Old sent reminder" (cutoff.AddDays(-10.0)) ReminderState.Sent (cutoff.AddDays(-10.0)) (Some(cutoff.AddDays(-1.0)))

    // sent reminder newer than the cutoff -> should be kept (sent 1 day after cutoff)
    let recentSentReminder =
        reminder "Recent sent reminder" (cutoff.AddDays(3.0)) ReminderState.Sent (cutoff.AddDays(3.0)) (Some(cutoff.AddDays(1.0)))

    // pending reminder (not sent) -> should always be kept
    let pendingReminder =
        reminder "Pending reminder" (DateTimeOffset.UtcNow.AddDays(3.0)) ReminderState.Pending DateTimeOffset.UtcNow None

    do! storage.SaveReminder oldSentReminder
    do! storage.SaveReminder recentSentReminder
    do! storage.SaveReminder pendingReminder

    let! beforeDelete = storage.GetReminders userId
    Assert.Equal(3, Seq.length beforeDelete)

    let! deleted = storage.DeleteSentRemindersBefore cutoff

    Assert.True(deleted >= 1, $"Expected at least 1 sent reminder to be deleted, but got {deleted}")

    let! remaining = storage.GetReminders userId
    let remaining = remaining |> Seq.toList

    Assert.Equal(2, remaining.Length)
    Assert.DoesNotContain(remaining, fun r -> r.ReminderId = oldSentReminder.ReminderId)
    Assert.Contains(remaining, fun r -> r.ReminderId = recentSentReminder.ReminderId)
    Assert.Contains(remaining, fun r -> r.ReminderId = pendingReminder.ReminderId)
}
