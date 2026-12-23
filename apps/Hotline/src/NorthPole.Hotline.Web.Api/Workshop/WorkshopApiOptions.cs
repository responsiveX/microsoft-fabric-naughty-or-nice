namespace NorthPole.Hotline.Web.Api.Workshop;

/// <summary>Settings from the <c>WorkshopApi</c> configuration section that the endpoint reads.</summary>
public sealed class WorkshopApiOptions
{
    public const string SectionName = "WorkshopApi";

    /// <summary>
    /// When it has a value, the Workshop API returns 503 with this message, for the staged
    /// Chapter 9 outage. For example: <c>An elf tidied up the server room.</c>
    /// </summary>
    public string? OutageMessage { get; set; }
}
