using System.Text.Json.Serialization;

namespace NorthPole.Hotline.Messaging.Abstractions;

/// <summary>Whether a behaviour report raises or lowers the child's score.</summary>
public enum BehaviourEventType
{
    [JsonStringEnumMemberName("goodDeedReported")]
    GoodDeedReported,

    [JsonStringEnumMemberName("naughtyDeedReported")]
    NaughtyDeedReported,
}
