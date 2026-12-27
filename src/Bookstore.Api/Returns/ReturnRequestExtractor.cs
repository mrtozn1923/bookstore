using System.Text.Json;
using Anthropic;
using Anthropic.Models.Messages;
using Bookstore.Api.Ai;
using Microsoft.Extensions.Options;

namespace Bookstore.Api.Returns;

public sealed record ExtractionResult(ReturnRequestDraft? Draft, ReplyOutcome Outcome, string? Problem, TokenUsage Usage);

public sealed class ReturnRequestExtractor(IAnthropicClient claude, IOptions<ClaudeOptions> options)
{
    // The SDK does not retry a 200 response; one more attempt, then a person looks at the request.
    public const int MaxAttempts = 2;

    private const string SystemPrompt = """
        You turn a customer's free-text return request for Bookstore, an online bookstore, into the given JSON structure.
        Use only what the customer wrote. If the order number is not in the text, use null; never invent one.
        Urgency is high only if the customer mentions a deadline or a damaged gift.
        """;

    // Built once: every change to the schema, descriptions included, makes the API compile it again.
    private static readonly JsonOutputFormat Format = new() { Schema = ClaudeJsonSchema.AsSchemaDictionary<ReturnRequestDraft>() };

    public MessageCreateParams BuildRequest(string customerText) => new()
    {
        Model = options.Value.Model,
        MaxTokens = 2048,
        System = SystemPrompt,
        OutputConfig = new OutputConfig { Format = Format, Effort = Effort.Low },
        Messages = [new UserMessageParam { Content = customerText }],
    };

    public async Task<ExtractionResult> ExtractAsync(string customerText, CancellationToken cancellationToken)
    {
        MessageCreateParams request = BuildRequest(customerText);
        ClaudeReply reply = ClaudeReplyReader.Read(await claude.Messages.Create(request, cancellationToken));
        TokenUsage usage = reply.Usage;

        for (int attempt = 2; reply.Outcome == ReplyOutcome.SchemaFailed && attempt <= MaxAttempts; attempt++)
        {
            // Send the same request again; the failed answer is not part of it.
            reply = ClaudeReplyReader.Read(await claude.Messages.Create(request, cancellationToken));
            // The failed attempt is billed too.
            usage += reply.Usage;
        }

        // Refusal, max_tokens and schema_enforcement_failed can leave text that does not match the schema; do not parse it.
        if (reply.Outcome != ReplyOutcome.Complete)
        {
            return new ExtractionResult(null, reply.Outcome, $"No structured output ({reply.Outcome}).", usage);
        }

        try
        {
            ReturnRequestDraft? draft = JsonSerializer.Deserialize<ReturnRequestDraft>(reply.LastText, ClaudeJsonSchema.SerializerOptions);
            return new ExtractionResult(draft, reply.Outcome, draft is null ? "Empty output." : null, usage);
        }
        catch (JsonException ex)
        {
            return new ExtractionResult(null, reply.Outcome, $"Output did not deserialize: {ex.Message}", usage);
        }
    }
}
