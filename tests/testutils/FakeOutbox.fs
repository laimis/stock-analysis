namespace testutils

open storage.shared

type FakeOutbox() =
    interface IOutbox with
        member _.AddEvents(_, _) = System.Threading.Tasks.Task.FromResult(Ok())
