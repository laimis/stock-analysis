[<Xunit.Trait("Category", "Postgres")>]
module storagetests.StockListStorageTests

open System
open Xunit
open core.fs.Accounts
open core.fs.Adapters.Storage
open storage.postgres
open testutils

let private userId = UserId(Guid.NewGuid())

let private createStorage () =
    AccountStorage(FakeOutbox(), CredsHelper.GetDbCreds()) :> IStockListStorage

[<Fact>]
let StockList_Works () = task {
    let storage = createStorage ()

    // initially empty
    let! existing = storage.GetStockLists userId
    Assert.Empty(existing)

    // create a list
    let! created = storage.SaveStockList None "mylist" "my description" userId
    Assert.True(created.IsSome)
    let list = created.Value
    Assert.NotEqual(Guid.Empty, list.Id)
    Assert.Equal("mylist", list.Name)
    Assert.Equal("my description", list.Description)
    Assert.Empty(list.Tickers)
    Assert.Empty(list.Tags)

    // get all lists
    let! existing = storage.GetStockLists userId
    Assert.Single(existing) |> ignore

    // get single list
    let! loaded = storage.GetStockList list.Id userId
    Assert.True(loaded.IsSome)
    Assert.Equal(list.Name, loaded.Value.Name)

    // update list
    let! updated = storage.SaveStockList (Some list.Id) "renamed" "new desc" userId
    Assert.True(updated.IsSome)
    Assert.Equal("renamed", updated.Value.Name)
    Assert.Equal("new desc", updated.Value.Description)

    // add ticker
    let! withTicker = storage.AddTickerToStockList list.Id TestDataGenerator.AMD "note" userId
    Assert.True(withTicker.IsSome)
    Assert.Single(withTicker.Value.Tickers) |> ignore
    Assert.Equal(TestDataGenerator.AMD, (List.head withTicker.Value.Tickers).Ticker)

    // adding same ticker again is a no-op
    let! withTickerAgain = storage.AddTickerToStockList list.Id TestDataGenerator.AMD "note" userId
    Assert.Single(withTickerAgain.Value.Tickers) |> ignore

    // add tag
    let! withTag = storage.AddTagToStockList list.Id "monitor" userId
    Assert.True(withTag.IsSome)
    Assert.Single(withTag.Value.Tags) |> ignore
    Assert.Equal("monitor", List.head withTag.Value.Tags)

    // adding same tag again is a no-op
    let! withTagAgain = storage.AddTagToStockList list.Id "monitor" userId
    Assert.Single(withTagAgain.Value.Tags) |> ignore

    // remove tag
    let! withoutTag = storage.RemoveTagFromStockList list.Id "monitor" userId
    Assert.True(withoutTag.IsSome)
    Assert.Empty(withoutTag.Value.Tags)

    // add ticker back, then clear
    let! _ = storage.AddTickerToStockList list.Id TestDataGenerator.NET null userId
    let! cleared = storage.ClearStockListTickers list.Id userId
    Assert.True(cleared.IsSome)
    Assert.Empty(cleared.Value.Tickers)

    // add ticker back, then remove it individually
    let! _ = storage.AddTickerToStockList list.Id TestDataGenerator.AMD null userId
    let! withoutTicker = storage.RemoveTickerFromStockList list.Id TestDataGenerator.AMD userId
    Assert.True(withoutTicker.IsSome)
    Assert.Empty(withoutTicker.Value.Tickers)

    // delete list
    do! storage.DeleteStockList list.Id userId
    let! existing = storage.GetStockLists userId
    Assert.Empty(existing)

    // cleanup
    do! storage.DeleteAllStockLists userId
}

[<Fact>]
let GetStockList_NonExistent_ReturnsNone () = task {
    let storage = createStorage ()

    let! result = storage.GetStockList (Guid.NewGuid()) userId

    Assert.True(result.IsNone)
}

[<Fact>]
let StockList_OtherUser_CannotAccess () = task {
    let storage = createStorage ()
    let otherUserId = UserId(Guid.NewGuid())

    let! created = storage.SaveStockList None "private list" "" userId
    let list = created.Value

    let! result = storage.GetStockList list.Id otherUserId
    Assert.True(result.IsNone)

    // cleanup
    do! storage.DeleteAllStockLists userId
}
