module schwabclient.RequestPolicy

open System
open System.Net
open System.Net.Http
open Polly
open Polly.RateLimit

type ApiResponse = HttpResponseMessage * string

let private retryCount = 3

let exponentialBackoff (retryAttempt: int) = TimeSpan.FromSeconds(Math.Pow(2.0, float retryAttempt))

let private isTransientFailure (response: HttpResponseMessage) =
    match response.StatusCode with
    | HttpStatusCode.TooManyRequests
    | HttpStatusCode.InternalServerError
    | HttpStatusCode.BadGateway
    | HttpStatusCode.ServiceUnavailable
    | HttpStatusCode.GatewayTimeout -> true
    | _ -> false

// POST places orders: if it fails we can't tell whether schwab accepted the order,
// and sending it again could place it twice
let private isSafeToRepeat (method: HttpMethod) = method <> HttpMethod.Post

/// Builds the policies for calls to schwab. All calls share one rate limit, so create this once.
let create (delay: int -> TimeSpan) : HttpMethod -> IAsyncPolicy<ApiResponse> =

    let rateLimit =
        Policy.RateLimitAsync(
            numberOfExecutions = 20,
            perTimeSpan = TimeSpan.FromSeconds 1.0,
            maxBurst = 10
        )

    let timeout = Policy.TimeoutAsync(seconds = 255)

    let build shouldRetryFailures =
        // our own rate limiter rejects before anything is sent, so that is always safe to retry
        let retry =
            Policy<ApiResponse>
                .Handle<RateLimitRejectedException>()
                .Or<HttpRequestException>(fun _ -> shouldRetryFailures)
                .OrResult(fun result -> shouldRetryFailures && result |> fst |> isTransientFailure)
                .WaitAndRetryAsync(retryCount, Func<int, TimeSpan> delay)

        // outermost first: retry has to wrap the rate limit in order to see its rejections
        retry.WrapAsync(Policy.WrapAsync(rateLimit, timeout)) :> IAsyncPolicy<ApiResponse>

    let repeatable = build true
    let nonRepeatable = build false

    fun method -> if isSafeToRepeat method then repeatable else nonRepeatable
