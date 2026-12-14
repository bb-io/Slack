namespace Apps.Slack.Models.Responses.Message;

public class ConversationHistoryDto
{
    public List<FileMessageDto> Messages { get; set; } = [];

    public PaginationMetadata? ResponseMetadata { get; set; }
}
