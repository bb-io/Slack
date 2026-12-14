using Blackbird.Applications.Sdk.Common;

namespace Apps.Slack.Models.Requests.Message;

public class SearchMessagesParameters
{
    [Display("Message text contains", Description = "Return only messages whose text contains this value (case-insensitive). If empty, all messages in the period are returned")]
    public string? MessageTextContains { get; set; }

    [Display("Days back", Description = "How many days back to search. Defaults to 30")]
    public int? DaysBack { get; set; }
}
