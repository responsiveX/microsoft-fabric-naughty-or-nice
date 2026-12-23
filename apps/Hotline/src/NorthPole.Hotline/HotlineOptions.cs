using System.ComponentModel.DataAnnotations;

namespace NorthPole.Hotline;

/// <summary>Settings from the <c>Hotline</c> configuration section (<c>Hotline__*</c> app settings).</summary>
public sealed class HotlineOptions
{
    public const string SectionName = "Hotline";

    /// <summary>ISO 3166-1 alpha-2 code of the country the Hotline reports on, for example <c>AU</c>.</summary>
    [Required]
    [RegularExpression("^[A-Z]{2}$")]
    public string CountryCode { get; set; } = string.Empty;

    /// <summary>Shortest random delay between two background reports, in milliseconds.</summary>
    [Range(1, 3_600_000)]
    public int MinDelayMilliseconds { get; set; } = 150;

    /// <summary>
    /// Longest random delay between two background reports, in milliseconds. Must not be less
    /// than <see cref="MinDelayMilliseconds"/>. The defaults give about 3 reports each second.
    /// </summary>
    [Range(1, 3_600_000)]
    public int MaxDelayMilliseconds { get; set; } = 500;

    /// <summary>Whether background reports start when the app starts.</summary>
    public bool BackgroundEnabled { get; set; } = true;

    /// <summary>Share of background reports that are good, from 0 to 1.</summary>
    [Range(0.0, 1.0)]
    public double GoodDeedShare { get; set; } = 0.7;

    /// <summary>Share of sibling reports that come from a child in another household, from 0 to 1.</summary>
    [Range(0.0, 1.0)]
    public double InvalidSiblingShare { get; set; } = 0.1;

    /// <summary>Number of households in the child pool.</summary>
    [Range(1, 1_000_000)]
    public int HouseholdPoolSize { get; set; } = 25_000;

    /// <summary>
    /// Minutes between child pool refreshes. 0 loads the pool at startup only, which lets the
    /// serverless registry database pause.
    /// </summary>
    [Range(0, 10_080)]
    public int PoolRefreshMinutes { get; set; }

    public SiblingSpreeOptions SiblingSpree { get; set; } = new();

    public BubbleFlipOptions BubbleFlip { get; set; } = new();
}
