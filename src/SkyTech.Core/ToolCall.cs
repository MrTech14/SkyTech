using System.Text.Json.Nodes;

namespace SkyTech.Core;

public sealed record ToolCall(string Id, string Name, JsonObject Args);
