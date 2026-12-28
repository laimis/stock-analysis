module clienttests.RequestPolicyTests

open System
open System.Net
open System.Net.Http
open System.Threading
open System.Threading.Tasks
open Xunit
open schwabclient

let private createPolicy () = RequestPolicy.create (fun _ -> TimeSpan.FromMilliseconds 1.0)

let private respondWith (status: HttpStatusCode) : RequestPolicy.ApiResponse =
    new HttpResponseMessage(status), ""

// runs the request, returning the final status and how many times it was sent
let private execute method (respond: int -> RequestPolicy.ApiResponse) = task {
    let calls = ref 0
    let action = Func<CancellationToken, Task<RequestPolicy.ApiResponse>>(fun _ -> task {
        return Interlocked.Increment calls |> respond
    })
    let! response, _ = (createPolicy () method).ExecuteAsync(action, CancellationToken.None)
    return response.StatusCode, calls.Value
}

[<Theory>]
[<InlineData(429)>]
[<InlineData(500)>]
[<InlineData(502)>]
[<InlineData(503)>]
[<InlineData(504)>]
let ``GET is retried on transient failure`` (status: int) = task {
    let! result = execute HttpMethod.Get (fun call -> respondWith (if call = 1 then enum status else HttpStatusCode.OK))
    Assert.Equal((HttpStatusCode.OK, 2), result)
}

[<Fact>]
let ``GET returns the last failure once retries run out`` () = task {
    let! result = execute HttpMethod.Get (fun _ -> respondWith HttpStatusCode.ServiceUnavailable)
    Assert.Equal((HttpStatusCode.ServiceUnavailable, 4), result)
}

[<Fact>]
let ``GET is retried on network error`` () = task {
    let! result =
        execute HttpMethod.Get (fun call ->
            if call = 1 then raise (HttpRequestException "connection dropped") else respondWith HttpStatusCode.OK)
    Assert.Equal((HttpStatusCode.OK, 2), result)
}

[<Fact>]
let ``Client errors are not retried`` () = task {
    let! result = execute HttpMethod.Get (fun _ -> respondWith HttpStatusCode.BadRequest)
    Assert.Equal((HttpStatusCode.BadRequest, 1), result)
}

[<Theory>]
[<InlineData(429)>]
[<InlineData(503)>]
let ``POST is never sent twice on failed response`` (status: int) = task {
    let! result = execute HttpMethod.Post (fun _ -> respondWith (enum status))
    Assert.Equal((enum<HttpStatusCode> status, 1), result)
}

[<Fact>]
let ``POST is never sent twice on network error`` () = task {
    let calls = ref 0
    let action = Func<CancellationToken, Task<RequestPolicy.ApiResponse>>(fun _ -> task {
        Interlocked.Increment calls |> ignore
        return raise (HttpRequestException "connection dropped")
    })
    let policy = createPolicy () HttpMethod.Post
    let! _ = Assert.ThrowsAsync<HttpRequestException>(fun () -> policy.ExecuteAsync(action, CancellationToken.None) :> Task)
    Assert.Equal(1, calls.Value)
}

[<Theory>]
[<InlineData("GET")>]
[<InlineData("POST")>]
let ``Calls over our own rate limit wait and then go through once`` (method: string) = task {
    let calls = ref 0
    let action = Func<CancellationToken, Task<RequestPolicy.ApiResponse>>(fun _ -> task {
        Interlocked.Increment calls |> ignore
        return respondWith HttpStatusCode.OK
    })
    // limiter lets through a burst of 10, the other 5 have to be retried
    let policy = RequestPolicy.create (fun _ -> TimeSpan.FromSeconds 1.0) (HttpMethod method)
    let! responses =
        Array.init 15 (fun _ -> policy.ExecuteAsync(action, CancellationToken.None))
        |> Task.WhenAll
    Assert.All(responses, fun (response, _) -> Assert.Equal(HttpStatusCode.OK, response.StatusCode))
    Assert.Equal(15, calls.Value)
}
