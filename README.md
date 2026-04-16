# ConcurrentApi Blueprint

A structural blueprint for a C# ASP.NET Core 8 Web API designed to handle concurrent requests safely and efficiently. The API does not implement a business domain; instead, it simulates CPU-bound work to demonstrate concurrency patterns, resilience strategies, and production-ready cross-cutting concerns.

This project serves as a reference architecture. Every design choice is deliberate and explained below.

---

## Table of Contents

- [Key Concepts and Terminology](#key-concepts-and-terminology)
- [Architecture Overview](#architecture-overview)
- [Project Structure](#project-structure)
- [The 10 Application-Level Concerns](#the-10-application-level-concerns)
  - [1. Request Pipeline and Middleware](#1-request-pipeline-and-middleware)
  - [2. Concurrency and Thread Safety](#2-concurrency-and-thread-safety)
  - [3. Graceful Shutdown](#3-graceful-shutdown)
  - [4. Health Checks](#4-health-checks)
  - [5. Structured Logging and Observability](#5-structured-logging-and-observability)
  - [6. Configuration Management](#6-configuration-management)
  - [7. Error Handling and Resilience](#7-error-handling-and-resilience)
  - [8. Dependency Injection and Service Lifetimes](#8-dependency-injection-and-service-lifetimes)
  - [9. Rate Limiting and Backpressure](#9-rate-limiting-and-backpressure)
  - [10. Caching](#10-caching)
- [API Endpoints](#api-endpoints)
- [Configuration Reference](#configuration-reference)
- [Running the Application](#running-the-application)
- [Running the Tests](#running-the-tests)
- [Technology Stack](#technology-stack)

---

## Key Concepts and Terminology

Before diving into the architecture, it helps to have a shared vocabulary. Many of these terms overlap or are used loosely in practice; here they are defined precisely as they apply in this blueprint.

### Concurrency

**Concurrency** is the ability of a system to handle multiple tasks that are *in progress* at the same time. It does not require that tasks execute at the exact same instant (that is *parallelism*); it means the system can manage multiple overlapping lifetimes. A web server is concurrent when it accepts a second request before the first one has finished.

In ASP.NET Core, concurrency is achieved through the **thread pool**. The runtime maintains a pool of worker threads. When a request arrives, a thread is assigned to process it. If that thread hits an `await` (for example, waiting for a database query), the thread is returned to the pool and becomes available for other requests. When the awaited result arrives, a thread is re-assigned to continue the work.

This is why `async/await` matters: it allows the server to handle thousands of concurrent requests with far fewer threads than there are requests.

### Parallelism

**Parallelism** is a subset of concurrency where tasks execute *at the same time* on different CPU cores. When this API runs a SHA-256 hash loop inside `Task.Run`, the thread pool schedules that work onto a separate thread that may run on a different core, in parallel with the request-handling thread.

Concurrency is about structure (how the code is organized); parallelism is about execution (whether things physically overlap). A system can be concurrent without being parallel (single-core machine), but not parallel without being concurrent.

### Thread Safety

A piece of code is **thread-safe** if it behaves correctly when accessed by multiple threads simultaneously. "Correctly" means no data corruption, no lost updates, and no unexpected exceptions.

Thread safety is not free. The simplest strategies are:

- **Immutability**: if data never changes, it is inherently safe to share.
- **Lock-free data structures**: `ConcurrentDictionary`, `Interlocked.Increment`. They use CPU-level atomic operations instead of locks, avoiding the performance cost of blocking.
- **Locks** (`lock`, `SemaphoreSlim`): a thread acquires exclusive access, does its work, then releases. Simple but can cause contention and deadlocks if misused.
- **No shared state**: each request gets its own data. This is the default in ASP.NET Core because controllers and transient services are created per-request.

This blueprint uses `ConcurrentDictionary` with `AddOrUpdate` for the shared counter and keeps CPU-bound services stateless (transient) so they require no synchronization at all.

### Async/Await

`async` and `await` are C# language features for writing asynchronous code that reads like synchronous code. When a method hits `await`, it yields control back to the caller. The underlying thread is free to do other work. When the awaited operation completes, execution resumes (possibly on a different thread).

**Critical rule for web servers**: never block a thread pool thread with `.Result`, `.Wait()`, or `Thread.Sleep()`. Doing so ties up a thread that could be serving other requests, leading to **thread pool starvation** where all threads are blocked and the server cannot accept new requests.

### Thread Pool and Thread Pool Starvation

The .NET **thread pool** is a managed collection of worker threads. ASP.NET Core processes all requests on thread pool threads. The pool has a limited size (defaults to the number of CPU cores for worker threads, scaling up slowly under pressure).

**Thread pool starvation** occurs when all threads in the pool are busy (or blocked) and no threads are available to process new requests. Symptoms include request timeouts, high latency, and degraded throughput. Common causes:

- Synchronous blocking calls (`.Result`, `.Wait()`) inside async methods
- Long-running CPU work directly on the request thread (without `Task.Run`)
- Too many concurrent requests with no backpressure

This blueprint offloads CPU-bound work to `Task.Run` specifically to avoid tying up request threads.

### Rate Limiting

**Rate limiting** restricts how many requests a client (or all clients collectively) can make within a time window. Its purpose is to protect the server from being overwhelmed, ensure fair access, and prevent abuse.

Example: "100 requests per 60 seconds" means once a client has made 100 requests within a rolling or fixed 60-second window, subsequent requests are rejected with HTTP 429 (Too Many Requests) until the window resets.

Rate limiting is about *total volume over time*.

### Throttling

**Throttling** is a broader term that encompasses any mechanism to slow down or limit the rate of operations. Rate limiting is one form of throttling. Other forms include:

- **Concurrency limiting**: capping how many requests are *in flight* at the same time (regardless of how fast they arrive)
- **Queue-based throttling**: accepting requests into a queue and processing them at a controlled rate
- **Adaptive throttling**: dynamically adjusting limits based on system health (CPU usage, memory pressure, error rates)

In this blueprint, throttling is implemented through two complementary strategies: a fixed-window rate limiter (volume over time) and a concurrency limiter (simultaneous in-flight requests).

### Backpressure

**Backpressure** is the mechanism by which a system signals to its callers that it is under load and cannot accept more work. Instead of silently dropping requests or crashing, the system explicitly communicates "slow down."

In HTTP APIs, backpressure is communicated through:

- **HTTP 429 Too Many Requests**: the standard signal that rate limits have been exceeded
- **HTTP 503 Service Unavailable**: the server is temporarily overloaded
- **Retry-After header**: tells the client exactly how long to wait before retrying
- **Queue limits**: when the internal queue is full, new requests are rejected immediately rather than waiting indefinitely

Backpressure protects both the server (from overload) and the client (from waiting forever for a response that may never come). Without backpressure, a system under load tends to degrade unpredictably: latency increases for everyone, memory grows, and eventually the process crashes.

### Circuit Breaker

A **circuit breaker** is a resilience pattern borrowed from electrical engineering. It monitors calls to a downstream dependency and "trips open" when too many failures are detected, immediately failing subsequent requests without even attempting the call.

The three states are:

1. **Closed** (normal): requests pass through. Failures are counted.
2. **Open** (tripped): all requests fail immediately with a pre-determined error. No calls are attempted. This gives the failing dependency time to recover.
3. **Half-Open** (probing): after a configured cool-down period, a limited number of requests are allowed through. If they succeed, the circuit closes. If they fail, it opens again.

This prevents a failing downstream service from consuming your resources (threads, connections, time) on requests that will almost certainly fail.

### Retry with Exponential Backoff

**Retry** is the strategy of re-attempting a failed operation. **Exponential backoff** means the wait time between retries increases exponentially: 200ms, 400ms, 800ms, and so on. This prevents a thundering herd of retries from overwhelming an already-struggling service.

Retries are only appropriate for *transient* failures (network blips, temporary unavailability). Retrying a 400 Bad Request or a 404 Not Found is wasteful because the result will be the same.

### Correlation ID

A **correlation ID** is a unique identifier (typically a GUID) assigned to each request as it enters the system. It propagates through every log entry, service call, and response header for that request. When debugging an issue, you can search logs by correlation ID to see the complete lifecycle of a single request across all components.

Without correlation IDs, logs from concurrent requests interleave and it becomes difficult to trace which log entries belong to which request.

### ProblemDetails (RFC 7807)

**ProblemDetails** is a standardized JSON format for HTTP API error responses, defined in [RFC 7807](https://tools.ietf.org/html/rfc7807). Instead of each API inventing its own error format, ProblemDetails provides a consistent structure:

```json
{
  "type": "https://tools.ietf.org/html/rfc7807#section-3",
  "title": "An unexpected error occurred",
  "status": 500,
  "detail": "Nullable reference exception in ...",
  "instance": "/api/workload/hash"
}
```

This blueprint uses ProblemDetails for all error responses: unhandled exceptions (500), rate limit rejections (429), and circuit breaker failures (503).

### Health Checks (Liveness vs. Readiness)

Container orchestrators (Kubernetes, Docker Swarm, AWS ECS) need to know two things about your application:

- **Liveness**: "Is the process alive and not deadlocked?" If the liveness check fails, the orchestrator kills and restarts the container. This check should be trivially simple (return 200).
- **Readiness**: "Is the application ready to receive traffic?" During startup (loading caches, warming connections) and shutdown (draining requests), the application is alive but should not receive new traffic. If the readiness check fails, the orchestrator stops routing traffic to this instance but does not kill it.

Separating these prevents a slow-starting application from being killed before it finishes initialization.

### Graceful Shutdown

**Graceful shutdown** is the process of stopping an application without abruptly terminating in-flight work. When a container receives a SIGTERM signal:

1. The readiness probe immediately returns unhealthy, so the orchestrator stops sending new traffic.
2. In-flight requests are given a grace period (`ShutdownTimeout`) to complete.
3. After the timeout, any remaining requests are cancelled via `CancellationToken`.
4. The process exits.

Without graceful shutdown, stopping a container results in HTTP 502 errors for clients whose requests were mid-flight.

### The Options Pattern

The **Options pattern** is .NET's standard approach to strongly-typed configuration. Instead of reading `IConfiguration["SomeKey"]` strings throughout the code, you define a C# class whose properties map to a configuration section, and the framework binds them automatically:

```csharp
// Define
public class WorkloadOptions {
    public int DefaultHashIterations { get; set; } = 100_000;
}

// Register
builder.Services.Configure<WorkloadOptions>(config.GetSection("Workload"));

// Use
public MyService(IOptions<WorkloadOptions> options) {
    var iterations = options.Value.DefaultHashIterations;
}
```

Benefits: compile-time type safety, IntelliSense, validation, and clean separation from the configuration source (JSON, environment variables, secrets).

### Dependency Injection (DI) and Service Lifetimes

**Dependency Injection** is the practice of providing a class's dependencies from the outside rather than having the class create them itself. ASP.NET Core has a built-in DI container.

The three **service lifetimes** determine how often a new instance is created:

| Lifetime | Instance Creation | Typical Use |
|---|---|---|
| **Transient** | New instance every time it is requested | Stateless services, lightweight operations |
| **Scoped** | One instance per HTTP request | Database contexts, request-specific state |
| **Singleton** | One instance for the entire application lifetime | Shared state, caches, configuration |

**The critical rule**: a singleton must never depend on a scoped or transient service (this is called a *captive dependency* and can cause subtle bugs). ASP.NET Core throws an exception for this in development mode (`ValidateScopes`).

---

## Architecture Overview

```
                          Incoming HTTP Request
                                  |
                                  v
                    +---------------------------+
                    |   CorrelationIdMiddleware  |  Assign/propagate X-Correlation-ID
                    +---------------------------+
                                  |
                                  v
                    +---------------------------+
                    |  SerilogRequestLogging     |  Log method, path, status, duration
                    +---------------------------+
                                  |
                                  v
                    +---------------------------+
                    | GlobalExceptionMiddleware  |  Catch unhandled exceptions -> ProblemDetails
                    +---------------------------+
                                  |
                                  v
                    +---------------------------+
                    |       Rate Limiter         |  Fixed window (volume) + Concurrency (in-flight)
                    +---------------------------+
                                  |
                          429 if rejected
                                  |
                                  v
                    +---------------------------+
                    |     Response Caching       |  Serve cached responses for GET endpoints
                    +---------------------------+
                                  |
                                  v
                    +---------------------------+
                    |    WorkloadController      |  Route to action method
                    +---------------------------+
                       /       |       |       \
                      v        v       v        v
                   [Hash]  [Primes] [Counter] [External]
                      |        |       |        |
                      v        v       v        v
              CpuWorkload  CpuWorkload Shared  ExternalCall
              Service      Service     Counter  Simulator
              (Task.Run)   (Task.Run)  Service  + Polly Pipeline
                                     (Singleton) (Retry + CB + Timeout)
```

### Middleware Pipeline Order

The order of middleware matters. Each middleware wraps the next, forming a Russian-doll nesting:

1. **CorrelationIdMiddleware** runs first so that every subsequent log line includes the correlation ID.
2. **SerilogRequestLogging** wraps the rest of the pipeline to measure total request duration.
3. **GlobalExceptionMiddleware** catches any exception thrown by downstream middleware or controllers.
4. **RateLimiter** rejects excessive requests before they reach the controller, saving CPU.
5. **ResponseCaching** serves cached responses without hitting the controller.
6. **Controllers** execute the business logic.

---

## Project Structure

```
ConcurrentApi/
|-- ConcurrentApi.sln
|-- global.json                          # Pins .NET 8 SDK
|
|-- src/ConcurrentApi/
|   |-- Program.cs                       # Composition root: all services and middleware wired here
|   |-- appsettings.json                 # Base configuration
|   |-- appsettings.Development.json     # Dev overrides (debug logging)
|   |
|   |-- Configuration/
|   |   |-- WorkloadOptions.cs           # CPU simulation parameters
|   |   |-- RateLimitingOptions.cs       # Rate limiter settings
|   |   |-- CacheOptions.cs             # Cache TTL settings
|   |
|   |-- Controllers/
|   |   |-- WorkloadController.cs        # All API endpoints
|   |
|   |-- Middleware/
|   |   |-- CorrelationIdMiddleware.cs   # X-Correlation-ID propagation
|   |   |-- GlobalExceptionMiddleware.cs # Unhandled exception -> ProblemDetails
|   |
|   |-- Services/
|   |   |-- ICpuWorkloadService.cs       # Interface: hash and prime computation
|   |   |-- CpuWorkloadService.cs        # Implementation: Task.Run + CancellationToken
|   |   |-- ISharedCounterService.cs     # Interface: thread-safe shared counter
|   |   |-- SharedCounterService.cs      # Implementation: ConcurrentDictionary
|   |
|   |-- HealthChecks/
|   |   |-- LivenessHealthCheck.cs       # Always healthy (process alive)
|   |   |-- ReadinessHealthCheck.cs      # Healthy after startup, unhealthy during shutdown
|   |
|   |-- Resilience/
|   |   |-- IExternalCallSimulator.cs    # Interface: simulated external dependency
|   |   |-- ExternalCallSimulator.cs     # Implementation: ~30% failure rate, random latency
|   |
|   |-- Models/
|   |   |-- HashRequest.cs              # Input: hash iteration count
|   |   |-- PrimeRequest.cs             # Input: prime sieve limit
|   |   |-- WorkloadResult.cs           # Output: hash result + metadata
|   |   |-- PrimeResult.cs              # Output: prime count + metadata
|   |   |-- CounterResponse.cs          # Output: counter name + value
|   |   |-- ExternalCallResult.cs       # Output: success/failure + attempt count
|   |
|   |-- Extensions/
|       |-- ServiceCollectionExtensions.cs  # DI registrations grouped by concern
|       |-- WebApplicationExtensions.cs     # Middleware pipeline + lifetime events
|
|-- tests/ConcurrentApi.Tests/
    |-- Services/
    |   |-- CpuWorkloadServiceTests.cs      # Unit: correctness, cancellation
    |   |-- SharedCounterServiceTests.cs    # Unit: thread safety (100 threads x 1000 ops)
    |
    |-- Integration/
        |-- ConcurrencyIntegrationTests.cs  # Parallel requests, atomic counters
        |-- RateLimitingTests.cs            # Concurrency limiter rejection (429)
        |-- HealthCheckTests.cs             # Liveness and readiness probes
```

---

## The 10 Application-Level Concerns

### 1. Request Pipeline and Middleware

**What**: Every HTTP request passes through a chain of middleware components before reaching the controller. Each middleware can inspect, modify, or short-circuit the request.

**Where**: `Middleware/*.cs`, `Extensions/WebApplicationExtensions.cs`

**How it works in this blueprint**:

The `ConfigurePipeline` extension method in `WebApplicationExtensions.cs` defines the exact middleware order. `CorrelationIdMiddleware` reads the `X-Correlation-ID` header from the incoming request (or generates a new GUID if absent), stores it in `HttpContext.Items`, adds it to the response header, and pushes it into Serilog's `LogContext` so every log entry within that request scope includes the ID automatically.

`GlobalExceptionMiddleware` wraps the entire downstream pipeline in a try/catch. If an `OperationCanceledException` is caught and the request was cancelled by the client, it returns status 499. For all other unhandled exceptions, it returns a ProblemDetails JSON response with status 500. In development mode, the exception message is included; in production, it is omitted for security.

### 2. Concurrency and Thread Safety

**What**: The API must handle many simultaneous requests without data corruption, deadlocks, or thread pool starvation.

**Where**: `Services/CpuWorkloadService.cs`, `Services/SharedCounterService.cs`

**How it works in this blueprint**:

`CpuWorkloadService` demonstrates the correct pattern for CPU-bound work in an async web server. The actual computation (SHA-256 hashing, prime sieve) runs inside `Task.Run`, which offloads it to a thread pool thread. This is essential because if the CPU work ran directly on the request thread, that thread would be blocked and unavailable for other requests, leading to thread pool starvation under load.

Every `Task.Run` block accepts a `CancellationToken` and checks it periodically (every 1,000 iterations). This enables cooperative cancellation: when a client disconnects or the server shuts down, the token fires and the work stops promptly rather than continuing to burn CPU on a result nobody will receive.

`SharedCounterService` is a singleton (one instance shared across all requests) that demonstrates thread-safe mutable state. It uses `ConcurrentDictionary.AddOrUpdate`, which handles concurrent access without explicit locks. The test suite verifies correctness by firing 100 threads doing 1,000 increments each and asserting the final value is exactly 100,000.

All controller action methods accept a `CancellationToken` parameter. ASP.NET Core automatically binds this to `HttpContext.RequestAborted`, so cancellation is wired end-to-end without manual plumbing.

### 3. Graceful Shutdown

**What**: When the application receives a stop signal (SIGTERM in Docker, Ctrl+C locally), it must stop accepting new requests and allow in-flight requests time to finish.

**Where**: `Program.cs`, `Extensions/WebApplicationExtensions.cs`, `HealthChecks/ReadinessHealthCheck.cs`

**How it works in this blueprint**:

The `ConfigureLifetimeEvents` method hooks into three `IHostApplicationLifetime` events:

- **ApplicationStarted**: The readiness health check is marked as healthy. The orchestrator begins routing traffic.
- **ApplicationStopping**: The readiness health check is immediately marked as unhealthy. The orchestrator sees this and stops sending new requests. In-flight requests continue processing.
- **ApplicationStopped**: Final log entry confirming the process has stopped.

The `ShutdownTimeout` (configurable, default 10 seconds) gives in-flight requests a grace period to complete. After this timeout, any remaining requests have their `CancellationToken` cancelled, and the CPU-bound work in `Task.Run` stops at the next cancellation check.

### 4. Health Checks

**What**: Endpoints that let container orchestrators determine whether the application is alive and ready to serve traffic.

**Where**: `HealthChecks/LivenessHealthCheck.cs`, `HealthChecks/ReadinessHealthCheck.cs`

**How it works in this blueprint**:

Two health check endpoints are exposed:

| Endpoint | Purpose | Behavior |
|---|---|---|
| `GET /health/live` | Liveness probe | Always returns 200 Healthy. If this fails, the process is deadlocked and should be killed. |
| `GET /health/ready` | Readiness probe | Returns 200 Healthy only when the app has finished starting up and has not begun shutting down. Returns 503 Unhealthy otherwise. |

The endpoints are mapped with tag-based filtering so that `/health/live` only executes the liveness check and `/health/ready` only executes the readiness check.

`ReadinessHealthCheck` uses `volatile bool` fields to ensure visibility of state changes across threads without locking.

### 5. Structured Logging and Observability

**What**: Every log entry is a structured JSON object with consistent fields, making logs searchable and parseable by log aggregation tools (Elasticsearch, Datadog, Grafana Loki).

**Where**: `Program.cs` (Serilog configuration), `Middleware/CorrelationIdMiddleware.cs`

**How it works in this blueprint**:

Serilog is configured with `RenderedCompactJsonFormatter`, producing one JSON object per log line on stdout. This is the Docker-native pattern: the container runtime captures stdout and forwards it to the logging infrastructure.

Each log entry includes:

- `@t`: ISO 8601 timestamp
- `@m`: rendered message
- `CorrelationId`: the request's unique identifier (pushed by `CorrelationIdMiddleware` via `LogContext.PushProperty`)
- `Application`: fixed string "ConcurrentApi" for filtering in multi-service environments
- Any structured properties from the log call (e.g., `{Iterations}`, `{Limit}`)

`UseSerilogRequestLogging()` adds an automatic log entry for every completed request with method, path, status code, and elapsed milliseconds.

Example log line:
```json
{
  "@t": "2026-04-15T08:01:05.123Z",
  "@m": "Starting hash computation with 100000 iterations",
  "Iterations": 100000,
  "CorrelationId": "c64f4a2596324402bce1fcc91cf158d5",
  "Application": "ConcurrentApi"
}
```

### 6. Configuration Management

**What**: Application settings that can vary between environments (development, staging, production) are externalized and strongly typed.

**Where**: `Configuration/*.cs`, `appsettings.json`, `Program.cs`

**How it works in this blueprint**:

Three configuration classes use the Options pattern:

- `WorkloadOptions`: controls CPU simulation parameters (default/max iterations)
- `RateLimitingOptions`: rate limiter settings (permit limits, window size, queue size)
- `CacheOptions`: cache TTL settings

Configuration is loaded from multiple sources in this priority order (last wins):

1. `appsettings.json` (base defaults)
2. `appsettings.{Environment}.json` (environment-specific overrides)
3. Environment variables (using `__` as the section separator, e.g., `Workload__MaxHashIterations=5000000`)
4. Command-line arguments

This layering means you can deploy the same container image to any environment and override settings through environment variables alone, which is the standard Docker/Kubernetes practice.

### 7. Error Handling and Resilience

**What**: The API gracefully handles failures, both internal (unhandled exceptions) and external (downstream service failures), using standardized error responses and resilience patterns.

**Where**: `Middleware/GlobalExceptionMiddleware.cs`, `Resilience/*.cs`, `Extensions/ServiceCollectionExtensions.cs`

**How it works in this blueprint**:

**Internal errors** are caught by `GlobalExceptionMiddleware`, which returns RFC 7807 ProblemDetails. Client-initiated cancellations return status 499 instead of 500 so monitoring can distinguish "client disconnected" from "server error."

**External dependency resilience** is demonstrated by the `/api/workload/external` endpoint. `ExternalCallSimulator` simulates a flaky HTTP service with ~30% failure rate and random latency (50-200ms). Calls go through a Polly v8 resilience pipeline with three layers:

1. **Retry** (3 attempts, exponential backoff starting at 200ms): handles transient failures. If the first call fails, it waits 200ms and tries again, then 400ms, then 800ms.
2. **Circuit Breaker** (trips when 50% of at least 5 calls fail within 10 seconds, stays open for 30 seconds): prevents hammering a service that is clearly down. While open, all calls fail immediately without attempting the request.
3. **Timeout** (5 seconds): prevents a single slow call from blocking resources indefinitely.

These three strategies compose: a call first hits the retry layer. If after all retries the call still fails, and enough failures have accumulated, the circuit breaker trips. If a single attempt takes longer than 5 seconds, the timeout cancels it.

### 8. Dependency Injection and Service Lifetimes

**What**: All dependencies are registered in the DI container with explicit lifetimes that match their thread-safety characteristics.

**Where**: `Extensions/ServiceCollectionExtensions.cs`

**How it works in this blueprint**:

| Service | Lifetime | Reason |
|---|---|---|
| `ICpuWorkloadService` / `CpuWorkloadService` | **Transient** | Stateless. Each request gets a fresh instance. No shared state means no thread-safety concerns. |
| `ISharedCounterService` / `SharedCounterService` | **Singleton** | Intentionally shared across all requests. Contains mutable state (`ConcurrentDictionary`) that must be the same instance to demonstrate thread-safe shared state. |
| `IExternalCallSimulator` / `ExternalCallSimulator` | **Transient** | Stateless. Uses `Random.Shared` which is thread-safe. |
| `IMemoryCache` | **Singleton** | Built-in default. `IMemoryCache` is thread-safe by design. |
| `IOptions<T>` | **Singleton** | Built-in default for the Options pattern. Configuration is read once at startup. |
| `ReadinessHealthCheck` | **Singleton** | Must be the same instance across health check evaluations and lifetime events. |

The DI registrations are organized into extension methods grouped by concern (`AddWorkloadServices`, `AddResilienceServices`, `AddCachingServices`, etc.) so that `Program.cs` reads as a high-level bill of materials rather than a wall of registration calls.

### 9. Rate Limiting and Backpressure

**What**: The API limits the number of requests it processes to prevent overload and communicate backpressure to clients.

**Where**: `Extensions/ServiceCollectionExtensions.cs` (registration), `Controllers/WorkloadController.cs` (application)

**How it works in this blueprint**:

Two complementary limiters are configured using the built-in `Microsoft.AspNetCore.RateLimiting` middleware:

**Fixed Window Limiter** (`"fixed"`):
- Applied to the entire controller via `[EnableRateLimiting("fixed")]`
- Allows `PermitLimit` (default: 100) requests per `WindowSeconds` (default: 60) second window
- Excess requests are queued up to `QueueLimit` (default: 10), then rejected
- Measures: total request volume over time

**Concurrency Limiter** (`"concurrency"`):
- Applied to the CPU-intensive endpoints (`/hash`, `/primes`) via `[EnableRateLimiting("concurrency")]`
- Allows `ConcurrencyPermitLimit` (default: 10) requests to be *simultaneously in flight*
- Additional requests queue up to `ConcurrencyQueueLimit` (default: 5), then are rejected
- Measures: simultaneous active requests, regardless of arrival rate

**Why both?** A fixed-window limiter alone does not protect against burst patterns where 100 requests arrive at the same millisecond. A concurrency limiter alone does not prevent sustained high throughput. Together, they provide both burst protection and sustained rate control.

Rejected requests receive HTTP 429 with a ProblemDetails JSON body:
```json
{
  "type": "https://tools.ietf.org/html/rfc6585#section-4",
  "title": "Too Many Requests",
  "status": 429,
  "detail": "Rate limit exceeded. Please retry after a short delay."
}
```

### 10. Caching

**What**: Computed results are cached to avoid repeating expensive CPU work for identical inputs.

**Where**: `Controllers/WorkloadController.cs`, `Configuration/CacheOptions.cs`

**How it works in this blueprint**:

Two caching layers are implemented:

**Application-level caching** (`IMemoryCache`): The hash and prime endpoints cache their results keyed by input parameters (e.g., `"hash:100000"`). Before running a computation, the controller checks the cache. On a hit, the cached result is returned immediately. On a miss, the computation runs and the result is stored with a configurable TTL (default: 30 seconds).

`IMemoryCache` is thread-safe (singleton). Multiple concurrent requests for the same computation may compute in parallel before one of them writes to the cache (this is acceptable; the alternative, cache stampede prevention with `SemaphoreSlim`, adds complexity). Once cached, subsequent requests are served instantly.

**HTTP-level caching** (`[ResponseCache]`): The counter GET endpoint uses `[ResponseCache(Duration = 0, NoStore = true)]` to explicitly instruct clients and proxies not to cache the response (because counter values change on every POST). For the computational endpoints, HTTP caching could be added with appropriate `Cache-Control` headers.

---

## API Endpoints

| Method | Route | Description | Rate Limiter |
|---|---|---|---|
| `POST` | `/api/workload/hash` | Compute SHA-256 hash for N iterations. Body: `{"iterations": 100000}` | fixed + concurrency |
| `POST` | `/api/workload/primes` | Find primes up to N using Sieve of Eratosthenes. Body: `{"limit": 100000}` | fixed + concurrency |
| `GET` | `/api/workload/counter/{name?}` | Read the current value of a named counter (default: "default") | fixed |
| `POST` | `/api/workload/counter/{name?}` | Atomically increment a named counter | fixed |
| `POST` | `/api/workload/external` | Simulate calling a flaky external service (retry + circuit breaker demo) | fixed |
| `GET` | `/health/live` | Liveness probe (always healthy) | none |
| `GET` | `/health/ready` | Readiness probe (healthy when running, unhealthy during startup/shutdown) | none |

### Example Requests

```bash
# Hash computation
curl -X POST http://localhost:5000/api/workload/hash \
  -H "Content-Type: application/json" \
  -d '{"iterations": 50000}'

# Prime computation
curl -X POST http://localhost:5000/api/workload/primes \
  -H "Content-Type: application/json" \
  -d '{"limit": 100000}'

# Increment counter
curl -X POST http://localhost:5000/api/workload/counter/my-counter

# Read counter
curl http://localhost:5000/api/workload/counter/my-counter

# External call with resilience
curl -X POST http://localhost:5000/api/workload/external

# Health checks
curl http://localhost:5000/health/live
curl http://localhost:5000/health/ready
```

### Example Responses

**Hash computation** (200 OK):
```json
{
  "algorithm": "SHA256",
  "iterations": 50000,
  "resultHash": "A1B2C3D4E5F6...",
  "elapsedMs": 42,
  "threadId": 14
}
```

**Counter increment** (200 OK):
```json
{
  "name": "my-counter",
  "value": 7
}
```

**External call success** (200 OK):
```json
{
  "success": true,
  "message": "External call succeeded",
  "attempts": 2,
  "elapsedMs": 340
}
```

**Rate limit exceeded** (429):
```json
{
  "type": "https://tools.ietf.org/html/rfc6585#section-4",
  "title": "Too Many Requests",
  "status": 429,
  "detail": "Rate limit exceeded. Please retry after a short delay."
}
```

---

## Configuration Reference

All settings in `appsettings.json` can be overridden via environment variables using `__` as the section separator.

```json
{
  "Workload": {
    "DefaultHashIterations": 100000,
    "MaxHashIterations": 10000000,
    "DefaultPrimeLimit": 100000,
    "MaxPrimeLimit": 10000000
  },
  "RateLimiting": {
    "PermitLimit": 100,
    "WindowSeconds": 60,
    "QueueLimit": 10,
    "ConcurrencyPermitLimit": 10,
    "ConcurrencyQueueLimit": 5
  },
  "Cache": {
    "DefaultTtlSeconds": 30,
    "MaxCacheSize": 1024
  },
  "ShutdownTimeoutSeconds": 10
}
```

| Setting | Environment Variable | Default | Description |
|---|---|---|---|
| `Workload:DefaultHashIterations` | `Workload__DefaultHashIterations` | 100,000 | Hash iterations when client does not specify |
| `Workload:MaxHashIterations` | `Workload__MaxHashIterations` | 10,000,000 | Upper bound to prevent abuse |
| `Workload:DefaultPrimeLimit` | `Workload__DefaultPrimeLimit` | 100,000 | Prime sieve limit when client does not specify |
| `Workload:MaxPrimeLimit` | `Workload__MaxPrimeLimit` | 10,000,000 | Upper bound to prevent abuse |
| `RateLimiting:PermitLimit` | `RateLimiting__PermitLimit` | 100 | Max requests per time window |
| `RateLimiting:WindowSeconds` | `RateLimiting__WindowSeconds` | 60 | Fixed window duration in seconds |
| `RateLimiting:QueueLimit` | `RateLimiting__QueueLimit` | 10 | Excess requests queued before rejection |
| `RateLimiting:ConcurrencyPermitLimit` | `RateLimiting__ConcurrencyPermitLimit` | 10 | Max simultaneous in-flight CPU requests |
| `RateLimiting:ConcurrencyQueueLimit` | `RateLimiting__ConcurrencyQueueLimit` | 5 | Excess concurrent requests queued before rejection |
| `Cache:DefaultTtlSeconds` | `Cache__DefaultTtlSeconds` | 30 | How long computed results stay cached |
| `ShutdownTimeoutSeconds` | `ShutdownTimeoutSeconds` | 10 | Grace period for in-flight requests during shutdown |

---

## Running the Application

### Prerequisites

- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) (8.0.420 or later)

### Build and Run

```bash
dotnet build
dotnet run --project src/ConcurrentApi
```

The API starts on `http://localhost:5000` by default. Swagger UI is available at `http://localhost:5000/swagger` in development mode.

### Environment Variable Override Example

```bash
# Override rate limit to 50 requests per 30-second window
RateLimiting__PermitLimit=50 RateLimiting__WindowSeconds=30 \
  dotnet run --project src/ConcurrentApi
```

---

## Running the Tests

```bash
dotnet test
```

### Test Suite

| Test | Type | What It Verifies |
|---|---|---|
| `ComputeHashAsync_ReturnsCorrectResult` | Unit | Hash computation produces valid output |
| `ComputeHashAsync_SameInput_ProducesSameOutput` | Unit | Deterministic results for same input |
| `ComputeHashAsync_HonoursCancellation` | Unit | Cancellation token stops work promptly |
| `ComputePrimesAsync_ReturnsCorrectResult` | Unit | Prime sieve produces correct count (25 primes below 100) |
| `ComputePrimesAsync_HonoursCancellation` | Unit | Cancellation token stops work promptly |
| `Increment_ReturnsIncrementedValue` | Unit | Basic counter increment works |
| `Get_ReturnsZeroForUnknownCounter` | Unit | Reading a nonexistent counter returns 0 |
| `GetAll_ReturnsAllCounters` | Unit | Multiple counters tracked independently |
| `ConcurrentIncrements_AreThreadSafe` | Unit | 100 threads x 1,000 increments = exactly 100,000 |
| `ParallelHashRequests_AllSucceed` | Integration | 10 simultaneous hash requests all return 200 OK |
| `ParallelCounterIncrements_AreAtomic` | Integration | 100 parallel POST requests produce exact count |
| `PrimeEndpoint_ReturnsCorrectResult` | Integration | End-to-end prime endpoint validation |
| `LivenessEndpoint_ReturnsHealthy` | Integration | `/health/live` returns 200 |
| `ReadinessEndpoint_ReturnsHealthy` | Integration | `/health/ready` returns 200 |
| `ConcurrencyLimiter_RejectsBeyondLimit` | Integration | Excess concurrent requests get 429 |

---

## Technology Stack

| Component | Technology | Version |
|---|---|---|
| Runtime | .NET | 8.0 (LTS) |
| Web framework | ASP.NET Core | 8.0 |
| Logging | Serilog + Serilog.Sinks.Console | 8.x / 6.x |
| Resilience | Microsoft.Extensions.Http.Resilience (Polly v8) | 8.x |
| API documentation | Swashbuckle (Swagger) | 10.x |
| Rate limiting | Microsoft.AspNetCore.RateLimiting | Built-in |
| Caching | Microsoft.Extensions.Caching.Memory | Built-in |
| Health checks | Microsoft.Extensions.Diagnostics.HealthChecks | Built-in |
| Test framework | xUnit | 2.5 |
| Test host | Microsoft.AspNetCore.Mvc.Testing | 8.0 |
| Assertions | FluentAssertions | 8.x |
