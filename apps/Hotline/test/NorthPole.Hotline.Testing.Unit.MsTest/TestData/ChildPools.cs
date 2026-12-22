using NorthPole.Hotline.Data.Abstractions;

namespace NorthPole.Hotline.Testing.Unit.MsTest.TestData;

/// <summary>Builds registry children for child pool tests.</summary>
internal static class ChildPools
{
    /// <summary>Creates households in a few cities, each with the same number of children.</summary>
    public static IReadOnlyList<RegistryChild> CreateChildren(int householdCount, int childrenPerHousehold)
    {
        Guid[] cityIds = [Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()];

        return Enumerable
            .Range(0, householdCount)
            .SelectMany(household =>
            {
                var householdId = Guid.NewGuid();
                var cityId = cityIds[household % cityIds.Length];

                return Enumerable
                    .Range(0, childrenPerHousehold)
                    .Select(_ => new RegistryChild(Guid.NewGuid(), householdId, cityId));
            })
            .ToArray();
    }
}
