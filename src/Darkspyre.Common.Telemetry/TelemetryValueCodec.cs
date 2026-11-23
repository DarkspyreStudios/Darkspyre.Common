using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Darkspyre.Common.Telemetry;

// Primitive shape/encoding only. The core owner validates attribution, policy and allowed operations.
internal static class TelemetryValueCodec
{
    internal const int MaximumNoticeBytes = 4096;
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        PropertyNameCaseInsensitive = false,
    };

    internal static bool TryCopy(TelemetryNotice notice, out TelemetryNotice copy)
    {
        copy = null!;
        if (notice?.Context is not { } context || !ValidTrace(context.TraceId) ||
            !ValidSpan(context.SpanId) || !ValidSpan(context.ParentSpanId)) return false;
        if (notice.InputLink is { } link &&
            (link.TraceId is null || link.SpanId is null || !ValidTrace(link.TraceId) || !ValidSpan(link.SpanId))) return false;

        // All strings have fixed identifier bounds before encoding. No arbitrary serializer/state enters this path.
        if (JsonSerializer.SerializeToUtf8Bytes(notice, Json).Length > MaximumNoticeBytes) return false;
        copy = notice with
        {
            Context = context with { },
            InputLink = notice.InputLink is { } input ? input with { } : null,
        };
        return true;
    }

    private static bool ValidTrace(string? value)
    {
        if (value is null) return true;
        if (value.Length != 32 || value.All(character => character == '0') || !value.All(char.IsAsciiHexDigit)) return false;
        _ = ActivityTraceId.CreateFromString(value.ToLowerInvariant().AsSpan());
        return true;
    }

    private static bool ValidSpan(string? value)
    {
        if (value is null) return true;
        if (value.Length != 16 || value.All(character => character == '0') || !value.All(char.IsAsciiHexDigit)) return false;
        _ = ActivitySpanId.CreateFromString(value.ToLowerInvariant().AsSpan());
        return true;
    }
}
