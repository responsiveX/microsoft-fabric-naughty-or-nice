namespace NorthPole.Hotline.Data.Abstractions;

/// <summary>Reads children from the Children's Registry.</summary>
public interface IChildRegistry
{
    /// <summary>
    /// Returns every child of a random sample of households in the country. Sampling households,
    /// not children, keeps all the siblings of each child in the result.
    /// </summary>
    Task<IReadOnlyList<RegistryChild>> SampleHouseholds(
        string countryCode,
        int householdCount,
        CancellationToken cancellationToken
    );

    /// <summary>Returns the child, or <see langword="null"/> if the registry has no such child.</summary>
    Task<RegistryChild?> GetChild(Guid childId, CancellationToken cancellationToken);
}
