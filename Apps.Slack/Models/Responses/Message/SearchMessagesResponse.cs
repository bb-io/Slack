using Apps.Slack.Models.Entities;
using Blackbird.Applications.Sdk.Common;

namespace Apps.Slack.Models.Responses.Message;

public class SearchMessagesResponse
{
    public List<FoundMessageEntity> Messages { get; set; } = [];

    [Display("Total count")]
    public int TotalCount { get; set; }
}
