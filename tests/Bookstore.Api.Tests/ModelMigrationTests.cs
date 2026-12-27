using System.Text.Json;
using Anthropic;
using Anthropic.Core;
using Anthropic.Models.Beta;
using Anthropic.Models.Beta.Messages;
using Anthropic.Models.Messages;
using Bookstore.Api.Ai;
using Bookstore.Api.Assistant;
using Bookstore.Api.Catalog;
using Bookstore.Api.Ordering;
using Bookstore.Api.Reports;
using Bookstore.Api.Returns;
using Bookstore.Api.Support;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MessageCreateParams = Anthropic.Models.Messages.MessageCreateParams;

namespace Bookstore.Api.Tests;

public sealed class ModelMigrationTests
{
    // Sonnet 5.6 answers can start with a thinking block; its text is empty by default.
    private static string Answer(string text) => $$$"""
        {"id":"msg_{{{Guid.NewGuid():N}}}","type":"message","role":"assistant","model":"claude-sonnet-5-6",
         "content":[{"type":"thinking","thinking":"","signature":"sig-for-tests"},{"type":"text","text":{{{JsonSerializer.Serialize(text)}}}}],
         "stop_reason":"end_turn","stop_sequence":null,"usage":{"input_tokens":610,"output_tokens":85}}
        """;

    // The documented shape: HTTP 200, empty content, stop_details null, tokens billed.
    private const string SchemaFailed = """
        {"id":"msg_schema","type":"message","role":"assistant","model":"claude-sonnet-5-6",
         "content":[],"stop_reason":"schema_enforcement_failed","stop_sequence":null,"stop_details":null,
         "usage":{"input_tokens":610,"output_tokens":1024}}
        """;

    private const string DraftJson = """
        {"order_id":"1042","reason":"damaged","items":[{"title":"Dune","quantity":1}],"urgency":"normal","summary":"Dune arrived with a torn cover."}
        """;

    private static readonly IOptions<ClaudeOptions> Sonnet56 = Options.Create(new ClaudeOptions { Model = "claude-sonnet-5-6" });

    private static SupportChatService Support(FakeClaudeHandler handler, IConversationStore store, string policy = "# Policy") => new(
        handler.CreateClient(), store, new SupportKnowledge(policy, ["Fiction/Classics"]),
        new ClaudeUsageMeter(TestMeters.Factory), Sonnet56, NullLogger<SupportChatService>.Instance);

    [Fact]
    public async Task Extractor_SchemaFailed_SendsTheSameRequestOnceMore()
    {
        FakeClaudeHandler handler = new(SchemaFailed, Answer(DraftJson));
        ReturnRequestExtractor extractor = new(handler.CreateClient(), Sonnet56);

        ExtractionResult result = await extractor.ExtractAsync("Order 1042: Dune came with a torn cover.", CancellationToken.None);

        Assert.Equal(ReturnReason.Damaged, result.Draft!.Reason);
        Assert.Equal(2, handler.RequestBodies.Count);
        Assert.Equal(handler.RequestBodies[0], handler.RequestBodies[1]);
        Assert.Equal(1024 + 85, result.Usage.Output); // the failed attempt is billed too
    }

    [Fact]
    public async Task Extractor_SchemaFailedTwice_GivesUpWithoutParsing()
    {
        FakeClaudeHandler handler = new(SchemaFailed, SchemaFailed);
        ReturnRequestExtractor extractor = new(handler.CreateClient(), Sonnet56);

        ExtractionResult result = await extractor.ExtractAsync("...", CancellationToken.None);

        Assert.Null(result.Draft);
        Assert.Equal(ReplyOutcome.SchemaFailed, result.Outcome);
        Assert.Equal(ReturnRequestExtractor.MaxAttempts, handler.RequestBodies.Count);
    }

    [Fact]
    public async Task SupportChat_ThreeTurns_AreAppendOnly()
    {
        FakeClaudeHandler handler = new(Answer("First."), Answer("Second."), Answer("Third."));
        SupportChatService service = Support(handler, new InMemoryConversationStore());
        Guid id = Guid.NewGuid();

        await service.SendAsync(id, "Can I return a book?", null, CancellationToken.None);
        await service.SendAsync(id, "It arrived damaged.", "Offer a call back.", CancellationToken.None);
        await service.SendAsync(id, "Thanks.", null, CancellationToken.None);

        Assert.Null(PrefixCheck.FindProblem(handler.RequestBodies[0], handler.RequestBodies[1]));
        Assert.Null(PrefixCheck.FindProblem(handler.RequestBodies[1], handler.RequestBodies[2]));
        Assert.Contains("sig-for-tests", handler.RequestBodies[2]);
    }

    [Fact]
    public async Task SupportChat_NewPolicyText_DropsTheOldThinkingOnce()
    {
        FakeClaudeHandler handler = new(Answer("First."), Answer("Second."), Answer("Third."));
        InMemoryConversationStore store = new();
        Guid id = Guid.NewGuid();

        await Support(handler, store, "# Policy v1").SendAsync(id, "Can I return a book?", null, CancellationToken.None);
        SupportChatService afterDeployment = Support(handler, store, "# Policy v2");
        await afterDeployment.SendAsync(id, "It arrived damaged.", null, CancellationToken.None);
        await afterDeployment.SendAsync(id, "Thanks.", null, CancellationToken.None);

        Assert.DoesNotContain("sig-for-tests", handler.RequestBodies[1]);
        Assert.Contains("First.", handler.RequestBodies[1]);
        Assert.Null(PrefixCheck.FindProblem(handler.RequestBodies[0], handler.RequestBodies[1]));
        Assert.Null(PrefixCheck.FindProblem(handler.RequestBodies[1], handler.RequestBodies[2]));
        Assert.Contains("sig-for-tests", handler.RequestBodies[2]);
    }

    [Fact]
    public async Task AssistantAgent_ToolRounds_AreAppendOnly()
    {
        const string toolUse = """
            {"id":"msg_01","type":"message","role":"assistant","model":"claude-sonnet-5-6",
             "content":[{"type":"thinking","thinking":"","signature":"sig-for-tests"},
                        {"type":"tool_use","id":"toolu_01","name":"get_order_status","input":{"order_id":"1042"}}],
             "stop_reason":"tool_use","stop_sequence":null,"usage":{"input_tokens":900,"output_tokens":120}}
            """;
        FakeClaudeHandler handler = new(toolUse, Answer("Order 1042 has shipped."));
        AssistantAgent agent = new(handler.CreateClient(), new BookstoreTools(new InMemoryBookRepository(), new InMemoryOrderRepository()),
            Sonnet56, NullLogger<AssistantAgent>.Instance);

        await agent.AskAsync("Where is order 1042?", new CurrentCustomer(InMemoryOrderRepository.Ada), CancellationToken.None);

        Assert.Null(PrefixCheck.FindProblem(handler.RequestBodies[0], handler.RequestBodies[1]));
    }

    [Fact]
    public async Task AssistantAgent_SchemaFailedWithAToolCall_RunsNothingAndAsksAgain()
    {
        const string brokenToolCall = """
            {"id":"msg_01","type":"message","role":"assistant","model":"claude-sonnet-5-6",
             "content":[{"type":"tool_use","id":"toolu_01","name":"get_order_status","input":{"order_id":"1042"}}],
             "stop_reason":"schema_enforcement_failed","stop_sequence":null,"usage":{"input_tokens":900,"output_tokens":120}}
            """;
        FakeClaudeHandler handler = new(brokenToolCall, Answer("Could you share the order number?"));
        AssistantAgent agent = new(handler.CreateClient(), new BookstoreTools(new InMemoryBookRepository(), new InMemoryOrderRepository()),
            Sonnet56, NullLogger<AssistantAgent>.Instance);

        AgentAnswer answer = await agent.AskAsync("Where is my order?", new CurrentCustomer(InMemoryOrderRepository.Ada), CancellationToken.None);

        Assert.Empty(answer.ToolCalls);
        Assert.Equal(ReplyOutcome.Complete, answer.Outcome);
        Assert.Equal(handler.RequestBodies[0], handler.RequestBodies[1]);
    }

    private static List<MessageParam> History(int turns)
    {
        List<MessageParam> messages = [];
        for (int i = 1; i <= turns; i++)
        {
            messages.Add(new UserMessageParam { Content = $"Question {i}" });
            messages.Add(new AssistantMessageParam
            {
                Content = new List<ContentBlockParam>
                {
                    new ThinkingBlockParam { Thinking = "", Signature = $"sig-{i}" },
                    new TextBlockParam { Text = $"Answer {i}" },
                },
            });
        }

        return messages;
    }

    [Fact]
    public void Trim_UnderTheLimit_ReturnsTheSameHistory()
    {
        List<MessageParam> history = History(4);

        Assert.Same(history, ConversationHistory.Trim(history, maxTurns: 4, keepTurns: 2));
    }

    [Fact]
    public void Trim_OverTheLimit_KeepsTheLastTurnsWithoutThinking()
    {
        IReadOnlyList<MessageParam> trimmed = ConversationHistory.Trim(History(5), maxTurns: 4, keepTurns: 2);
        string json = JsonSerializer.Serialize(trimmed);

        Assert.Equal(4, trimmed.Count);
        Assert.Contains("Question 4", json);
        Assert.DoesNotContain("Question 3", json);
        Assert.Contains("Answer 5", json);
        Assert.DoesNotContain("sig-", json);
    }

    [Fact]
    public void Trim_WorksOnAHistoryLoadedFromJson()
    {
        // A conversation store that uses a database gives the messages back from JSON.
        List<MessageParam> loaded = JsonSerializer.Deserialize<List<MessageParam>>(JsonSerializer.Serialize(History(5)))!;

        IReadOnlyList<MessageParam> trimmed = ConversationHistory.Trim(loaded, maxTurns: 4, keepTurns: 2);

        Assert.Equal(4, trimmed.Count);
        Assert.DoesNotContain("sig-", JsonSerializer.Serialize(trimmed));
    }

    private static string Body(string system, IReadOnlyList<MessageParam> messages) =>
        JsonSerializer.Serialize(new MessageCreateParams
        {
            Model = "claude-sonnet-5-6", MaxTokens = 1024, System = system, Messages = messages,
        }.RawBodyData);

    [Fact]
    public void PrefixCheck_NamesWhatChanged()
    {
        List<MessageParam> turn1 = [new UserMessageParam { Content = "Question 1" }];
        List<MessageParam> turn2 = [.. History(1), new UserMessageParam { Content = "Question 2" }];
        List<MessageParam> edited = [new UserMessageParam { Content = "Question 1 (edited)" }, .. turn2.Skip(1)];

        Assert.Null(PrefixCheck.FindProblem(Body("Today is Monday.", turn1), Body("Today is Monday.", turn2)));
        Assert.Equal("system changed, but messages[1] still has a thinking block",
            PrefixCheck.FindProblem(Body("Today is Monday.", turn1), Body("Today is Tuesday.", turn2)));
        Assert.Equal("messages[0] changed, but messages[1] still has a thinking block",
            PrefixCheck.FindProblem(Body("Today is Monday.", turn1), Body("Today is Monday.", edited)));
    }

    [Fact]
    public async Task DropBlock_SendsTheSettingAndTheBetaHeader()
    {
        FakeClaudeHandler handler = new(Answer("ok"));

        Anthropic.Models.Beta.Messages.MessageCreateParams request = new()
        {
            Model = "claude-sonnet-5-6",
            MaxTokens = 4096,
            Thinking = new BetaThinkingConfigAdaptive
            {
                BlockBinding = new() { PrefixMismatchBehavior = BetaThinkingPrefixMismatchBehavior.DropBlock },
            },
            Messages = [new BetaUserMessageParam { Content = "..." }],
            Betas = [AnthropicBeta.ThinkingBindingControls2026_08_01],
        };
        await handler.CreateClient().Beta.Messages.Create(request);

        Assert.Equal("""{"type":"adaptive","block_binding":{"prefix_mismatch_behavior":"drop_block"}}""",
            JsonDocument.Parse(handler.RequestBodies[0]).RootElement.GetProperty("thinking").GetRawText());
        Assert.Contains("thinking-binding-controls-2026-08-01", handler.Requests[0].Headers.GetValues("anthropic-beta"));
    }

    [Fact]
    public void SalesReport_SendsEffortExplicitly()
    {
        Anthropic.Models.Beta.Messages.MessageCreateParams request =
            SalesReportService.BuildRequest([new BetaUserMessageParam { Content = "..." }], null, new SalesReportOptions());

        Assert.Equal("medium", JsonSerializer.SerializeToElement(request.RawBodyData)
            .GetProperty("output_config").GetProperty("effort").GetString());
    }

    // Keywords that the structured outputs page lists as supported; "nullable" or "x-order" would get a 400 on the 5.6 models.
    private static readonly HashSet<string> AllowedKeywords =
        ["type", "properties", "required", "additionalProperties", "items", "enum", "description", "anyOf", "$ref", "$defs", "const", "format", "default"];

    [Fact]
    public void Schemas_UseOnlyStandardKeywords()
    {
        List<JsonElement> schemas = [JsonSerializer.SerializeToElement(ClaudeJsonSchema.For<ReturnRequestDraft>())];
        schemas.AddRange(BookstoreTools.Definitions.Select(tool =>
            JsonSerializer.SerializeToElement(tool).GetProperty("input_schema")));

        Assert.All(schemas, schema => Assert.Empty(Keywords(schema).Except(AllowedKeywords)));
    }

    private static IEnumerable<string> Keywords(JsonElement schema)
    {
        foreach (JsonProperty keyword in schema.EnumerateObject())
        {
            yield return keyword.Name;

            IEnumerable<JsonElement> children = keyword.Name switch
            {
                "properties" or "$defs" => keyword.Value.EnumerateObject().Select(p => p.Value),
                "items" => [keyword.Value],
                "anyOf" => keyword.Value.EnumerateArray(),
                _ => [],
            };
            foreach (string name in children.SelectMany(Keywords))
            {
                yield return name;
            }
        }
    }
}
