using System.Collections.Frozen;
using NorthPole.Hotline.Messaging.Abstractions;

namespace NorthPole.Hotline.Behaviours;

/// <summary>The behaviours the Hotline reports, with their fixed severities.</summary>
public static class BehaviourCatalogue
{
    /// <summary>Good behaviours for background reports.</summary>
    public static IReadOnlyList<BehaviourDefinition> GoodDeeds { get; } =
    [
        Good(BehaviourCode.AteVegetables, "Ate vegetables without negotiating", 1),
        Good(BehaviourCode.WentToBedOnTime, "Went to bed on time", 1),
        Good(BehaviourCode.SharedToys, "Shared toys", 2),
        Good(BehaviourCode.HelpedWithDishes, "Helped with the dishes", 2),
        Good(BehaviourCode.TidiedRoom, "Tidied room without being asked", 2),
        Good(BehaviourCode.HonestConfession, "Owned up to a mistake", 3),
        Good(BehaviourCode.HelpedNeighbour, "Helped a neighbour", 4),
        Good(BehaviourCode.DonatedToys, "Gave toys to children in need", 5),
    ];

    /// <summary>Naughty behaviours for background reports.</summary>
    public static IReadOnlyList<BehaviourDefinition> NaughtyDeeds { get; } =
    [
        Naughty(BehaviourCode.HidTheRemote, "Hid the remote", 1),
        Naughty(BehaviourCode.RefusedBedtime, "Refused to go to bed", 1),
        Naughty(BehaviourCode.BorrowedSiblingLollies, "\"Borrowed\" a sibling's lollies", 2),
        Naughty(BehaviourCode.TantrumInPublic, "Had a tantrum at the shops", 2),
        Naughty(BehaviourCode.DrewOnWall, "Drew on the wall", 3),
        Naughty(BehaviourCode.FibbedAboutHomework, "Fibbed about homework", 3),
        Naughty(BehaviourCode.BrokeWindow, "Broke a window and hid the ball", 4),
        Naughty(BehaviourCode.UnwrappedPresentsEarly, "Unwrapped all the presents early", 5),
    ];

    /// <summary>Naughty behaviours that only the sibling spree uses.</summary>
    public static IReadOnlyList<BehaviourDefinition> SiblingSpreeDeeds { get; } =
    [
        Naughty(BehaviourCode.LookedAtMeFunny, "Looked at me funny", 1),
        Naughty(BehaviourCode.TouchedMyStuff, "Touched my stuff", 2),
        Naughty(BehaviourCode.BrokeMyFavouriteToy, "Broke my favourite toy", 3),
    ];

    // Declared after the lists, because static initializers run in declaration order.
    private static readonly FrozenDictionary<BehaviourCode, BehaviourDefinition> ByCode = GoodDeeds
        .Concat(NaughtyDeeds)
        .Concat(SiblingSpreeDeeds)
        .ToFrozenDictionary(behaviour => behaviour.Code);

    /// <summary>Returns the definition of a behaviour code.</summary>
    public static BehaviourDefinition Get(BehaviourCode code) =>
        ByCode.TryGetValue(code, out var behaviour)
            ? behaviour
            : throw new ArgumentOutOfRangeException(nameof(code), code, "The behaviour code is not in the catalogue.");

    private static BehaviourDefinition Good(BehaviourCode code, string description, int severity) =>
        new(code, BehaviourEventType.GoodDeedReported, description, severity);

    private static BehaviourDefinition Naughty(BehaviourCode code, string description, int severity) =>
        new(code, BehaviourEventType.NaughtyDeedReported, description, severity);
}
