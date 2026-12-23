using System.Text.Json.Serialization;

namespace NorthPole.Hotline.Messaging.Abstractions;

/// <summary>Who sent a behaviour report. Fabric gives each type its own trust weight.</summary>
public enum ReporterType
{
    [JsonStringEnumMemberName("scoutElf")]
    ScoutElf,

    [JsonStringEnumMemberName("teacher")]
    Teacher,

    [JsonStringEnumMemberName("parent")]
    Parent,

    [JsonStringEnumMemberName("grandparent")]
    Grandparent,

    [JsonStringEnumMemberName("sibling")]
    Sibling,

    [JsonStringEnumMemberName("self")]
    Self,
}
