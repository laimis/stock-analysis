namespace storage.shared

open System
open Newtonsoft.Json
open Newtonsoft.Json.Serialization

// Stored event JSON records each event's "$type" as "Namespace.TypeName, AssemblyName".
// Event types used to live in the C# `core` assembly and were moved into `core.fs` with the
// same namespaces, so events persisted as "..., core" must resolve from core.fs.
// That assembly no longer exists, so its name is mapped up front rather than tried first:
// a stale core.dll left in an output folder must never be picked over core.fs.
type EventTypeBinder() =

    static let renamedAssemblies = Map.ofList [ "core", "core.fs" ]

    let defaultBinder = DefaultSerializationBinder()

    member _.BindToType(assemblyName: string, typeName: string) : Type =
        match assemblyName |> Option.ofObj |> Option.bind renamedAssemblies.TryFind with
        | Some newAssembly ->
            try
                defaultBinder.BindToType(newAssembly, typeName)
            with :? JsonSerializationException as e ->
                raise (JsonSerializationException($"Could not resolve type '{typeName}' recorded under assembly '{assemblyName}' (looked in '{newAssembly}')", e))
        | None -> defaultBinder.BindToType(assemblyName, typeName)

    interface ISerializationBinder with
        member this.BindToType(assemblyName, typeName) = this.BindToType(assemblyName, typeName)

        member _.BindToName(serializedType: Type, assemblyName: byref<string>, typeName: byref<string>) =
            defaultBinder.BindToName(serializedType, &assemblyName, &typeName)
