using System.Text.Json.Serialization;

namespace NorthPole.Hotline.Messaging.Abstractions;

/// <summary>A behaviour from the behaviour catalogue.</summary>
public enum BehaviourCode
{
    [JsonStringEnumMemberName("ateVegetables")]
    AteVegetables,

    [JsonStringEnumMemberName("wentToBedOnTime")]
    WentToBedOnTime,

    [JsonStringEnumMemberName("sharedToys")]
    SharedToys,

    [JsonStringEnumMemberName("helpedWithDishes")]
    HelpedWithDishes,

    [JsonStringEnumMemberName("tidiedRoom")]
    TidiedRoom,

    [JsonStringEnumMemberName("honestConfession")]
    HonestConfession,

    [JsonStringEnumMemberName("helpedNeighbour")]
    HelpedNeighbour,

    [JsonStringEnumMemberName("donatedToys")]
    DonatedToys,

    [JsonStringEnumMemberName("hidTheRemote")]
    HidTheRemote,

    [JsonStringEnumMemberName("refusedBedtime")]
    RefusedBedtime,

    [JsonStringEnumMemberName("borrowedSiblingLollies")]
    BorrowedSiblingLollies,

    [JsonStringEnumMemberName("tantrumInPublic")]
    TantrumInPublic,

    [JsonStringEnumMemberName("drewOnWall")]
    DrewOnWall,

    [JsonStringEnumMemberName("fibbedAboutHomework")]
    FibbedAboutHomework,

    [JsonStringEnumMemberName("brokeWindow")]
    BrokeWindow,

    [JsonStringEnumMemberName("unwrappedPresentsEarly")]
    UnwrappedPresentsEarly,

    [JsonStringEnumMemberName("lookedAtMeFunny")]
    LookedAtMeFunny,

    [JsonStringEnumMemberName("touchedMyStuff")]
    TouchedMyStuff,

    [JsonStringEnumMemberName("brokeMyFavouriteToy")]
    BrokeMyFavouriteToy,
}
