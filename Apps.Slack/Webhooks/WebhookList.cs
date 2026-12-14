using Apps.Slack.Webhooks.Handlers;
using Apps.Slack.Webhooks.Output;
using Apps.Slack.Webhooks.Payload;
using Blackbird.Applications.Sdk.Common.Webhooks;
using System.Net;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Blackbird.Applications.Sdk.Common.Invocation;
using Apps.Slack.Invocables;
using Apps.Slack.Models.Requests.Channel;
using Apps.Slack.Models.Requests.Thread;
using Apps.Slack.Models.Requests.Message;
using Blackbird.Applications.SDK.Extensions.FileManagement.Interfaces;
using Apps.Slack.Actions;
using Apps.Slack.Models.Responses.File;
using System.Linq;

namespace Apps.Slack.Webhooks;

[WebhookList]
public class WebhookList(InvocationContext invocationContext, IFileManagementClient fileManagementClient)
    : SlackInvocable(invocationContext)
{
    private static readonly HashSet<string> ThreadableSubtypes = new()
    {
        "bot_message",
        "file_share",
        "me_message",
        "thread_broadcast",
    };

    public static bool ContainsText(string? text, string value) =>
        text?.Contains(value, StringComparison.OrdinalIgnoreCase) == true;

    public static bool IsThreadable(ChannelFileMessageEvent messageEvent)
    {
        // No subtype = a normal user/bot message, always threadable
        if (string.IsNullOrEmpty(messageEvent.Subtype))
            return true;

        return ThreadableSubtypes.Contains(messageEvent.Subtype);
    }

    [Webhook("On app mentioned", typeof(AppMentionedHandler),
        Description = "Triggered when the app is mentioned (@Blackbird). Requires scopes: app_mentions:read, channels:history, groups:history, files:read, reactions:read")]
    public async Task<WebhookResponse<GetMessageFilesResponse>> AppMentioned(WebhookRequest webhookRequest,
        [WebhookParameter] WebhookChannelRequest input, [WebhookParameter] ThreadRequest thread)
    {
        InvocationContext.Logger?.LogInformation($"[SlackAppMentioned] Received. {Newtonsoft.Json.JsonConvert.SerializeObject(webhookRequest)}",
            Array.Empty<object>());
        try
        {
            var payload = JsonConvert.DeserializeObject<BasePayload<AppMentionedEvent>>(webhookRequest.Body.ToString()!);
            if (payload == null)
            {
                throw new Exception("No serializable payload was found in incoming request.");
            }

            var noFlightResponse = new WebhookResponse<GetMessageFilesResponse>
            {
                HttpResponseMessage = new HttpResponseMessage(HttpStatusCode.OK),
                ReceivedWebhookRequestType = WebhookRequestType.Preflight
            };

            if (input.ChannelIds?.Any() == true && !input.ChannelIds.Contains(payload.Event.Channel))
                return noFlightResponse;

            var messageWithoutMentionedUser = Regex.Replace(payload.Event.Text, "<@.+> ", "");

            var message = await GetMessage(payload.Event.Channel, payload.Event.Ts);
            if (message == null)
                return noFlightResponse;

            message.MessageText = messageWithoutMentionedUser;

            if (thread.ThreadTimestamp != null && thread.ThreadTimestamp != message?.ThreadTimestamp)
                return noFlightResponse;

            return new WebhookResponse<GetMessageFilesResponse>
            {
                HttpResponseMessage = new HttpResponseMessage(HttpStatusCode.OK),
                Result = message,
                ReceivedWebhookRequestType = WebhookRequestType.Default,
            };
        }
        catch (Exception e)
        {
            InvocationContext.Logger?.LogError($"[SlackAppMentioned] Error: {e.Message}; " +
                                               $"Body: {webhookRequest.Body}; " +
                                               $"Stack trace: {e.StackTrace}", []);
            throw;
        }
    }

    [Webhook("On message", typeof(ChannelMessageHandler), Description = "Triggered whenever any new message is posted. Requires scopes: channels:history, groups:history, files:read, reactions:read")]
    public async Task<WebhookResponse<GetMessageFilesResponse>> ChannelMessage(WebhookRequest webhookRequest,
        [WebhookParameter] OnMessageWebhookParameter input, [WebhookParameter] ChannelRequest channel,
        [WebhookParameter] ThreadRequest thread)
    {
        var payload =
            JsonConvert.DeserializeObject<BasePayload<ChannelFileMessageEvent>>(webhookRequest.Body.ToString());

        if (payload == null)
            throw new Exception("No serializable payload was found in incoming request.");

        var noFlightResponse = new WebhookResponse<GetMessageFilesResponse>
        {
            HttpResponseMessage = new HttpResponseMessage(HttpStatusCode.OK),
            ReceivedWebhookRequestType = WebhookRequestType.Preflight
        };

        if (channel.ChannelId != null && payload.Event.Channel != channel.ChannelId)
            return noFlightResponse;

        if (!IsThreadable(payload.Event))
            return noFlightResponse;

        var textFilter = input.MessageTextContains;
        var hasTextFilter = !string.IsNullOrEmpty(textFilter);

        var eventTextIsEmpty = string.IsNullOrEmpty(payload.Event.Text);
        if (hasTextFilter && !eventTextIsEmpty && !ContainsText(payload.Event.Text, textFilter!))
            return noFlightResponse;

        var message = await GetMessage(payload.Event.Channel, payload.Event.Ts);
        if (message == null)
            return noFlightResponse;

        if (hasTextFilter && eventTextIsEmpty && !ContainsText(message.MessageText, textFilter!))
            return noFlightResponse;

        var isReply = message.ThreadTimestamp != null;

        if (input.ReplyHandling == "no_replies" && isReply)
            return noFlightResponse;

        if (input.ReplyHandling == "only_replies" && !isReply)
            return noFlightResponse;

        var hasFiles = message.Files != null && message.Files.Any();

        if (input.TriggerOnlyOnFiles is true && !hasFiles)
            return noFlightResponse;

        if (thread.ThreadTimestamp != null && thread.ThreadTimestamp != message.ThreadTimestamp)
            return noFlightResponse;

        return new WebhookResponse<GetMessageFilesResponse>
        {
            HttpResponseMessage = new HttpResponseMessage(HttpStatusCode.OK),
            Result = message,
            ReceivedWebhookRequestType = WebhookRequestType.Default,
        };
    }

    [Webhook("On member joined channel", typeof(MemberJoinedChannelHandler),
        Description = "Triggered when a member joins a channel. Requires scopes: channels:read, groups:read")]
    public Task<WebhookResponse<MemberJoinedEvent>> MemberJoinedChannel(WebhookRequest webhookRequest)
    {
        var payload = JsonConvert.DeserializeObject<BasePayload<MemberJoinedEvent>>(webhookRequest.Body.ToString());

        if (payload == null)
            throw new Exception("No serializable payload was found in incoming request.");

        return Task.FromResult(new WebhookResponse<MemberJoinedEvent>
        {
            HttpResponseMessage = new HttpResponseMessage(HttpStatusCode.OK),
            Result = payload.Event,
        });
    }

    [Webhook("On reaction added", typeof(MessageReactionHandler),
        Description = "Triggered whenever someone reacts to a message with an emoji. Requires scopes: reactions:read, channels:history, groups:history, files:read ")]
    public async Task<WebhookResponse<ChannelMessageWithReaction>> MessageReaction(WebhookRequest webhookRequest,
        [WebhookParameter] ChannelRequest input, [WebhookParameter] OptionalEmojiInput emoji,
        [WebhookParameter] MessageRequest messageInput)
    {
        try
        {
            InvocationContext.Logger?.LogInformation(
                $"[SlackReaction] Received. BodyLength={webhookRequest.Body?.ToString()?.Length ?? 0}",
                Array.Empty<object>());

            InvocationContext.Logger?.LogError(
                $"[SlackReaction] Body: {webhookRequest.Body}",
                Array.Empty<object>());

            var payload = JsonConvert.DeserializeObject<BasePayload<MessageReactionEvent>>(webhookRequest.Body?.ToString() ?? string.Empty);

            if (payload == null)
                throw new Exception("No serializable payload was found in incoming request.");

            var noFlightResponse = new WebhookResponse<ChannelMessageWithReaction>
            {
                HttpResponseMessage = new HttpResponseMessage(HttpStatusCode.OK),
                ReceivedWebhookRequestType = WebhookRequestType.Preflight
            };

            InvocationContext.Logger?.LogInformation(
                $"[SlackReaction] Event ctx: type={payload.Event?.Type}, channel={payload.Event?.Item?.Channel}, ts={payload.Event?.Item?.Ts}, reaction={payload.Event?.Reaction}, user={payload.Event?.User}",
                Array.Empty<object>());

            if (!string.Equals(payload.Event?.Type, "reaction_added", StringComparison.OrdinalIgnoreCase))
            {
                InvocationContext.Logger?.LogInformation(
                    $"[SlackReaction] Filter: Unexpected event type. type={payload.Event?.Type}",
                    Array.Empty<object>());
                return noFlightResponse;
            }

            if (!string.IsNullOrWhiteSpace(input?.ChannelId) &&
                !string.Equals(input.ChannelId, payload.Event?.Item?.Channel, StringComparison.Ordinal))
            {
                InvocationContext.Logger?.LogInformation(
                    $"[SlackReaction] Filter: Channel mismatch. Config={input.ChannelId}; Event={payload.Event?.Item?.Channel}",
                    Array.Empty<object>());
                return noFlightResponse;
            }

            if (payload.Event?.Reaction?.Contains("::skin-tone-") == true)
            {
                var orig = payload.Event.Reaction;
                var index = payload.Event.Reaction.IndexOf("::skin-tone-", StringComparison.OrdinalIgnoreCase);
                payload.Event.Reaction = payload.Event.Reaction[..index];

                InvocationContext.Logger?.LogInformation(
                    $"[SlackReaction] Normalized reaction: {orig} -> {payload.Event.Reaction}",
                    Array.Empty<object>());
            }

            if (emoji?.Reactions != null && emoji.Reactions.Any() &&
                !emoji.Reactions.Contains(payload.Event?.Reaction))
            {
                InvocationContext.Logger?.LogInformation(
                    $"[SlackReaction] Filter: Emoji not allowed. Allowed=[{string.Join(",", emoji.Reactions)}]; Actual={payload.Event?.Reaction}",
                    Array.Empty<object>());
                return noFlightResponse;
            }

            if (emoji?.Reactions != null && !emoji.Reactions.Contains(payload.Event.Reaction))
                return noFlightResponse;

            if (!string.IsNullOrWhiteSpace(messageInput?.MessageTimestamp) &&
                messageInput.MessageTimestamp != payload.Event?.Item?.Ts)
                return noFlightResponse;

            InvocationContext.Logger?.LogInformation("[SlackReaction] Start get message", Array.Empty<object>());

            GetMessageFilesResponse? message = null;
            try
            {
                if (payload.Event?.Item?.Channel == null || payload.Event?.Item?.Ts == null)
                {
                    InvocationContext.Logger?.LogInformation(
                        "[SlackReaction] Filter: Missing event channel or timestamp",
                        Array.Empty<object>());
                    return noFlightResponse;
                }

                message = await GetMessage(payload.Event.Item.Channel, payload.Event.Item.Ts);
                if (message == null)
                    return noFlightResponse;
            }
            catch (Exception e)
            {
                InvocationContext.Logger?.LogError(
                    $"[SlackReaction] Error in get message: {e.Message} - {e.InnerException};",
                    Array.Empty<object>());
                throw;
            }

            return new WebhookResponse<ChannelMessageWithReaction>
            {
                HttpResponseMessage = new HttpResponseMessage(HttpStatusCode.OK),
                Result = new ChannelMessageWithReaction
                {
                    ReactionUserId = payload.Event.User,
                    Reaction = payload.Event.Reaction,
                    Message = message,
                },
                ReceivedWebhookRequestType = WebhookRequestType.Default,
            };
        }
        catch (Exception e)
        {
            InvocationContext.Logger?.LogError(
                $"[SlackReaction] Error: {e.Message}; Body: {webhookRequest.Body}; Stack: {e.StackTrace}",
                Array.Empty<object>());
            throw;
        }
    }

    private async Task<GetMessageFilesResponse?> GetMessage(string channel, string timestamp)
    {
        var actions = new MessageActions(InvocationContext, fileManagementClient);
        await Task.Delay(TimeSpan.FromSeconds(1));

        const int maxRetries = 3;

        for (var attempt = 0; attempt <= maxRetries; attempt++)
        {
            try
            {
                var message = await actions.GetMessageFiles(
                    new ChannelRequest { ChannelId = channel },
                    new GetMessageParameters { Timestamp = timestamp });

                if (message != null)
                    return message;
            }
            catch
            {
            }

            if (attempt < maxRetries)
                await Task.Delay(TimeSpan.FromSeconds(1));
        }

        InvocationContext.Logger?.LogInformation(
            $"[SlackWebhooks] Message could not be found after retrying. Channel={channel}; Timestamp={timestamp}",
            Array.Empty<object>());

        return null;
    }
}
