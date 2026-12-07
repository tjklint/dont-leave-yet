using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Jellyfin.Plugin.DontLeaveYet.Risk;
using Jellyfin.Plugin.DontLeaveYet.Timestamps;

namespace Jellyfin.Plugin.DontLeaveYet.Segments;

/// <summary>
/// Rewrites the body of <c>GET /MediaSegments/{itemId}</c> so every Outro stops at the scenes.
/// Other segment types and fields are passed through untouched.
/// </summary>
public static class SegmentResponseRewriter
{
    /// <summary>
    /// Rewrites a segment list.
    /// </summary>
    /// <param name="json">The response body.</param>
    /// <param name="scenes">Known scenes for the item.</param>
    /// <returns>The new body, or null when nothing changed.</returns>
    public static string? Rewrite(string json, IReadOnlyList<CreditsScene> scenes)
    {
        ArgumentNullException.ThrowIfNull(scenes);
        if (scenes.Count == 0 || string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        if (JsonNode.Parse(json) is not JsonObject root || root["Items"] is not JsonArray items)
        {
            return null;
        }

        var outros = items
            .OfType<JsonObject>()
            .Where(IsOutro)
            .ToList();
        if (outros.Count == 0)
        {
            return null;
        }

        var spans = outros.Select(o => new SegmentSpan((long)o["StartTicks"]!, (long)o["EndTicks"]!)).ToList();
        var adjusted = SegmentAdjuster.Adjust(spans, scenes);
        var same = adjusted.Count == spans.Count
            && adjusted.All(a => spans[a.SourceIndex].StartTicks == a.StartTicks && spans[a.SourceIndex].EndTicks == a.EndTicks);
        if (same)
        {
            return null;
        }

        var used = new Dictionary<int, int>();
        var newOutros = adjusted.Select(a =>
        {
            var node = (JsonObject)outros[a.SourceIndex].DeepClone();
            node["StartTicks"] = a.StartTicks;
            node["EndTicks"] = a.EndTicks;

            // A segment cut into pieces needs a new id for each extra piece.
            var n = used.TryGetValue(a.SourceIndex, out var c) ? c + 1 : 0;
            used[a.SourceIndex] = n;
            if (n > 0)
            {
                node["Id"] = PieceId((string?)node["Id"] ?? string.Empty, n);
            }

            return node;
        });

        var rest = items.OfType<JsonObject>().Where(i => !IsOutro(i)).Select(i => (JsonObject)i.DeepClone());
        var all = rest.Concat(newOutros).OrderBy(i => (long?)i["StartTicks"] ?? 0).ToArray<JsonNode?>();

        root["Items"] = new JsonArray(all);
        if (root.ContainsKey("TotalRecordCount"))
        {
            root["TotalRecordCount"] = all.Length;
        }

        return root.ToJsonString();
    }

    private static bool IsOutro(JsonObject segment)
        => segment["Type"] is JsonValue type
            && (type.TryGetValue<string>(out var name) ? string.Equals(name, "Outro", StringComparison.OrdinalIgnoreCase) : type.TryGetValue<int>(out var number) && number == 4)
            && segment["StartTicks"] is JsonValue && segment["EndTicks"] is JsonValue;

    private static string PieceId(string id, int piece)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(id + "/dont-leave-yet/" + piece));
        return new Guid(hash.AsSpan(0, 16)).ToString("N");
    }
}
