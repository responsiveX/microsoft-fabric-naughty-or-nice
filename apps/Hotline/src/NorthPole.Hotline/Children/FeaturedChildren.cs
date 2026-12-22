namespace NorthPole.Hotline.Children;

/// <summary>
/// The hand-placed children that the demo scenarios use. The generator gives them the same IDs
/// for every seed and every country.
/// </summary>
public static class FeaturedChildren
{
    /// <summary>Little Timmy, On the Bubble at 50.50.</summary>
    public static readonly Guid LittleTimmyId = Guid.Parse("00000000-0000-4000-8000-000000000001");

    public static readonly Guid LittleTimmyHouseholdId = Guid.Parse("00000000-0000-4000-8000-100000000001");

    /// <summary>Tilly, Big Bow at 88.00, and the target of her brother's reports.</summary>
    public static readonly Guid TillyId = Guid.Parse("00000000-0000-4000-8000-000000000002");

    /// <summary>Hamish, Tilly's younger brother and the serial reporter.</summary>
    public static readonly Guid HamishId = Guid.Parse("00000000-0000-4000-8000-000000000003");

    /// <summary>
    /// The households of all the featured children. Background reports skip them, so only the
    /// scenarios change these children's scores.
    /// </summary>
    public static IReadOnlySet<Guid> HouseholdIds { get; } = new HashSet<Guid>
    {
        LittleTimmyHouseholdId,
        Guid.Parse("00000000-0000-4000-8000-100000000002"), // Tilly and Hamish
        Guid.Parse("00000000-0000-4000-8000-100000000003"), // Jacko
        Guid.Parse("00000000-0000-4000-8000-100000000004"), // Kirra
    };
}
