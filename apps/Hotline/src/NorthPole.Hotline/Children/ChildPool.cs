using NorthPole.Hotline.Data.Abstractions;

namespace NorthPole.Hotline.Children;

/// <summary>
/// The sample of registry children that background reports are about. The pool leaves out the
/// featured households, so background reports never change the scores the scenarios rely on.
/// </summary>
public sealed class ChildPool
{
    // Enough tries to find a child from another household unless nearly the whole pool is one household.
    private const int MaxOtherHouseholdAttempts = 20;

    private readonly RegistryChild[] _children;
    private readonly Dictionary<Guid, RegistryChild[]> _childrenByHousehold;

    public ChildPool(IEnumerable<RegistryChild> children)
    {
        ArgumentNullException.ThrowIfNull(children);

        _children = children
            .Where(child => !FeaturedChildren.HouseholdIds.Contains(child.HouseholdId))
            .ToArray();
        _childrenByHousehold = _children
            .GroupBy(child => child.HouseholdId)
            .ToDictionary(household => household.Key, household => household.ToArray());
    }

    public static ChildPool Empty { get; } = new([]);

    public int Count => _children.Length;

    /// <summary>Returns a uniformly random child.</summary>
    /// <exception cref="InvalidOperationException">The pool is empty.</exception>
    public RegistryChild PickChild(Random random)
    {
        ArgumentNullException.ThrowIfNull(random);

        return _children.Length == 0
            ? throw new InvalidOperationException("The child pool is empty.")
            : _children[random.Next(_children.Length)];
    }

    /// <summary>
    /// Returns a random child from the same household, or <see langword="null"/> when the child
    /// has no siblings in the pool.
    /// </summary>
    public RegistryChild? PickSibling(RegistryChild child, Random random)
    {
        ArgumentNullException.ThrowIfNull(child);
        ArgumentNullException.ThrowIfNull(random);

        if (!_childrenByHousehold.TryGetValue(child.HouseholdId, out var household) || household.Length < 2)
        {
            return null;
        }

        // Pick from all positions but the last. If that is the child itself, take the last one
        // instead. Each sibling then has the same chance.
        var candidate = household[random.Next(household.Length - 1)];

        return candidate.Id == child.Id
            ? household[^1]
            : candidate;
    }

    /// <summary>
    /// Returns a random child from a different household, or <see langword="null"/> when none is
    /// found. Sibling reports from such a child must fail sibling verification.
    /// </summary>
    public RegistryChild? PickChildFromAnotherHousehold(RegistryChild child, Random random)
    {
        ArgumentNullException.ThrowIfNull(child);
        ArgumentNullException.ThrowIfNull(random);

        if (_childrenByHousehold.Count < 2)
        {
            return null;
        }

        for (var attempt = 0; attempt < MaxOtherHouseholdAttempts; attempt++)
        {
            var candidate = PickChild(random);
            if (candidate.HouseholdId != child.HouseholdId)
            {
                return candidate;
            }
        }

        return null;
    }
}
