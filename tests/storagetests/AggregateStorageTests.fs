[<Xunit.Trait("Category", "Postgres")>]
module storagetests.AggregateStorageTests

open Xunit
open storage.postgres
open storage.shared
open testutils

[<Fact>]
let HealthCheckWorks () = task {
    let storage = PostgresAggregateStorage(FakeOutbox(), CredsHelper.GetDbCreds()) :> IAggregateStorage

    do! storage.DoHealthCheck()
}
