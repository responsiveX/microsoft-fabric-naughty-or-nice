namespace NorthPole.Hotline.Web.Api.Endpoints;

/// <summary>Reports sent and failed since the app started.</summary>
public sealed record PublisherStatus(long SentEventCount, long FailedEventCount);
