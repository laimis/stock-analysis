// Ported from the C# core project. Namespace and type names are kept as-is because stored
// event JSON references them via "$type" (see storage.shared EventTypeBinder).
namespace core.Routines

open System
open System.Collections.Generic
open core.Shared

type RoutineCreated(id, aggregateId, ``when``, description: string, name: string, userId: Guid) =
    inherit AggregateEvent(id, aggregateId, ``when``)
    member _.Description = description
    member _.Name = name
    member _.UserId = userId

type RoutineUpdated(id, aggregateId, ``when``, description: string, name: string) =
    inherit AggregateEvent(id, aggregateId, ``when``)
    member _.Description = description
    member _.Name = name

type RoutineStepAdded(id, aggregateId, ``when``, label: string, url: string) =
    inherit AggregateEvent(id, aggregateId, ``when``)
    member _.Label = label
    member _.Url = url

type RoutineStepRemoved(id, aggregateId, ``when``, index: int) =
    inherit AggregateEvent(id, aggregateId, ``when``)
    member _.Index = index

type RoutineStepMoved(id, aggregateId, ``when``, direction: int, stepIndex: int) =
    inherit AggregateEvent(id, aggregateId, ``when``)
    member _.Direction = direction
    member _.StepIndex = stepIndex

type RoutineStepUpdated(id, aggregateId, ``when``, index: int, label: string, url: string) =
    inherit AggregateEvent(id, aggregateId, ``when``)
    member _.Index = index
    member _.Label = label
    member _.Url = url

type RoutineStep = { label: string; url: string }

type RoutineState() =
    let mutable id = Guid.Empty
    let mutable userId = Guid.Empty
    let mutable name: string = null
    let mutable description: string = null
    let steps = List<RoutineStep>()

    member _.Id = id
    member _.UserId = userId
    member _.Name = name
    member _.Description = description
    member _.Steps = steps

    member _.Apply(e: AggregateEvent) =
        match e with
        | :? RoutineCreated as e ->
            id <- e.AggregateId
            userId <- e.UserId
            name <- e.Name
            description <- e.Description
        | :? RoutineUpdated as e ->
            name <- e.Name
            description <- e.Description
        | :? RoutineStepAdded as e ->
            steps.Add({ label = e.Label; url = e.Url })
        | :? RoutineStepRemoved as e ->
            steps.RemoveAt(e.Index)
        | :? RoutineStepUpdated as e ->
            steps[e.Index] <- { label = e.Label; url = e.Url }
        | :? RoutineStepMoved as e ->
            let step = steps[e.StepIndex]
            steps.RemoveAt(e.StepIndex)
            steps.Insert(e.StepIndex + e.Direction, step)
        | _ -> failwith $"Unknown routine event type: {e.GetType().FullName}"

    interface IAggregateState with
        member this.Id = this.Id
        member this.Apply e = this.Apply e

// AllowNullLiteral keeps the C# contract where storage returns null for a missing routine
[<AllowNullLiteral>]
type Routine =
    inherit Aggregate<RoutineState>

    new(events: IEnumerable<AggregateEvent>) = { inherit Aggregate<RoutineState>(events) }

    new(description: string, name: string, userId: Guid) as this =
        { inherit Aggregate<RoutineState>() }
        then
            if userId = Guid.Empty then
                raise (InvalidOperationException("Missing user id"))

            if String.IsNullOrWhiteSpace(name) then
                raise (InvalidOperationException("Missing routine name"))

            this.Apply(RoutineCreated(Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow, description, name, userId))

    member private this.ValidateStepIndex(index: int) =
        if index < 0 || index >= this.State.Steps.Count then
            raise (InvalidOperationException("Invalid step index"))

    member this.Update(name: string, description: string) =
        if String.IsNullOrWhiteSpace(name) then
            raise (InvalidOperationException("Missing routine name"))

        let name = name.Trim()
        let description = description |> Option.ofObj |> Option.map _.Trim() |> Option.toObj

        if name <> this.State.Name || description <> this.State.Description then
            this.Apply(RoutineUpdated(Guid.NewGuid(), this.State.Id, DateTimeOffset.UtcNow, description, name))

    member this.AddStep(label: string, url: string) =
        if String.IsNullOrWhiteSpace(label) then
            raise (InvalidOperationException("Missing step label"))

        let label = label.Trim()
        let url = url |> Option.ofObj |> Option.map _.Trim() |> Option.toObj

        this.Apply(RoutineStepAdded(Guid.NewGuid(), this.State.Id, DateTimeOffset.UtcNow, label, url))

    member this.UpdateStep(index: int, label: string, url: string) =
        this.ValidateStepIndex index

        if String.IsNullOrWhiteSpace(label) then
            raise (InvalidOperationException("Missing step label"))

        let label = label.Trim()
        let url = url |> Option.ofObj |> Option.map _.Trim() |> Option.toObj

        let step = this.State.Steps[index]
        if label <> step.label || url <> step.url then
            this.Apply(RoutineStepUpdated(Guid.NewGuid(), this.State.Id, DateTimeOffset.UtcNow, index, label, url))

    member this.MoveStep(stepIndex: int, direction: int) =
        this.ValidateStepIndex stepIndex

        if direction <> 1 && direction <> -1 then
            raise (InvalidOperationException("Invalid direction"))

        let atStart = stepIndex = 0 && direction = -1
        let atEnd = stepIndex = this.State.Steps.Count - 1 && direction = 1

        if not atStart && not atEnd then
            this.Apply(RoutineStepMoved(Guid.NewGuid(), this.State.Id, DateTimeOffset.UtcNow, direction, stepIndex))

    member this.RemoveStep(index: int) =
        this.ValidateStepIndex index
        this.Apply(RoutineStepRemoved(Guid.NewGuid(), this.State.Id, DateTimeOffset.UtcNow, index))
