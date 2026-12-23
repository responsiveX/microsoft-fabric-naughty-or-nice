using System.Text.Json.Serialization;

namespace NorthPole.Hotline.Messaging.Abstractions;

/// <summary>A scripted demo scenario that the presenters start on demand.</summary>
public enum DemoScenario
{
    [JsonStringEnumMemberName("siblingSpree")]
    SiblingSpree,

    [JsonStringEnumMemberName("bubbleFlip")]
    BubbleFlip,
}
