[<Xunit.Trait("Category", "Postgres")>]
module storagetests.BlobStorageTests

open System
open Xunit
open core.Shared
open storage.postgres
open testutils

let private createStorage () =
    PostgresAggregateStorage(FakeOutbox(), CredsHelper.GetDbCreds()) :> IBlobStorage

[<Fact>]
let CanSaveAndRetrieve () = task {
    let storage = createStorage ()
    let key = Guid.NewGuid().ToString()

    do! storage.Save(key, "test")
    let! actual = storage.Get<string>(key)

    Assert.Equal(Some "test", actual)
}

[<Fact>]
let RepeatedSaves_Work () = task {
    let storage = createStorage ()
    let key = Guid.NewGuid().ToString()

    do! storage.Save(key, "test")
    let! actual = storage.Get<string>(key)

    Assert.Equal(Some "test", actual)

    do! storage.Save(key, "test2")
}

[<Fact>]
let GetNonExisting_ReturnsNone () = task {
    let storage = createStorage ()
    let key = Guid.NewGuid().ToString()

    let! actual = storage.Get<string>(key)

    Assert.True(actual.IsNone)
}
