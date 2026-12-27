using System.Text.Json;
using Anthropic.Models.Messages;

namespace Bookstore.Api.Support;

// A thinking block is valid only after the exact system, tools and messages it was produced with.
// Every method here that changes the history therefore removes the thinking blocks of the turns it keeps.
public static class ConversationHistory
{
    // Cuts rarely and in one large step: nothing changes until maxTurns, then only the last keepTurns stay.
    public static IReadOnlyList<MessageParam> Trim(IReadOnlyList<MessageParam> messages, int maxTurns, int keepTurns)
    {
        List<int> turnStarts = [];
        for (int i = 0; i < messages.Count; i++)
        {
            if (StartsTurn(messages[i]))
            {
                turnStarts.Add(i);
            }
        }

        return turnStarts.Count <= maxTurns
            ? messages
            : WithoutThinking(messages.Skip(turnStarts[^keepTurns]));
    }

    public static IReadOnlyList<MessageParam> WithoutThinking(IEnumerable<MessageParam> messages)
    {
        List<MessageParam> result = [];
        foreach (MessageParam message in messages)
        {
            if (!message.TryPickAssistant(out AssistantMessageParam? assistant)
                || !assistant.Content.TryPickContentBlockParams(out IReadOnlyList<ContentBlockParam>? blocks))
            {
                result.Add(message);
                continue;
            }

            List<ContentBlockParam> kept = blocks.Where(block => !IsThinking(block)).ToList();
            // A turn cut off by max_tokens can hold thinking only; do not leave a message without content.
            result.Add(kept.Count > 0
                ? new AssistantMessageParam { Content = kept }
                : new AssistantMessageParam { Content = "[no answer]" });
        }

        return result;
    }

    // A user message with tool_result blocks continues a turn; every other user message starts one.
    private static bool StartsTurn(MessageParam message) =>
        message.TryPickUser(out UserMessageParam? user)
        && !(user.Content.TryPickContentBlockParams(out IReadOnlyList<ContentBlockParam>? blocks)
             && blocks.Any(block => TypeOf(block) == "tool_result"));

    private static bool IsThinking(ContentBlockParam block) => TypeOf(block) is "thinking" or "redacted_thinking";

    private static string? TypeOf(ContentBlockParam block) =>
        block.Json.TryGetProperty("type", out JsonElement type) ? type.GetString() : null;
}
