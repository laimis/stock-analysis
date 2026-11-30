namespace testutils

open System
open System.IO

type CredsHelper =
    static member private FindSolutionRoot() =
        // walk up from the test output directory looking for the solution file
        let rec find (directory: DirectoryInfo) =
            match directory with
            | null -> raise (InvalidOperationException("Could not find solution root (tradewatch.sln)"))
            | d when File.Exists(Path.Combine(d.FullName, "tradewatch.sln")) -> d.FullName
            | d -> find d.Parent

        find (DirectoryInfo(AppContext.BaseDirectory))

    static member private ReadSecret(fileName: string) =
        Path.Combine(CredsHelper.FindSolutionRoot(), fileName) |> File.ReadAllText

    static member GetCoinMarketCapToken() = CredsHelper.ReadSecret "coinmarketcap_secret"

    static member GetDbCreds() = CredsHelper.ReadSecret "postgres_secret"
