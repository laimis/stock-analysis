module coretests.fs.Routines.RoutineTests

open System
open Xunit
open FsUnit
open core.Routines
open testutils

let userId = TestDataGenerator.RandomUserId() |> core.fs.Accounts.IdentifierHelper.getUserId

let create name description =
    Routine(description = description, name = name, userId = userId)

let createWithSteps () =
    let routine = create "name" "description"
    routine.AddStep("label", "url")
    routine.AddStep("label2", "url2")
    routine

let shouldFail (f: unit -> unit) =
    Assert.Throws<InvalidOperationException>(f) |> ignore

[<Fact>]
let ``Create works`` () =
    let routine = create "daily" "daily steps to take"
    let state = routine.State

    state.Id |> should not' (equal Guid.Empty)
    state.UserId |> should equal userId
    state.Description |> should equal "daily steps to take"
    state.Name |> should equal "daily"

[<Fact>]
let ``Create with no name fails`` () =
    shouldFail (fun () -> create "" "description" |> ignore)

[<Fact>]
let ``Create with no description works`` () =
    let routine = create "name" null
    routine.State.Description |> should be Null

[<Fact>]
let ``Update works`` () =
    let routine = create "name" "description"

    routine.Update(name = "new name", description = "new description")

    routine.State.Name |> should equal "new name"
    routine.State.Description |> should equal "new description"

[<Fact>]
let ``Update with no name fails`` () =
    let routine = create "name" "description"
    shouldFail (fun () -> routine.Update("", "description"))

[<Fact>]
let ``Update with no description works`` () =
    let routine = create "name" "description"

    routine.Update("name", null)

    routine.State.Description |> should be Null

[<Fact>]
let ``Update with no changes adds no event`` () =
    let routine = create "name" "description"
    let eventCount = routine.Events |> Seq.length

    routine.Update(" name ", " description ")

    routine.Events |> Seq.length |> should equal eventCount

[<Fact>]
let ``Adding step works`` () =
    let routine = create "name" "description"

    routine.AddStep("label", "url")

    let step = routine.State.Steps |> Seq.exactlyOne
    step.label |> should equal "label"
    step.url |> should equal "url"

[<Fact>]
let ``Adding step with no label fails`` () =
    let routine = create "name" "description"
    shouldFail (fun () -> routine.AddStep("", "url"))

[<Fact>]
let ``Adding step with no url succeeds`` () =
    let routine = create "name" "description"

    routine.AddStep("label", null)

    routine.State.Steps |> should haveCount 1

[<Fact>]
let ``Removing step works`` () =
    let routine = create "name" "description"
    routine.AddStep("label", "url")

    routine.RemoveStep(0)

    routine.State.Steps |> should be Empty

[<Fact>]
let ``Removing step with invalid index fails`` () =
    let routine = create "name" "description"
    routine.AddStep("label", "url")

    shouldFail (fun () -> routine.RemoveStep(1))

[<Fact>]
let ``Removing step with negative index fails`` () =
    let routine = create "name" "description"
    routine.AddStep("label", "url")

    shouldFail (fun () -> routine.RemoveStep(-1))

[<Fact>]
let ``Updating step works`` () =
    let routine = create "name" "description"
    routine.AddStep("label", "url")

    routine.UpdateStep(0, "new label", "new url")

    let step = routine.State.Steps |> Seq.exactlyOne
    step.label |> should equal "new label"
    step.url |> should equal "new url"

[<Fact>]
let ``Updating step with no label fails`` () =
    let routine = create "name" "description"
    routine.AddStep("label", "url")

    shouldFail (fun () -> routine.UpdateStep(0, "", "new url"))

[<Fact>]
let ``Updating step with no url succeeds`` () =
    let routine = create "name" "description"
    routine.AddStep("label", "url")

    routine.UpdateStep(0, "new label", null)

    let step = routine.State.Steps |> Seq.exactlyOne
    step.label |> should equal "new label"
    step.url |> should be Null

[<Fact>]
let ``Updating step with invalid index fails`` () =
    let routine = create "name" "description"
    routine.AddStep("label", "url")

    shouldFail (fun () -> routine.UpdateStep(1, "new label", "new url"))

[<Fact>]
let ``Move step works`` () =
    let routine = createWithSteps ()

    routine.MoveStep(0, 1)

    let steps = routine.State.Steps |> Seq.toArray
    steps[0] |> should equal { label = "label2"; url = "url2" }
    steps[1] |> should equal { label = "label"; url = "url" }

[<Fact>]
let ``Move step past either end does nothing`` () =
    let routine = createWithSteps ()
    let eventCount = routine.Events |> Seq.length

    routine.MoveStep(0, -1)
    routine.MoveStep(1, 1)

    routine.Events |> Seq.length |> should equal eventCount
    routine.State.Steps[0].label |> should equal "label"

[<Fact>]
let ``Move step with direction greater than one fails`` () =
    let routine = createWithSteps ()
    shouldFail (fun () -> routine.MoveStep(0, 2))

[<Fact>]
let ``Move step with direction less than negative one fails`` () =
    let routine = createWithSteps ()
    shouldFail (fun () -> routine.MoveStep(0, -2))

[<Fact>]
let ``Move step with invalid index fails`` () =
    let routine = createWithSteps ()
    shouldFail (fun () -> routine.MoveStep(2, 1))

[<Fact>]
let ``Rebuilding from events restores state`` () =
    let routine = createWithSteps ()
    routine.AddStep("label3", null)
    routine.UpdateStep(0, "first", "first-url")
    routine.MoveStep(2, -1)
    routine.RemoveStep(1)
    routine.Update("renamed", "new description")

    let rebuilt = Routine(routine.Events)

    rebuilt.Id |> should equal routine.Id
    rebuilt.Version |> should equal (routine.Events |> Seq.length)
    rebuilt.State.Name |> should equal "renamed"
    rebuilt.State.Description |> should equal "new description"
    rebuilt.State.UserId |> should equal userId
    rebuilt.State.Steps |> Seq.toList |> should equal (routine.State.Steps |> Seq.toList)
