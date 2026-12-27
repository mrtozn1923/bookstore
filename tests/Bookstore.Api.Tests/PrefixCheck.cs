using System.Text.Json;

namespace Bookstore.Api.Tests;

// A local version of the API's prefix check: compares two consecutive request bodies of one conversation.
public static class PrefixCheck
{
    // Returns null when every thinking block in the later request still follows the same content; otherwise what changed.
    public static string? FindProblem(string earlierBody, string laterBody)
    {
        JsonElement earlier = JsonDocument.Parse(earlierBody).RootElement;
        JsonElement later = JsonDocument.Parse(laterBody).RootElement;
        JsonElement[] before = earlier.GetProperty("messages").EnumerateArray().ToArray();
        JsonElement[] after = later.GetProperty("messages").EnumerateArray().ToArray();

        string? changed = null;
        int firstChange = 0;
        foreach (string name in new[] { "tools", "system" })
        {
            if (!SameProperty(earlier, later, name))
            {
                changed ??= name;
            }
        }

        if (changed is null)
        {
            while (firstChange < before.Length && firstChange < after.Length
                   && JsonElement.DeepEquals(before[firstChange], after[firstChange]))
            {
                firstChange++;
            }

            if (firstChange == before.Length)
            {
                return null; // append-only: the earlier request is a prefix of the later one
            }

            changed = $"messages[{firstChange}]";
        }

        int invalid = Array.FindIndex(after, firstChange, HasThinking);
        return invalid < 0 ? null : $"{changed} changed, but messages[{invalid}] still has a thinking block";
    }

    private static bool SameProperty(JsonElement a, JsonElement b, string name)
    {
        bool inA = a.TryGetProperty(name, out JsonElement valueA);
        bool inB = b.TryGetProperty(name, out JsonElement valueB);
        return inA == inB && (!inA || JsonElement.DeepEquals(valueA, valueB));
    }

    private static bool HasThinking(JsonElement message) =>
        message.GetProperty("content") is { ValueKind: JsonValueKind.Array } content
        && content.EnumerateArray().Any(block =>
            block.GetProperty("type").GetString() is "thinking" or "redacted_thinking");
}
