namespace storage.shared

open System
open Newtonsoft.Json
open Newtonsoft.Json.Serialization

// Stored event JSON records each event's "$type" as "Namespace.TypeName, AssemblyName".
// Event types are being moved from the C# `core` assembly into `core.fs`, keeping their
// namespaces, so events persisted as "..., core" must still resolve once they live in core.fs.
// Resolution tries the recorded assembly first and only falls back when that fails, which
// works both before and after a given type has moved.
type EventTypeBinder() =

    static let movedAssemblies = Map.ofList [ "core", "core.fs" ]

    let defaultBinder = DefaultSerializationBinder()

    member _.BindToType(assemblyName: string, typeName: string) : Type =
        try
            defaultBinder.BindToType(assemblyName, typeName)
        with :? JsonSerializationException as original ->
            match assemblyName |> Option.ofObj |> Option.bind movedAssemblies.TryFind with
            | Some newAssembly ->
                try
                    defaultBinder.BindToType(newAssembly, typeName)
                with :? JsonSerializationException ->
                    raise original
            | None -> raise original

    interface ISerializationBinder with
        member this.BindToType(assemblyName, typeName) = this.BindToType(assemblyName, typeName)

        member _.BindToName(serializedType: Type, assemblyName: byref<string>, typeName: byref<string>) =
            defaultBinder.BindToName(serializedType, &assemblyName, &typeName)
