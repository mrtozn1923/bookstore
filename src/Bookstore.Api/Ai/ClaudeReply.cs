using Anthropic.Models.Messages;

namespace Bookstore.Api.Ai;

public enum ReplyOutcome
{
    Complete,
    Truncated,
    Refused,
    NeedsTools,
    Paused,
    ContextWindowFull,
    SchemaFailed,
    Unknown,
}

public sealed record TokenUsage(long Input, long Output, long CacheRead, long CacheWrite, long Thinking, long CacheWrite1h = 0)
{
    public static TokenUsage operator +(TokenUsage a, TokenUsage b) => new(
        a.Input + b.Input, a.Output + b.Output, a.CacheRead + b.CacheRead,
        a.CacheWrite + b.CacheWrite, a.Thinking + b.Thinking, a.CacheWrite1h + b.CacheWrite1h);
}

public sealed record ClaudeReply(
    ReplyOutcome Outcome,
    string Text,
    string LastText,
    string? RefusalCategory,
    TokenUsage Usage,
    IReadOnlyList<ContentBlockParam> AssistantContent);

public static class ClaudeReplyReader
{
    public static ClaudeReply Read(Message message)
    {
        ReplyOutcome outcome = message.StopReason?.Value() switch
        {
            StopReason.EndTurn or StopReason.StopSequence => ReplyOutcome.Complete,
            StopReason.MaxTokens => ReplyOutcome.Truncated,
            StopReason.Refusal => ReplyOutcome.Refused,
            StopReason.ToolUse => ReplyOutcome.NeedsTools,
            StopReason.PauseTurn => ReplyOutcome.Paused,
            StopReason.ModelContextWindowExceeded => ReplyOutcome.ContextWindowFull,
            // HTTP 200 with content that must be thrown away; only the 5.6 models return it.
            StopReason.SchemaEnforcementFailed => ReplyOutcome.SchemaFailed,
            _ => ReplyOutcome.Unknown,
        };

        // Never assume content[0] is text: thinking or tool_use blocks can come first.
        List<string> texts = message.Content
            .Select(block => block.TryPickText(out TextBlock? textBlock) ? textBlock.Text : null)
            .OfType<string>()
            .ToList();

        Usage usage = message.Usage;
        TokenUsage tokens = new(
            usage.InputTokens,
            usage.OutputTokens,
            usage.CacheReadInputTokens ?? 0,
            usage.CacheCreationInputTokens ?? 0,
            usage.OutputTokensDetails?.ThinkingTokens ?? 0,
            usage.CacheCreation?.Ephemeral1hInputTokens ?? 0);

        // Echo the assistant turn back unchanged, thinking blocks included.
        List<ContentBlockParam> assistantContent = message.Content
            .Select(block => new ContentBlockParam(block.Json))
            .ToList();

        // Structured output is in the last text block; an earlier one can hold unfinished JSON.
        return new ClaudeReply(
            outcome,
            string.Concat(texts).Trim(),
            texts.LastOrDefault() ?? string.Empty,
            message.StopDetails?.Category?.Raw(),
            tokens,
            assistantContent);
    }
}
