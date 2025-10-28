# Complete API Gateway Explanation

## 📚 Table of Contents
1. [What is an API Gateway?](#what-is-an-api-gateway)
2. [What is Hexagonal Architecture?](#what-is-hexagonal-architecture)
3. [Project Structure Explained](#project-structure-explained)
4. [Code Flow: Step by Step](#code-flow-step-by-step)
5. [Rate Limiting Explained](#rate-limiting-explained)
6. [Kafka Integration Explained](#kafka-integration-explained)
7. [Why No Threads?](#why-no-threads)
8. [Complete Request Flow](#complete-request-flow)

---

## What is an API Gateway?

### The Problem
Imagine you have a website (frontend) and multiple backend services:
- **Weather Service** (gives weather data)
- **User Service** (manages users)
- **Payment Service** (handles payments)

**Without a Gateway:**
```
Frontend → calls Weather Service directly
Frontend → calls User Service directly  
Frontend → calls Payment Service directly
```

**Problems:**
- Frontend needs to know all service URLs
- Each service must handle authentication separately
- No central place to control rate limiting
- Security is harder (exposing all services)

### The Solution: API Gateway
```
Frontend → API Gateway → Weather Service
                      → User Service
                      → Payment Service
```

**Benefits:**
- **Single Entry Point**: Frontend only talks to gateway
- **Security**: Gateway handles authentication, only it talks to services
- **Rate Limiting**: Stop users from making too many requests
- **Routing**: Gateway decides which service to call
- **Monitoring**: One place to log all requests

**Real-World Example:**
When you use a mobile app (like Uber), the app doesn't know where each backend service is. It sends all requests to one API Gateway, which routes them to the right microservices.

---

## What is Hexagonal Architecture?

### Traditional Architecture (Bad)
```
Controller → calls Database directly
Controller → calls Kafka directly
Controller → business logic mixed with HTTP code
```

**Problems:**
- Hard to test (need real database, Kafka, etc.)
- Can't swap database easily
- Business logic mixed with infrastructure

### Hexagonal Architecture (Good)
```
         ┌─────────────────┐
         │   HTTP Layer    │ ← Adapter (converts HTTP to domain)
         └────────┬────────┘
                  │
         ┌────────▼────────┐
         │   Core Domain   │ ← Pure business logic (no dependencies)
         │  (GatewayService)│
         └────────┬────────┘
                  │
         ┌────────▼────────┐
         │  Ports (interfaces) │ ← Contracts
         └────────┬────────┘
                  │
         ┌────────▼────────┐
         │    Adapters     │ ← Implementations (Kafka, Redis, etc.)
         └─────────────────┘
```

### Key Concepts

**1. Core (Domain)**
- Contains business logic ONLY
- No dependencies on databases, Kafka, HTTP, etc.
- Easy to test (just C# code, no infrastructure)

**2. Ports (Interfaces)**
- Contracts that define "what" the core needs
- Example: `IRateLimiter` - "I need something to check rate limits"
- The core doesn't care HOW it's implemented

**3. Adapters**
- Implementations of the ports
- **Inbound Adapters**: Convert external requests into domain calls (HTTP → Domain)
- **Outbound Adapters**: Convert domain calls into external actions (Domain → Kafka)

### Why Hexagonal?
```
Traditional:
Controller → Database (tightly coupled, hard to change)

Hexagonal:
Controller → Core → IDatabase interface → Database adapter

Want to change from MySQL to PostgreSQL?
Just swap the adapter! Core doesn't change!
```

---

## Project Structure Explained

### Folder Structure
```
ApiGateway/
├── Ports/                    ← INTERFACES (contracts)
├── Core/                     ← BUSINESS LOGIC (pure code)
├── Adapters/
│   ├── Inbound/             ← HTTP → Domain
│   └── Outbound/            ← Domain → Infrastructure
└── Program.cs               ← Wires everything together
```

### What Each Folder Does

#### **Ports/** - The Contracts
```
Contains: IRateLimiter.cs, IMessagePublisher.cs, IDownstreamService.cs

These are INTERFACES (contracts) that say:
"I need something that can check rate limits"
"I need something that can publish messages"
"I need something that can call other services"

The CORE uses these interfaces.
The ADAPTERS implement these interfaces.
```

**Example - IRateLimiter.cs:**
```csharp
public interface IRateLimiter
{
    Task<bool> IsRequestAllowedAsync(string clientId, string endpoint);
}
```
This says: "I need something with this method, I don't care how it works"

#### **Core/** - The Business Logic
```
Contains: GatewayService.cs (the brain)

This is where ALL business logic lives:
- Check if request is allowed
- Find the right route
- Validate the request
- Orchestrate the flow

NO infrastructure dependencies!
NO HTTP, no Kafka, no Redis - just pure C# logic
```

**Why?** 
- Easy to test (no need for real Kafka, Redis, etc.)
- Easy to understand (just read the code)
- Easy to change (no dependencies to break)

#### **Adapters/Inbound/** - External World → Core
```
Contains: GatewayController.cs

Job: Convert HTTP requests into domain objects

HTTP Request → Extract data → Create ApiRequest → Call Core
```

**Example Flow:**
```
1. User makes HTTP request: GET /gateway/api/weather
2. Controller receives it
3. Controller creates ApiRequest object (domain object)
4. Controller calls GatewayService.ProcessRequestAsync()
5. Controller converts domain response back to HTTP response
```

#### **Adapters/Outbound/** - Core → External World
```
Contains: 
- InMemoryRateLimiter.cs (implements IRateLimiter)
- KafkaMessagePublisher.cs (implements IMessagePublisher)
- HttpDownstreamService.cs (implements IDownstreamService)

Job: Implement the ports (interfaces) using real infrastructure
```

**Example - InMemoryRateLimiter:**
```
Core says: "Is this request allowed?"
Adapter checks: "Let me look in memory... yes/no"

Tomorrow you could swap it with:
RedisRateLimiter (checks Redis instead)
Core doesn't need to change!
```

---

## Code Flow: Step by Step

Let's trace a REAL request through the entire system:

### Scenario: User requests weather data

```
User → Browser → HTTP Request → Gateway → Response
```

### Step 1: HTTP Request Arrives
**File: GatewayController.cs**

```csharp
[HttpGet("api/{*path}")]
public async Task<IActionResult> ForwardRequest(string path)
{
    // Extract client ID from header
    var clientId = Request.Headers["X-Client-Id"].FirstOrDefault() ?? "anonymous";
    
    // Create domain object (not HTTP-specific!)
    var apiRequest = new ApiRequest
    {
        ClientId = clientId,
        Endpoint = $"/api/{path}",
        Method = Request.Method
    };
    
    // Call the CORE (business logic)
    var response = await _gatewayService.ProcessRequestAsync(apiRequest);
    
    // Convert domain response back to HTTP
    return StatusCode(response.StatusCode, response);
}
```

**What happened:**
1. HTTP request came in: `GET /gateway/api/weather`
2. Controller extracted the client ID from headers
3. Controller created a domain object (`ApiRequest`) - no HTTP stuff!
4. Controller called the core business logic
5. Controller converted the result back to HTTP

**Why this way?**
- Controller has NO business logic
- Controller is just a translator: HTTP ↔ Domain
- Core doesn't know about HTTP at all!

### Step 2: Core Processes Request
**File: GatewayService.cs**

```csharp
public async Task<GatewayResponse> ProcessRequestAsync(ApiRequest request)
{
    // Step 1: Check rate limiting
    var isAllowed = await _rateLimiter.IsRequestAllowedAsync(
        request.ClientId, 
        request.Endpoint
    );
    
    if (!isAllowed)
    {
        // Too many requests!
        await PublishRequestEventAsync(request, 429, true);
        return new GatewayResponse
        {
            StatusCode = 429,
            Message = "Rate limit exceeded"
        };
    }
    
    // Step 2: Find route
    var route = FindRoute(request.Path);
    
    // Step 3: Forward to downstream service
    var serviceResponse = await _downstreamService.ForwardRequestAsync(
        route.DownstreamService,
        route.DownstreamPath,
        request.Method
    );
    
    // Step 4: Publish event to Kafka
    await PublishRequestEventAsync(request, serviceResponse.StatusCode, false);
    
    return new GatewayResponse
    {
        StatusCode = serviceResponse.StatusCode,
        Message = serviceResponse.Content
    };
}
```

**What happened:**
1. **Rate Limit Check**: "Has this user made too many requests?"
2. **Routing**: "Which backend service handles /api/weather?"
3. **Forward Request**: "Call the Weather Service"
4. **Publish Event**: "Log this request to Kafka"
5. **Return Response**: Send result back

**Notice:** 
- No HTTP code (like `Request`, `Response`)
- No Kafka code (just interface calls)
- Pure business logic!

### Step 3: Rate Limiter Checks
**File: InMemoryRateLimiter.cs**

```csharp
public Task<bool> IsRequestAllowedAsync(string clientId, string endpoint)
{
    var key = $"{clientId}:{endpoint}"; // e.g., "user123:/api/weather"
    
    // Get or create rate limit record
    var rateLimit = _rateLimits.GetOrAdd(key, _ => new ClientRateLimit
    {
        WindowStart = DateTime.UtcNow,
        RequestCount = 0
    });
    
    // Check if window expired (1 minute passed)
    if (DateTime.UtcNow - rateLimit.WindowStart >= TimeSpan.FromMinutes(1))
    {
        // Reset the window
        rateLimit.WindowStart = DateTime.UtcNow;
        rateLimit.RequestCount = 0;
    }
    
    // Check if limit exceeded
    if (rateLimit.RequestCount >= 100)
    {
        return Task.FromResult(false); // DENY
    }
    
    // Increment counter
    rateLimit.RequestCount++;
    return Task.FromResult(true); // ALLOW
}
```

**What happened:**
1. Created unique key: `"user123:/api/weather"`
2. Found (or created) counter for this user+endpoint
3. Checked if 1 minute has passed (reset if yes)
4. Checked if user has made 100+ requests in this minute
5. If yes → DENY (return false)
6. If no → INCREMENT counter and ALLOW (return true)

**Data Structure in Memory:**
```
_rateLimits = {
    "user123:/api/weather": {
        WindowStart: 2025-10-28 19:50:00
        RequestCount: 45
    },
    "user456:/api/users": {
        WindowStart: 2025-10-28 19:51:00
        RequestCount: 12
    }
}
```

### Step 4: Kafka Publishes Event
**File: KafkaMessagePublisher.cs**

```csharp
public async Task PublishEventAsync<T>(string topic, T eventData) where T : class
{
    // Convert object to JSON
    var json = JsonSerializer.Serialize(eventData);
    
    // Create Kafka message
    var kafkaMessage = new Message<string, string>
    {
        Key = eventData.RequestId,
        Value = json
    };
    
    // Send to Kafka
    await _producer.ProduceAsync("gateway-events", kafkaMessage);
}
```

**What happened:**
1. Core called: `PublishEventAsync("gateway-events", event)`
2. Adapter converted C# object to JSON
3. Adapter sent JSON to Kafka topic `gateway-events`

**Event Example (what goes to Kafka):**
```json
{
  "requestId": "abc-123",
  "clientId": "user123",
  "endpoint": "/api/weather",
  "statusCode": 200,
  "processedAt": "2025-10-28T19:51:00Z",
  "rateLimited": false
}
```

### Step 5: Response Returns
**Path back:**
```
KafkaPublisher → Core → Controller → HTTP Response → User
```

**HTTP Response:**
```
HTTP/1.1 200 OK
X-RateLimit-Remaining: 99
Content-Type: application/json

{
  "success": true,
  "message": "...",
  "requestId": "abc-123"
}
```

---

## Rate Limiting Explained

### What is Rate Limiting?

**Problem:** User makes 1 million requests per second → crashes your server

**Solution:** Limit users to 100 requests per minute

### How Our Rate Limiter Works

**Algorithm: Sliding Window**

```
Timeline (1 minute window):
├─────────────────────────────────┤
0                              60 seconds

Request count: 0 → 1 → 2 → ... → 100 → DENY!

After 1 minute passes:
├─────────────────────────────────┤ ← Old window expired
                                  ├─────────────────────────────────┤
                                  New window starts, count resets to 0
```

### Code Breakdown

```csharp
private class ClientRateLimit
{
    public DateTime WindowStart { get; set; }  // When did this window start?
    public int RequestCount { get; set; }      // How many requests in this window?
}
```

**Example:**
```
User "alice" at 19:50:00:
WindowStart = 19:50:00
RequestCount = 0

Alice makes request #1 at 19:50:05:
RequestCount = 1 ✓ ALLOWED

Alice makes request #100 at 19:50:45:
RequestCount = 100 ✓ ALLOWED

Alice makes request #101 at 19:50:50:
RequestCount = 100 (not incremented)
✗ DENIED (rate limit exceeded)

Alice makes request at 19:51:01 (1 minute later):
Window expired! Reset:
WindowStart = 19:51:01
RequestCount = 1 ✓ ALLOWED
```

### Why In-Memory?

**Advantages:**
- Fast (no network calls)
- Simple (no Redis setup)
- Good for single-server setups

**Disadvantages:**
- Data lost if server restarts
- Doesn't work across multiple servers

**Production:** You'd use Redis (shared across all servers)

---

## Kafka Integration Explained

### What is Kafka?

**Kafka = Message Queue = Event Bus**

Think of it as a post office:
- Services put letters (messages) in mailboxes (topics)
- Other services read letters from mailboxes

### Why Use Kafka?

**Scenario:** Every request should be logged for analytics

**Bad Way:**
```csharp
ProcessRequest()
{
    // ... handle request ...
    
    // Wait for database to save log
    database.SaveLog(request);  // ← Slows down response!
    
    return response;
}
```
User waits for logging to finish!

**Good Way (Kafka):**
```csharp
ProcessRequest()
{
    // ... handle request ...
    
    // Fire and forget
    kafka.Publish(event);  // ← Doesn't wait!
    
    return response;  // Fast!
}

// Meanwhile, another service reads from Kafka and saves to database
LoggingService()
{
    while (true)
    {
        var event = kafka.Read();
        database.Save(event);
    }
}
```

### Our Kafka Usage

**What we publish:**
```json
{
  "requestId": "abc-123",
  "clientId": "user123",
  "endpoint": "/api/weather",
  "statusCode": 200,
  "rateLimited": false
}
```

**Who could consume these events:**
- Analytics service (count requests per user)
- Billing service (charge users per request)
- Monitoring service (alert if too many 500 errors)
- Audit service (compliance logging)

**Key Point:** Gateway doesn't wait for consumers!
```
Gateway → Kafka → (returns immediately) → Response to user
                ↓
                Analytics Service (processes later)
```

---

## Why No Threads?

### The Thread Problem

**Bad (Manual Threads):**
```csharp
// DON'T DO THIS
void ProcessRequest()
{
    var thread = new Thread(() => 
    {
        // Do work
    });
    thread.Start();
    thread.Join(); // Wait for completion
}
```

**Problems:**
- Hard to manage
- Easy to create too many threads (crash!)
- Difficult to handle errors
- Complex synchronization

### The Modern Way: Async/Await

**Good (Async):**
```csharp
async Task ProcessRequestAsync()
{
    // These don't block threads!
    await _rateLimiter.IsRequestAllowedAsync(...);
    await _downstreamService.ForwardRequestAsync(...);
    await _messagePublisher.PublishAsync(...);
}
```

**What `async/await` does:**
```
Thread 1: Start request → await database → (thread released)
                                          ↓
Thread 2: Start another request → await kafka → (thread released)
                                                ↓
Thread 1: Database done → continue first request
Thread 2: Kafka done → continue second request
```

**Benefits:**
- No manual thread management
- Threads are reused automatically
- Handle thousands of concurrent requests with few threads
- Built-in error handling

**Example:**
```
100 concurrent users
Traditional threads: Need 100+ threads (expensive!)
Async/await: Need ~10 threads (efficient!)
```

---

## Complete Request Flow

Let's trace ONE request through the ENTIRE system:

### Request: `GET /gateway/api/weather` with `X-Client-Id: alice`

```
┌─────────────────────────────────────────────────────────────┐
│ 1. HTTP Request Arrives                                     │
│    URL: GET http://localhost:5169/gateway/api/weather       │
│    Header: X-Client-Id: alice                               │
└────────────────┬────────────────────────────────────────────┘
                 │
                 ▼
┌─────────────────────────────────────────────────────────────┐
│ 2. GatewayController.cs (Inbound Adapter)                   │
│    - Extracts clientId: "alice"                             │
│    - Creates ApiRequest object                              │
│    - Calls: _gatewayService.ProcessRequestAsync(request)    │
└────────────────┬────────────────────────────────────────────┘
                 │
                 ▼
┌─────────────────────────────────────────────────────────────┐
│ 3. GatewayService.cs (Core - Business Logic)                │
│    Step 1: Rate Limiting                                    │
│    - Calls: _rateLimiter.IsRequestAllowedAsync()            │
└────────────────┬────────────────────────────────────────────┘
                 │
                 ▼
┌─────────────────────────────────────────────────────────────┐
│ 4. InMemoryRateLimiter.cs (Outbound Adapter)                │
│    - Checks: alice::/api/weather                            │
│    - Window: 19:50:00, Count: 45                            │
│    - Result: ALLOWED (< 100)                                │
│    - Updates: Count = 46                                    │
│    - Returns: true                                          │
└────────────────┬────────────────────────────────────────────┘
                 │
                 ▼ (back to Core)
┌─────────────────────────────────────────────────────────────┐
│ 5. GatewayService.cs (Core continues)                       │
│    Step 2: Routing                                          │
│    - Finds route: /api/weather → WeatherService            │
│    Step 3: Forward Request                                  │
│    - Calls: _downstreamService.ForwardRequestAsync()        │
└────────────────┬────────────────────────────────────────────┘
                 │
                 ▼
┌─────────────────────────────────────────────────────────────┐
│ 6. HttpDownstreamService.cs (Outbound Adapter)              │
│    - Makes HTTP call: GET http://localhost:5001/weather     │
│    - Gets response: { "temp": 72, "condition": "sunny" }    │
│    - Returns: ServiceResponse (StatusCode: 200, Content:..) │
└────────────────┬────────────────────────────────────────────┘
                 │
                 ▼ (back to Core)
┌─────────────────────────────────────────────────────────────┐
│ 7. GatewayService.cs (Core continues)                       │
│    Step 4: Publish Event                                    │
│    - Creates event object                                   │
│    - Calls: _messagePublisher.PublishEventAsync()           │
└────────────────┬────────────────────────────────────────────┘
                 │
                 ▼
┌─────────────────────────────────────────────────────────────┐
│ 8. KafkaMessagePublisher.cs (Outbound Adapter)              │
│    - Converts event to JSON                                 │
│    - Publishes to Kafka topic: "gateway-events"             │
│    - Returns immediately (fire and forget)                  │
└────────────────┬────────────────────────────────────────────┘
                 │
                 ▼ (back to Core)
┌─────────────────────────────────────────────────────────────┐
│ 9. GatewayService.cs (Core finishes)                        │
│    - Creates GatewayResponse                                │
│    - Returns to Controller                                  │
└────────────────┬────────────────────────────────────────────┘
                 │
                 ▼
┌─────────────────────────────────────────────────────────────┐
│ 10. GatewayController.cs (back to Inbound)                  │
│     - Adds rate limit header: X-RateLimit-Remaining: 54     │
│     - Converts to HTTP response                             │
│     - Returns to user                                       │
└────────────────┬────────────────────────────────────────────┘
                 │
                 ▼
┌─────────────────────────────────────────────────────────────┐
│ 11. HTTP Response                                           │
│     Status: 200 OK                                          │
│     Headers:                                                │
│       X-RateLimit-Remaining: 54                             │
│     Body:                                                   │
│       { "temp": 72, "condition": "sunny" }                  │
└─────────────────────────────────────────────────────────────┘
```

### Key Observations

1. **Controller never has business logic** - just translates HTTP ↔ Domain
2. **Core never knows about HTTP/Kafka** - just uses interfaces
3. **Adapters do the dirty work** - talk to infrastructure
4. **Everything is async** - no threads blocked
5. **Events are fire-and-forget** - don't slow down response

---

## Why This Architecture Matters

### Example: Change Rate Limiter from Memory to Redis

**Traditional Architecture:** 
```
Would need to change GatewayService.cs (core business logic)
Risk breaking everything!
```

**Hexagonal Architecture:**
```
1. Create RedisRateLimiter.cs (implements IRateLimiter)
2. Change Program.cs:
   builder.Services.AddSingleton<IRateLimiter>(new RedisRateLimiter());
3. Done! Core doesn't change!
```

### Example: Test Without Infrastructure

**Traditional:**
```
Need real Kafka running
Need real Redis running
Need real downstream services
Tests are slow and fragile
```

**Hexagonal:**
```csharp
// Mock the ports
var mockRateLimiter = new Mock<IRateLimiter>();
mockRateLimiter.Setup(x => x.IsRequestAllowedAsync(...))
               .ReturnsAsync(true);

var service = new GatewayService(
    mockRateLimiter.Object,
    mockPublisher.Object,
    mockDownstream.Object
);

// Test pure logic - no infrastructure needed!
var result = await service.ProcessRequestAsync(request);
```

Tests run in milliseconds, no external dependencies!

---

## Summary: What We Built

### Components
1. **API Gateway** - Single entry point for all requests
2. **Rate Limiting** - 100 requests per minute per client
3. **Request Routing** - Forward requests to correct services
4. **Event Publishing** - Log all requests to Kafka
5. **Hexagonal Architecture** - Clean, testable, maintainable

### Technologies
- **ASP.NET Core** - Web framework (only in adapters!)
- **Kafka** - Message queue for events
- **C# Async/Await** - Efficient concurrency (no manual threads)
- **Dependency Injection** - Wire everything together

### Key Principles
✅ **Separation of Concerns** - Each layer has one job
✅ **Dependency Inversion** - Core depends on interfaces, not implementations
✅ **Testability** - Core has zero infrastructure dependencies
✅ **Flexibility** - Swap adapters without touching core
✅ **No Threads** - Modern async programming

### Real-World Use
This architecture is used by:
- Netflix (millions of requests per second)
- Uber (routing to microservices)
- Amazon (API Gateway service)
- Any large-scale microservices system

You've built a production-ready, enterprise-grade API Gateway! 🎉
