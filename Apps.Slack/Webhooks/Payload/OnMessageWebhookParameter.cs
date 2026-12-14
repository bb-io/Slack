using Apps.Slack.DataSourceHandlers.EnumDataHandlers;
using Blackbird.Applications.Sdk.Common;
using Blackbird.Applications.Sdk.Common.Dictionaries;

namespace Apps.Slack.Webhooks.Payload;

public class OnMessageWebhookParameter
{
    [Display("Message reply handling")]
    [StaticDataSource(typeof(ReplyTypeHandlerIDataSourceHandler))]
    public string? ReplyHandling { get; set; }

    [Display("Trigger only when message has files")]
    public bool? TriggerOnlyOnFiles { get; set; }

    [Display("Message text contains", Description = "Trigger only when the message text contains this text (case-insensitive)")]
    public string? MessageTextContains { get; set; }

    [Display("Is private channel")]
    public bool? IsPrivateChannel { get; set; }
}