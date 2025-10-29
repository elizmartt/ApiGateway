# 🚀 API Gateway - Hexagonal Architecture

A production-ready API Gateway built with .NET 8, implementing Hexagonal Architecture (Ports & Adapters) with rate limiting and Kafka event streaming. **No manual thread management** - everything uses async/await for optimal performance.

An **API Gateway** is a single entry point for all client requests. Instead of clients calling multiple backend services directly, they call the gateway, which routes requests to the appropriate services.

```
Frontend → API Gateway → Weather Service
                      → User Service  
                      → Payment Service
```

**Why Build This?**
-  **Single Entry Point** - Clients only need to know one URL
-  **Rate Limiting** - Prevent abuse (100 requests/minute per client)
-  **Security** - Centralized authentication/authorization
-  **Event Streaming** - All requests logged to Kafka for analytics
-  **Clean Architecture** - Easy to test, maintain, and extend

---

## Features

### Core Features
-  **Rate Limiting** - In-memory sliding window algorithm (100 req/min)
-  **Request Routing** - Dynamic routing to downstream services
-  **Kafka Integration** - Event streaming for all requests
-  **Health Checks** - `/gateway/health` endpoint for monitoring
-  **Rate Limit Info** - Clients can check remaining requests
-  **Async/Await** - No manual threads, highly efficient

### Architecture Features
-  **Hexagonal Architecture** - Clean separation of concerns
-  **Ports & Adapters** - Easy to swap implementations
-  **Testable** - Core has zero infrastructure dependencies
-  **Dependency Injection** - Loosely coupled components
-  **Domain-Driven Design** - Business logic isolated from infrastructure
<img width="1007" height="697" alt="image" src="https://github.com/user-attachments/assets/8b02687d-7b24-4078-a963-00835a173b86" />


##  Architecture

### Hexagonal Architecture Diagram

```
                    ┌─────────────────────────────────┐
                    │   INBOUND ADAPTERS (HTTP)       │
                    │   GatewayController.cs          │
                    │   (HTTP → Domain)               │
                    └──────────────┬──────────────────┘
                                   │
                                   ▼
              ┌────────────────────────────────────────┐
              │         PORTS (Interfaces)             │
              │  IRateLimiter, IMessagePublisher,      │
              │  IDownstreamService                    │
              └──────────────┬─────────────────────────┘
                             │
                             ▼
              ┌────────────────────────────────────────┐
              │         CORE (Business Logic)          │
              │       GatewayService.cs                │
              │  - Rate limiting orchestration         │
              │  - Request routing logic               │
              │  - Event publishing orchestration      │
              │  NO infrastructure dependencies!       │
              └──────────────┬─────────────────────────┘
                             │
                             ▼
              ┌────────────────────────────────────────┐
              │         PORTS (Interfaces)             │
              │  Contracts defined by Core             │
              └──────────────┬─────────────────────────┘
                             │
                             ▼
              ┌────────────────────────────────────────┐
              │    OUTBOUND ADAPTERS (Infrastructure)  │
              │                                        │
              │  InMemoryRateLimiter.cs                │
              │  (Domain → Memory)                     │
              │                                        │
              │  KafkaMessagePublisher.cs              │
              │  (Domain → Kafka)                      │
              │                                        │
              │  HttpDownstreamService.cs              │
              │  (Domain → HTTP Services)              │
              └────────────────────────────────────────┘
```

## 📁 Project Structure

```
ApiGateway/
│
├── Program.cs                          # Application entry point
├── appsettings.json                    # Configuration
├── docker-compose.yml                  # Kafka setup
│
├── Ports/                              # 🔌 INTERFACES (Contracts)
│   ├── IRateLimiter.cs                 # Rate limiting contract
│   ├── IMessagePublisher.cs            # Messaging contract
│   └── IDownstreamService.cs           # HTTP forwarding contract
│
├── Core/                               #  DOMAIN LOGIC
│   └── Services/
│       └── GatewayService.cs           # Business logic orchestration
│                                       # (Rate limit → Route → Forward → Publish)
│
├── Adapters/
│   │
│   ├── Inbound/                        #  INCOMING (HTTP → Domain)
│   │   └── Http/Controllers/
│   │       └── GatewayController.cs    # REST API endpoints
│   │
│   └── Outbound/                       #  OUTGOING (Domain → Infrastructure)
│       ├── RateLimiting/
│       │   └── InMemoryRateLimiter.cs  # Sliding window rate limiter
│       ├── Messaging/
│       │   └── KafkaMessagePublisher.cs # Kafka event publisher
│       └── Http/
│           └── HttpDownstreamService.cs # HTTP client for services
│
└── Tests/                              # (Add your tests here!)

### Request Flow

```
1. Client Request
   GET /gateway/api/weather
   X-Client-Id: eliza123
   
2. GatewayController (Inbound Adapter)
   - Extracts clientId from header
   - Creates ApiRequest (domain object)
   - Calls GatewayService
   
3. GatewayService (Core Logic)
   ├─ Step 1: Check Rate Limit
   │  └─ Calls: IRateLimiter.IsRequestAllowedAsync()
   │     └─ InMemoryRateLimiter checks if eliza123 has requests left
   │        Result:  Allowed (45/100 used)
   │
   ├─ Step 2: Find Route
   │  └─ Looks up: /api/weather → WeatherService at http://localhost:5001
   │
   ├─ Step 3: Forward Request
   │  └─ Calls: IDownstreamService.ForwardRequestAsync()
   │     └─ HttpDownstreamService makes HTTP call
   │        GET http://localhost:5001/weather
   │        Response: {"temp": 72, "condition": "sunny"}
   │
   └─ Step 4: Publish Event
      └─ Calls: IMessagePublisher.PublishEventAsync()
         └─ KafkaMessagePublisher sends to Kafka
            Topic: gateway-events
            Message: {requestId, clientId, statusCode, timestamp}
   
4. Return Response
   HTTP/1.1 200 OK
   X-RateLimit-Remaining: 55
   
   {
     "success": true,
     "message": "{\"temp\": 72, \"condition\": \"sunny\"}",
     "requestId": "abc-123"
   }
```

### Rate Limiting Algorithm

**Sliding Window:**
```
Window: 1 minute
Limit: 100 requests

Timeline:
├──────────────────────────────────┤
0s                               60s

Request 1 at 0s   → Count: 1   ✅ Allow
Request 2 at 5s   → Count: 2   ✅ Allow
...
Request 100 at 45s → Count: 100 ✅ Allow
Request 101 at 50s → Count: 100 ❌ DENY (rate limited!)

At 61s: Window expires, count resets to 0
```

### Kafka Event Publishing

**What Gets Published:**
```json
{
  "requestId": "abc-123",
  "clientId": "eliza123",
  "endpoint": "/api/weather",
  "statusCode": 200,
  "processedAt": "2025-10-28T20:00:00Z",
  "rateLimited": false
}
```

**Who Can Consume:**
- **Analytics Service** - Count requests per user/endpoint
- **Billing Service** - Charge users per API call
- **Monitoring Service** - Alert on errors (statusCode 500)
- **Audit Service** - Compliance logging

---

