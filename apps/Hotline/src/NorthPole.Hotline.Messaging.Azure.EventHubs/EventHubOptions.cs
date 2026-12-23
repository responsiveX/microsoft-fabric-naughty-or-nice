using System.ComponentModel.DataAnnotations;

namespace NorthPole.Hotline.Messaging.Azure.EventHubs;

/// <summary>Settings from the <c>EventHub</c> configuration section (<c>EventHub__*</c> app settings).</summary>
public sealed class EventHubOptions
{
    public const string SectionName = "EventHub";

    /// <summary>The namespace host name, for example <c>&lt;eventHubNamespaceName&gt;.servicebus.windows.net</c>.</summary>
    [Required]
    public string FullyQualifiedNamespace { get; set; } = string.Empty;

    /// <summary>The event hub, for example <c>behaviour-reports</c>.</summary>
    [Required]
    public string Name { get; set; } = string.Empty;
}
