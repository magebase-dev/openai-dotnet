# langmesh OpenAI (C# / .NET)

Drop-in replacement for the OpenAI .NET client with automatic cost optimization and telemetry.

## Installation

```bash
dotnet add package langmesh.OpenAI
```

## Usage

Change one line of code:

```csharp
// Before
using Azure.AI.OpenAI;

// After
using langmesh.OpenAI;

var client = new OpenAIClient(apiKey);

// Everything works exactly the same!
var response = await client.GetChatCompletionsAsync(
    "gpt-4o",
    new ChatCompletionsOptions
    {
        Messages = { new ChatMessage(ChatRole.User, "Hello!") }
    }
);
```

That's it. No configuration needed.

## What It Does

### Telemetry (Always On)

- Tracks token usage, cost, and latency
- Privacy-preserving (no prompts sent by default)
- Zero performance impact (async)
- Never breaks your app (fail-safe)

### Cost Optimization (Opt-In)

When you enable policies in the langmesh dashboard:

- Automatic model downgrading for simple queries
- Retry storm suppression
- Exact Cache (identical requests)
- Semantic Deduplication (high-threshold reuse)
- Semantic Answer Cache (advanced, opt-in)
- Token optimization

## Configuration

### Required

```bash
set langmesh_API_KEY=sk_live_...  # Get from dashboard.langmesh.ai
```

### Optional

```bash
set langmesh_PROXY_ENABLED=true  # Enable when policies require routing
set langmesh_BASE_URL=https://api.langmesh.ai/v1/openai  # Custom proxy URL
```

## Migration Path

1. **Install** - `dotnet add package langmesh.OpenAI`
2. **Replace using** - Change to `langmesh.OpenAI`
3. **Set API key** - `set langmesh_API_KEY=sk_live_...`
4. **See savings** - Visit dashboard.langmesh.ai
5. **Enable policies** - When ready, `set langmesh_PROXY_ENABLED=true`

## Guarantees

✅ Drop-in replacement - works identically
✅ No behavior changes without opt-in
✅ Fail-safe - errors don't break your app
✅ Reversible - remove anytime
✅ Privacy-first - no prompts sent by default

## License

MIT
