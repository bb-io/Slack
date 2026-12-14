using Apps.Slack.Extensions;
using Blackbird.Applications.Sdk.Common;

namespace Apps.Slack.Models.Entities;

public class FoundMessageEntity
{
    [Display("Message text")]
    public string? MessageText { get; set; }

    [Display("Message permalink")]
    public string? Permalink { get; set; }

    [Display("Sender user ID")]
    public string? User { get; set; }

    [Display("Message timestamp")]
    public string Timestamp { get; set; } = string.Empty;

    [Display("Message timestamp (Datetime)")]
    public DateTime TimestampDateTime => Timestamp.ToDateTime();

    [Display("Thread timestamp")]
    public string? ThreadTimestamp { get; set; }

    [Display("Channel ID")]
    public string ChannelId { get; set; } = string.Empty;
}
