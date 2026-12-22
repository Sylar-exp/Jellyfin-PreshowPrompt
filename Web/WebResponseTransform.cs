using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Jellyfin.Plugin.PreShowPrompt.Web;

/// <summary>Pure, narrowly scoped transformation of the two Jellyfin Web bootstrap documents.</summary>
public static class WebResponseTransform
{
    public const string Key = "PreShowPromptWebPlugin";
    private const string Route = "../PreShowPrompt/ClientScript";
    public const int MaxBytes = 2 * 1024 * 1024;
    private static readonly Regex Head = new(@"<head(?:\s[^>]*)?>", RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(250));

    public static string Html(string source)
    {
        if (source.Contains(Route, StringComparison.OrdinalIgnoreCase)) return source;
        var head = Head.Match(source);
        if (!head.Success) throw new InvalidDataException("Web index is missing a head element.");
        var version = typeof(Plugin).Assembly.GetName().Version;
        return source.Insert(head.Index + head.Length, $"<script src=\"{Route}?v={version}\"></script>");
    }

    public static string Config(string source)
    {
        var cfg = JsonNode.Parse(source) as JsonObject;
        if (cfg?["plugins"] is not JsonArray plugins)
            throw new InvalidDataException("Expected a Jellyfin Web plugins array.");
        if (plugins.Any(node => node is JsonValue v && v.TryGetValue<string>(out var key) && key == Key))
            return source;
        plugins.Add(Key);
        return cfg.ToJsonString();
    }

    public static string Decode(byte[] bytes)
    {
        if (bytes.Length > MaxBytes) throw new InvalidDataException("Web bootstrap document exceeds the supported size.");
        return new UTF8Encoding(false, true).GetString(bytes).TrimStart('\uFEFF');
    }

    public static byte[] Encode(string text, byte[] original)
    {
        var utf8 = new UTF8Encoding(original.AsSpan().StartsWith(Encoding.UTF8.GetPreamble()));
        return [..utf8.GetPreamble(), ..utf8.GetBytes(text)];
    }
}
