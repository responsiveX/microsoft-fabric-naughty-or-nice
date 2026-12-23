using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace NorthPole.Hotline.Messaging.Abstractions;

/// <summary>
/// Writes an instant as UTC with exactly three fraction digits and a <c>Z</c> suffix, for example
/// <c>2026-12-01T04:12:09.512Z</c>. The default converter writes <c>+00:00</c> and a variable
/// number of fraction digits, which the schema does not allow.
/// </summary>
internal sealed class UtcMillisecondsConverter : JsonConverter<DateTimeOffset>
{
    private const string Format = "yyyy-MM-dd'T'HH:mm:ss.fff'Z'";

    public override DateTimeOffset Read(
        ref Utf8JsonReader reader,
        Type typeToConvert,
        JsonSerializerOptions options
    ) => reader.GetDateTimeOffset();

    public override void Write(
        Utf8JsonWriter writer,
        DateTimeOffset value,
        JsonSerializerOptions options
    ) => writer.WriteStringValue(value.UtcDateTime.ToString(Format, CultureInfo.InvariantCulture));
}
