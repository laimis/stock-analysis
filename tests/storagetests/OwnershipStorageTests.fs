[<Xunit.Trait("Category", "Postgres")>]
module storagetests.OwnershipStorageTests

open System
open Xunit
open core.fs.Adapters.Storage
open core.Shared
open storage.postgres
open testutils

let private createStorage () = OwnershipStorage(CredsHelper.GetDbCreds()) :> IOwnershipStorage

// unique values so repeated runs don't collide
let private uniqueCik () = Guid.NewGuid().ToString("N").Substring(0, 10)
let private uniqueTicker (prefix: string) = Ticker($"{prefix}{Guid.NewGuid().ToString().Substring(0, 4)}")

let private createEntity name entityType cik : OwnershipEntity = {
    Id = Guid.NewGuid()
    Name = name
    EntityType = entityType
    Cik = cik
    FirstSeen = DateTimeOffset.UtcNow
    LastSeen = DateTimeOffset.UtcNow
    CreatedAt = DateTimeOffset.UtcNow
}

let private createRole entityId ticker cik relationshipType title : OwnershipEntityCompanyRole = {
    Id = Guid.NewGuid()
    EntityId = entityId
    CompanyTicker = ticker
    CompanyCik = cik
    RelationshipType = relationshipType
    Title = title
    IsActive = true
    FirstSeen = DateTimeOffset.UtcNow
    LastSeen = DateTimeOffset.UtcNow
}

// event with every optional field empty; tests fill in what they need
let private createEvent entityId ticker cik eventType sharesAfter transactionDate filingDate : OwnershipEvent = {
    Id = Guid.NewGuid()
    EntityId = entityId
    CompanyTicker = ticker
    CompanyCik = cik
    FilingId = None
    EventType = eventType
    TransactionType = None
    SharesBefore = None
    SharesTransacted = None
    SharesAfter = Some sharesAfter
    PercentOfClass = None
    PricePerShare = None
    TotalValue = None
    TransactionDate = transactionDate
    FilingDate = filingDate
    IsDirect = true
    OwnershipNature = None
    FilingUrl = None
    DocumentUrl = None
    CreatedAt = DateTimeOffset.UtcNow
}

// direct purchase/sale transaction as most tests use it
let private transaction entityId ticker cik transactionType sharesBefore sharesTransacted sharesAfter price transactionDate filingDate =
    { createEvent entityId ticker cik "transaction" sharesAfter transactionDate filingDate with
        TransactionType = Some transactionType
        SharesBefore = sharesBefore
        SharesTransacted = Some sharesTransacted
        PricePerShare = Some price }

[<Fact>]
let SaveAndRetrieveEntityById () = task {
    let storage = createStorage ()
    let entity = createEntity "Warren Buffett" "individual" (Some(uniqueCik ()))

    let! _ = storage.SaveEntity entity

    let! fromDbOption = storage.GetEntityById entity.Id

    Assert.True(fromDbOption.IsSome)

    let fromDb = fromDbOption.Value
    Assert.Equal(entity.Id, fromDb.Id)
    Assert.Equal(entity.Name, fromDb.Name)
    Assert.Equal(entity.EntityType, fromDb.EntityType)
    Assert.Equal(entity.Cik, fromDb.Cik)
}

[<Fact>]
let FindEntityByCik () = task {
    let storage = createStorage ()
    let cik = uniqueCik ()
    let entity = createEntity "Test Institution" "institution" (Some cik)

    let! _ = storage.SaveEntity entity

    let! fromDbOption = storage.FindEntityByCik cik

    Assert.True(fromDbOption.IsSome)
    Assert.Equal(entity.Name, fromDbOption.Value.Name)
}

[<Fact>]
let EntityWithNullCikHandling () = task {
    let storage = createStorage ()
    let entity = createEntity "Unknown Individual" "individual" None

    let! _ = storage.SaveEntity entity

    let! fromDbOption = storage.GetEntityById entity.Id

    Assert.True(fromDbOption.IsSome)
    Assert.True(fromDbOption.Value.Cik.IsNone)
}

[<Fact>]
let FindEntitiesByName () = task {
    let storage = createStorage ()
    let uniqueName = $"Vanguard Group {Guid.NewGuid()}"
    let entity = createEntity uniqueName "institution" (Some(uniqueCik ()))

    let! _ = storage.SaveEntity entity

    // search with partial name (fuzzy match)
    let! results = storage.FindEntitiesByName "Vanguard"

    Assert.Contains(results, fun e -> e.Name = uniqueName)
}

[<Fact>]
let UpdateEntityLastSeen () = task {
    let storage = createStorage ()
    let entity = createEntity "Test Entity" "individual" (Some(uniqueCik ()))

    let! _ = storage.SaveEntity entity

    let newLastSeen = DateTimeOffset.UtcNow.AddDays(1.0)
    do! storage.UpdateEntityLastSeen entity.Id newLastSeen

    let! fromDbOption = storage.GetEntityById entity.Id

    Assert.True(fromDbOption.IsSome)
    Assert.Equal(newLastSeen.DateTime, fromDbOption.Value.LastSeen.DateTime, TimeSpan.FromSeconds(1.0))
}

[<Fact>]
let SaveAndRetrieveEntityCompanyRole () = task {
    let storage = createStorage ()
    let entity = createEntity "Jane Doe" "individual" (Some(uniqueCik ()))
    let! _ = storage.SaveEntity entity

    let role = createRole entity.Id "AAPL" "0000320193" "officer" (Some "CFO")

    let! _ = storage.SaveRole role

    let! roles = storage.GetRolesByEntity entity.Id

    Assert.Single(roles) |> ignore
    let fromDb = Seq.head roles
    Assert.Equal(role.Id, fromDb.Id)
    Assert.Equal(role.EntityId, fromDb.EntityId)
    Assert.Equal(role.CompanyTicker, fromDb.CompanyTicker)
    Assert.Equal(role.RelationshipType, fromDb.RelationshipType)
    Assert.True(fromDb.Title.IsSome)
    Assert.Equal("CFO", fromDb.Title.Value)
    Assert.True(fromDb.IsActive)
}

[<Fact>]
let RoleWithNullTitleHandling () = task {
    let storage = createStorage ()
    let entity = createEntity "John Smith" "individual" (Some(uniqueCik ()))
    let! _ = storage.SaveEntity entity

    let role = createRole entity.Id "TSLA" "0001318605" "beneficial_owner" None

    let! _ = storage.SaveRole role

    let! roles = storage.GetRolesByEntity entity.Id

    Assert.Single(roles) |> ignore
    Assert.True((Seq.head roles).Title.IsNone)
}

[<Fact>]
let GetRolesByCompany () = task {
    let storage = createStorage ()
    let ticker = uniqueTicker "TEST"

    let entity1 = createEntity "Director 1" "individual" (Some(uniqueCik ()))
    let entity2 = createEntity "Director 2" "individual" (Some(uniqueCik ()))
    let! _ = storage.SaveEntity entity1
    let! _ = storage.SaveEntity entity2

    let role1 = createRole entity1.Id ticker.Value "1234567890" "director" (Some "Board Member")
    let role2 = createRole entity2.Id ticker.Value "1234567890" "director" (Some "Chairman")
    let! _ = storage.SaveRole role1
    let! _ = storage.SaveRole role2

    let! roles = storage.GetRolesByCompany ticker

    Assert.Equal(2, Seq.length roles)
}

[<Fact>]
let DeactivateRole () = task {
    let storage = createStorage ()
    let entity = createEntity "Former CEO" "individual" (Some(uniqueCik ()))
    let! _ = storage.SaveEntity entity

    let role = createRole entity.Id "NVDA" "0001045810" "officer" (Some "CEO")
    let! _ = storage.SaveRole role

    do! storage.DeactivateRole role.Id

    let! roles = storage.GetRolesByEntity entity.Id
    Assert.Single(roles) |> ignore
    Assert.False((Seq.head roles).IsActive)
}

[<Fact>]
let SaveAndRetrieveOwnershipEvent () = task {
    let storage = createStorage ()
    let entity = createEntity "Insider Trader" "individual" (Some(uniqueCik ()))
    let! _ = storage.SaveEntity entity

    let ownershipEvent =
        { createEvent entity.Id "MSFT" "0000789019" "transaction" 15000L "2024-01-15" "2024-01-16" with
            TransactionType = Some "purchase"
            SharesBefore = Some 10000L
            SharesTransacted = Some 5000L
            PercentOfClass = Some 0.01m
            PricePerShare = Some 150.50m
            TotalValue = Some 752500m
            OwnershipNature = Some "sole voting power" }

    let! _ = storage.SaveEvent ownershipEvent

    let! events = storage.GetEventsByEntity entity.Id

    Assert.Single(events) |> ignore
    let fromDb = Seq.head events
    Assert.Equal(ownershipEvent.Id, fromDb.Id)
    Assert.Equal(ownershipEvent.EntityId, fromDb.EntityId)
    Assert.Equal(ownershipEvent.CompanyTicker, fromDb.CompanyTicker)
    Assert.Equal(ownershipEvent.EventType, fromDb.EventType)
    Assert.Equal(Some "purchase", fromDb.TransactionType)
    Assert.Equal(Some 10000L, fromDb.SharesBefore)
    Assert.Equal(Some 5000L, fromDb.SharesTransacted)
    Assert.Equal(Some 15000L, fromDb.SharesAfter)
    Assert.Equal(Some 0.01m, fromDb.PercentOfClass)
    Assert.Equal(Some 150.50m, fromDb.PricePerShare)
    Assert.Equal(Some 752500m, fromDb.TotalValue)
}

[<Fact>]
let OwnershipEventWithNullableFieldsHandling () = task {
    let storage = createStorage ()
    let entity = createEntity "Simplified Reporter" "individual" (Some(uniqueCik ()))
    let! _ = storage.SaveEntity entity

    let ownershipEvent =
        { createEvent entity.Id "GOOG" "0001652044" "position_disclosure" 100000L "2024-03-01" "2024-03-02" with
            IsDirect = false }

    let! _ = storage.SaveEvent ownershipEvent

    let! events = storage.GetEventsByEntity entity.Id

    Assert.Single(events) |> ignore
    let fromDb = Seq.head events
    Assert.True(fromDb.FilingId.IsNone)
    Assert.True(fromDb.TransactionType.IsNone)
    Assert.True(fromDb.SharesBefore.IsNone)
    Assert.True(fromDb.SharesTransacted.IsNone)
    Assert.True(fromDb.PercentOfClass.IsNone)
    Assert.True(fromDb.PricePerShare.IsNone)
    Assert.True(fromDb.TotalValue.IsNone)
    Assert.True(fromDb.OwnershipNature.IsNone)
}

[<Fact>]
let SaveMultipleEvents () = task {
    let storage = createStorage ()
    let entity = createEntity "Bulk Trader" "individual" (Some(uniqueCik ()))
    let! _ = storage.SaveEntity entity

    let events =
        [| for i in 0..4 ->
               transaction
                   entity.Id "AMZN" "0001018724" "purchase"
                   (Some(int64 (1000 * i))) 1000L (int64 (1000 * (i + 1))) (100m + decimal i)
                   $"2024-0{i + 1}-15" $"2024-0{i + 1}-16" |]

    let! count = storage.SaveEvents events

    Assert.Equal(5, count)

    let! savedEvents = storage.GetEventsByEntity entity.Id
    Assert.Equal(5, Seq.length savedEvents)
}

[<Fact>]
let GetEventsByCompany () = task {
    let storage = createStorage ()
    let ticker = uniqueTicker "EVT"

    let entity1 = createEntity "Trader A" "individual" (Some(uniqueCik ()))
    let entity2 = createEntity "Trader B" "individual" (Some(uniqueCik ()))
    let! _ = storage.SaveEntity entity1
    let! _ = storage.SaveEntity entity2

    let event1 = transaction entity1.Id ticker.Value "1111111111" "purchase" None 1000L 1000L 50m "2024-01-10" "2024-01-11"
    let event2 = transaction entity2.Id ticker.Value "1111111111" "sale" (Some 2000L) 500L 1500L 55m "2024-01-12" "2024-01-13"

    let! _ = storage.SaveEvent event1
    let! _ = storage.SaveEvent event2

    let! events = storage.GetEventsByCompany ticker

    Assert.Equal(2, Seq.length events)
}

[<Fact>]
let GetEventsByCompanyDateRange () = task {
    let storage = createStorage ()
    let ticker = uniqueTicker "RNG"
    let entity = createEntity "Date Range Trader" "individual" (Some(uniqueCik ()))
    let! _ = storage.SaveEntity entity

    // events across different dates
    let event1 = transaction entity.Id ticker.Value "2222222222" "purchase" None 100L 100L 10m "2024-01-05" "2024-01-06"
    let event2 = transaction entity.Id ticker.Value "2222222222" "purchase" (Some 100L) 100L 200L 11m "2024-01-15" "2024-01-16"
    let event3 = transaction entity.Id ticker.Value "2222222222" "purchase" (Some 200L) 100L 300L 12m "2024-01-25" "2024-01-26"

    let! _ = storage.SaveEvent event1
    let! _ = storage.SaveEvent event2
    let! _ = storage.SaveEvent event3

    // query for events in the middle range
    let! events = storage.GetEventsByCompanyDateRange ticker "2024-01-10" "2024-01-20"

    Assert.Single(events) |> ignore
    Assert.Equal(event2.Id, (Seq.head events).Id)
}

[<Fact>]
let GetLatestEventForEntityCompany () = task {
    let storage = createStorage ()
    let ticker = uniqueTicker "LAT"
    let entity = createEntity "Latest Tracker" "individual" (Some(uniqueCik ()))
    let! _ = storage.SaveEntity entity

    let event1 = transaction entity.Id ticker.Value "3333333333" "purchase" None 100L 100L 10m "2024-01-10" "2024-01-11"
    let event2 = transaction entity.Id ticker.Value "3333333333" "purchase" (Some 100L) 50L 150L 11m "2024-01-20" "2024-01-21"

    let! _ = storage.SaveEvent event1
    let! _ = storage.SaveEvent event2

    let! latestOption = storage.GetLatestEventForEntityCompany entity.Id ticker

    Assert.True(latestOption.IsSome)
    Assert.Equal(event2.Id, latestOption.Value.Id)
    Assert.Equal(Some 150L, latestOption.Value.SharesAfter)
}

[<Fact>]
let GetOwnershipSummary () = task {
    let storage = createStorage ()
    let ticker = uniqueTicker "SUM"

    let entity = createEntity "Summary Entity" "institution" (Some(uniqueCik ()))
    let! _ = storage.SaveEntity entity

    let role = createRole entity.Id ticker.Value "4444444444" "institutional_holder" (Some "Fund Manager")
    let! _ = storage.SaveRole role

    let ownershipEvent =
        { createEvent entity.Id ticker.Value "4444444444" "position_disclosure" 50000L "2024-06-30" "2024-07-01" with
            PercentOfClass = Some 5.5m }
    let! _ = storage.SaveEvent ownershipEvent

    let! summary = storage.GetOwnershipSummary ticker

    Assert.Single(summary) |> ignore
    let item = Seq.head summary
    Assert.Equal(entity.Name, item.Entity.Name)
    Assert.Single(item.Roles) |> ignore
    Assert.Equal("institutional_holder", (List.head item.Roles).RelationshipType)
    Assert.Equal(50000L, item.CurrentShares)
    Assert.Equal(Some 5.5m, item.PercentOfClass)
}

[<Fact>]
let GetOwnershipTimeline () = task {
    let storage = createStorage ()
    let ticker = uniqueTicker "TML"
    let entity = createEntity "Timeline Entity" "individual" (Some(uniqueCik ()))
    let! _ = storage.SaveEntity entity

    let daysAgo (days: float) = DateTimeOffset.UtcNow.AddDays(-days).ToString("yyyy-MM-dd")
    let yesterday = daysAgo 1.0
    let weekAgo = daysAgo 7.0
    let monthAgo = daysAgo 31.0

    let event1 = transaction entity.Id ticker.Value "5555555555" "purchase" None 100L 100L 10m monthAgo monthAgo
    let event2 = transaction entity.Id ticker.Value "5555555555" "purchase" (Some 100L) 100L 200L 11m weekAgo weekAgo
    let event3 = transaction entity.Id ticker.Value "5555555555" "sale" (Some 200L) 50L 150L 12m yesterday yesterday

    let! _ = storage.SaveEvent event1
    let! _ = storage.SaveEvent event2
    let! _ = storage.SaveEvent event3

    // events from the last 30 days (not the one from 31 days ago)
    let! timeline = storage.GetOwnershipTimeline ticker 30

    Assert.Equal(2, Seq.length timeline)
    Assert.Contains(timeline, fun e -> e.Id = event2.Id)
    Assert.Contains(timeline, fun e -> e.Id = event3.Id)
}

[<Fact>]
let EntityUpsertBehavior () = task {
    let storage = createStorage ()
    let entity = createEntity "Original Name" "individual" (Some(uniqueCik ()))

    // first save
    let! id1 = storage.SaveEntity entity

    // update some fields and save again with same id
    let updatedEntity = { entity with Name = "Updated Name"; LastSeen = DateTimeOffset.UtcNow }

    let! id2 = storage.SaveEntity updatedEntity

    Assert.Equal(id1, id2)

    let! fromDbOption = storage.GetEntityById entity.Id
    Assert.True(fromDbOption.IsSome)
    Assert.Equal("Updated Name", fromDbOption.Value.Name)
}
