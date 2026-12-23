using System.Text.Json.Serialization;

namespace NorthPole.Hotline.Messaging.Abstractions;

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true,
    Converters = [typeof(UtcMillisecondsConverter)]
)]
[JsonSerializable(typeof(BehaviourReport))]
internal sealed partial class BehaviourReportJsonContext : JsonSerializerContext;
