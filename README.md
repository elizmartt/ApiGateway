# API Gateway - Hexagonal Architecture

A production-ready API Gateway implementation using Hexagonal Architecture (Ports & Adapters), with rate limiting and Kafka event publishing.

## 🏗️ Architecture Overview

```
┌─────────────────────────────────────────────────────────────┐
│                   Inbound Adapters (HTTP)                   │
│              GatewayController.cs (REST API)                │
└────────────────────────┬────────────────────────────────────┘
                         │
                         ▼
┌─────────────────────────────────────────────────────────────┐
│                      Core Domain                            │
│   GatewayService.cs (Business Logic - No Dependencies)      │
│   Entities: ApiRequest, RouteConfig, RequestProcessedEvent  │
└───┬─────────────────┬─────────────────┬─────────────────────┘
    │                 │                 │
    │ Uses Ports      │ Uses Ports      │ Uses Ports
    ▼                 ▼                 ▼
┌───────────────┐ ┌──────────────┐ ┌──────────────────────┐
│ IRateLimiter  │ │ IMessagePub  │ │ IDownstreamService   │
└───┬───────────┘ └──┬───────────┘ └──┬───────────────────┘
    │                │                 │
    ▼                ▼                 ▼
┌─────────────────────────────────────────────────────────────┐
│              Outbound Adapters (Infrastructure)             │
│  InMemoryRateLimiter | KafkaMessagePublisher |             │
│                    HttpDownstreamService                    │
└─────────────────────────────────────────────────────────────┘
```

## 📁 Project Structure

```
ApiGateway/
├── Adapters/
│   ├── Inbound/
│   │   └── Http/
│   │       └── Controllers/
│   │           └── GatewayController.cs     # HTTP → Domain
│   └── Outbound/
│       ├── RateLimiting/
│       │   └── InMemoryRateLimiter.cs       # Domain → Rate Limiter
│       ├── Messaging/
│       │   └── KafkaMessagePublisher.cs     # Domain → Kafka
│       └── Http/
│           └── HttpDownstreamService.cs     # Domain → HTTP Clients
├── Core/
│   ├── Entities/
│   │   └── DomainEntities.cs                # ApiRequest, Client, etc.
│   └── Services/
│       └── GatewayService.cs                # Business Logic
├── Ports/
│   ├── IRateLimiter.cs                      # Rate limiting contract
│   ├── IMessagePublisher.cs                 # Messaging contract
│   └── IDownstreamService.cs                # Downstream calls contract
├── Program.cs                               # Startup & DI wiring
├── appsettings.json                         # Configuration
└── ApiGateway.csproj                        # NuGet packages
```

## 🚀 Getting Started

### Prerequisites

- .NET 8 SDK
- Kafka (running on localhost:9092)
- Downstream services (or use mock endpoints)

### Run the Gateway

```bash
# Restore packages
dotnet restore

# Run the application
dotnet run

# Gateway will start on http://localhost:5000
```

### Test Requests

```bash
# Health check
curl http://localhost:5000/gateway/health

# Forward request (include client ID header)
curl -H "X-Client-Id: client123" \
     http://localhost:5000/gateway/api/weather

# Check rate limit info
curl -H "X-Client-Id: client123" \
     http://localhost:5000/gateway/ratelimit?endpoint=/api/weather
```

## 🔧 Configuration

Edit `appsettings.json`:

```json
{
  "Kafka": {
    "BootstrapServers": "localhost:9092"
  },
  "Services": {
    "WeatherService": "http://localhost:5001",
    "UserService": "http://localhost:5002"
  },
  "RateLimit": {
    "RequestsPerMinute": 100
  }
}
```

## 📊 How It Works

1. **Client sends request** → GatewayController (Inbound Adapter)
2. **Controller extracts data** → Creates ApiRequest (Domain Entity)
3. **Calls GatewayService** → Core business logic executes:
   - Checks rate limit via IRateLimiter port
   - Routes to correct downstream service via IDownstreamService port
   - Publishes events to Kafka via IMessagePublisher port
4. **Returns response** → Back through controller to client

## 🎯 Key Benefits

- ✅ **No threads** - All async/await, no manual threading
- ✅ **Testable** - Core has zero infrastructure dependencies
- ✅ **Flexible** - Swap adapters without changing core logic
- ✅ **Clean** - Clear separation of concerns
- ✅ **Production-ready** - Rate limiting, event sourcing, error handling

## 📝 Rate Limiting

- **Algorithm**: Sliding window (1 minute)
- **Default**: 100 requests per minute per client
- **Storage**: In-memory (can swap for Redis adapter)
- **Headers**: `X-RateLimit-Remaining` in responses

## 📨 Kafka Events

Events published to `gateway-events` topic:

```json
{
  "requestId": "guid",
  "clientId": "client123",
  "endpoint": "/api/weather",
  "statusCode": 200,
  "processedAt": "2025-10-28T10:30:00Z",
  "rateLimited": false
}
```

## 🔄 Adding New Adapters

### Example: Redis Rate Limiter

1. Create `RedisRateLimiter.cs` implementing `IRateLimiter`
2. Register in `Program.cs`:

```csharp
builder.Services.AddSingleton<IRateLimiter>(
    new RedisRateLimiter("localhost:6379"));
```

No changes needed in Core!

## 🧪 Testing

The hexagonal architecture makes testing easy:

```csharp
// Mock the ports
var mockRateLimiter = new Mock<IRateLimiter>();
var mockPublisher = new Mock<IMessagePublisher>();
var mockDownstream = new Mock<IDownstreamService>();

// Test core logic in isolation
var service = new GatewayService(
    mockRateLimiter.Object,
    mockPublisher.Object,
    mockDownstream.Object
);

// Pure business logic testing - no HTTP, no Kafka, no infrastructure!
```

## 📦 Dependencies

- **Confluent.Kafka** - Kafka client
- **ASP.NET Core** - Web framework (only in adapters)
- **Core has ZERO external dependencies** ✨

## 🎓 Design Principles

1. **Dependency Inversion** - Core depends on interfaces, not implementations
2. **Single Responsibility** - Each adapter does one thing
3. **Open/Closed** - Add adapters without modifying core
4. **Interface Segregation** - Small, focused port interfaces
5. **No threads** - Async/await for all I/O operations
