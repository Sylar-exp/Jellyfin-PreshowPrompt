using Jellyfin.Plugin.PreShowPrompt.Configuration;
using MediaBrowser.Common.Api;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Library;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.PreShowPrompt;

[ApiController]
[Route("PreShowPrompt")]
public sealed class PromptController(ILibraryManager library) : ControllerBase
{
    [AllowAnonymous, HttpGet("ClientScript")]
    public IActionResult ClientScript()
    {
        Response.Headers.CacheControl = "no-store";
        var js = typeof(Plugin).Assembly.GetManifestResourceStream("Jellyfin.Plugin.PreShowPrompt.Web.prompt.js");
        return js is null ? NotFound() : File(js, "application/javascript; charset=utf-8");
    }

    // Resolve just this item's effective text. An expired or paused rule suppresses
    // playback prompts even if the global scope also covers this movie.
    [Authorize, HttpGet("Settings")]
    public IActionResult Settings([FromQuery] Guid? itemId)
    {
        Response.Headers.CacheControl = "no-store";
        var c = Plugin.Instance?.Configuration;
        if (c is null) return StatusCode(503);
        var id = itemId.GetValueOrDefault();
        var selected = id != Guid.Empty && c.HasMovie(id);
        var rule = selected ? c.Find(id) : null;
        if (rule is not null && (!Guid.TryParse(User.FindFirst("Jellyfin-UserId")?.Value, out var userId)
            || Resolve(id, userId) is null)) return NotFound();
        if (!c.Enabled || (rule is not null &&
            (!rule.Enabled || rule.Expired(DateTimeOffset.UtcNow.ToUnixTimeSeconds()))))
            return Ok(new { Enabled = false });

        // Return a single effective prompt. Explicit movie rules never pass
        // through the default's scope filter, even in Episodes mode.
        if (rule is { UseDefault: false })
        {
            return Ok(new {
                Enabled = true, Scope = "SelectedMovies", IsSelected = true,
                rule.Heading, rule.Message, rule.YesLabel, rule.NoLabel, rule.YesResponse, rule.NoResponse
            });
        }

        if (!c.HasDefault || (c.Scope == "SelectedMovies" && !selected))
            return Ok(new { Enabled = false });

        return Ok(new {
            Enabled = true, c.Scope, IsSelected = selected && c.Scope == "SelectedMovies",
            Heading = string.IsNullOrWhiteSpace(c.Heading) ? "Ready to watch?" : c.Heading,
            c.Message,
            YesLabel = string.IsNullOrWhiteSpace(c.YesLabel) ? "Yes, play" : c.YesLabel,
            NoLabel = string.IsNullOrWhiteSpace(c.NoLabel) ? "No, go back" : c.NoLabel,
            c.YesResponse, c.NoResponse
        });
    }

    [Authorize(Policy = Policies.RequiresElevation), HttpPut("Admin/Enabled")]
    public IActionResult SetMaster([FromBody] MasterEdit edit)
    {
        if (!TryAdmin(out _)) return Unauthorized();
        var plugin = Plugin.Instance;
        if (plugin is null) return StatusCode(503);
        if (edit.Enabled is not bool enabled) return BadRequest();
        plugin.SetMaster(enabled);
        return Ok(new { enabled });
    }

    [Authorize(Policy = Policies.RequiresElevation), HttpPut("Admin/Default")]
    public IActionResult SetDefault([FromBody] DefaultEdit edit)
    {
        if (!TryAdmin(out _)) return Unauthorized();
        var plugin = Plugin.Instance;
        if (plugin is null) return StatusCode(503);
        if (!edit.IsValid()) return BadRequest("Choose a valid scope and supply a message for an active default.");
        plugin.SetDefault(edit);
        return Ok(new { saved = true });
    }

    private bool TryAdmin(out Guid userId)
    {
        Response.Headers.CacheControl = "no-store";
        return Guid.TryParse(User.FindFirst("Jellyfin-UserId")?.Value, out userId)
            && userId != Guid.Empty
            && !(bool.TryParse(User.FindFirst("Jellyfin-IsApiKey")?.Value, out var apiKey) && apiKey);
    }

    private Movie? Resolve(Guid id, Guid userId) => library.GetItemById<BaseItem>(id, userId) as Movie;

    private static MovieRow Row(Guid id, Movie? movie, PluginConfiguration c, bool details = false)
    {
        var rule = c.Find(id);
        return new(id.ToString("N"), movie?.Name, movie?.ProductionYear, c.HasMovie(id),
            c.RevisionFor(id), rule?.Enabled ?? true, rule?.UseDefault ?? true,
            rule?.ExpiresAt ?? 0, rule?.Expired(DateTimeOffset.UtcNow.ToUnixTimeSeconds()) ?? false,
            details && movie is not null && rule is not null ? PromptEdit.From(rule) : null);
    }

    [Authorize(Policy = Policies.RequiresElevation), HttpGet("Admin/Movies")]
    public IActionResult Movies()
    {
        if (!TryAdmin(out var userId)) return Unauthorized();
        var c = Plugin.Instance?.Configuration;
        if (c is null) return StatusCode(503);
        var rows = (c.SelectedMovieIds ?? []).Distinct().Select(id => Row(id, Resolve(id, userId), c))
            .OrderBy(m => m.Title, StringComparer.CurrentCultureIgnoreCase).ThenBy(m => m.Year).ToArray();
        return Ok(rows);
    }

    [Authorize(Policy = Policies.RequiresElevation), HttpGet("Admin/Movies/{id:guid}")]
    public IActionResult MovieState(Guid id)
    {
        if (!TryAdmin(out var userId)) return Unauthorized();
        var c = Plugin.Instance?.Configuration;
        if (c is null) return StatusCode(503);
        var movie = Resolve(id, userId);
        if (movie is null) return NotFound();
        return Ok(Row(id, movie, c, true));
    }

    [Authorize(Policy = Policies.RequiresElevation), HttpPut("Admin/Movies/{id:guid}")]
    public IActionResult SetMovie(Guid id, [FromBody] MovieChange change)
    {
        if (!TryAdmin(out var userId)) return Unauthorized();
        if (id == Guid.Empty || change.Selected is not bool selected) return BadRequest();
        var plugin = Plugin.Instance;
        if (plugin is null) return StatusCode(503);
        var movie = Resolve(id, userId);
        // Missing titles may be removed from the list after library cleanup.
        if (selected && movie is null) return NotFound();
        if (!plugin.TrySetMovie(id, selected, change.Revision)) return Conflict();
        return Ok(Row(id, movie, plugin.Configuration));
    }

    [Authorize(Policy = Policies.RequiresElevation), HttpPut("Admin/Movies/{id:guid}/Prompt")]
    public IActionResult SavePrompt(Guid id, [FromBody] PromptEdit edit)
    {
        if (!TryAdmin(out var userId)) return Unauthorized();
        var plugin = Plugin.Instance;
        if (plugin is null) return StatusCode(503);
        if (id == Guid.Empty || !edit.IsValid()) return BadRequest("Invalid prompt or expiration.");
        var movie = Resolve(id, userId);
        if (movie is null) return NotFound();
        if (!plugin.TrySetMovie(id, true, edit.Revision, edit.ToPrompt(id)))
            return Conflict("This movie changed in another editor. Reopen it to see the latest version.");
        return Ok(Row(id, movie, plugin.Configuration, true));
    }
}

public sealed record MovieChange([property: JsonPropertyName("selected")] bool? Selected,
    [property: JsonPropertyName("revision")] string? Revision = null);

public sealed record MovieRow(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("title")] string? Title,
    [property: JsonPropertyName("year")] int? Year,
    [property: JsonPropertyName("selected")] bool Selected,
    [property: JsonPropertyName("revision")] string Revision,
    [property: JsonPropertyName("enabled")] bool Enabled,
    [property: JsonPropertyName("useDefault")] bool UseDefault,
    [property: JsonPropertyName("expiresAt")] long ExpiresAt,
    [property: JsonPropertyName("expired")] bool Expired,
    [property: JsonPropertyName("prompt")] PromptEdit? Prompt);

public sealed record PromptEdit(
    [property: JsonPropertyName("revision")] string? Revision,
    [property: JsonPropertyName("enabled")] bool? Enabled,
    [property: JsonPropertyName("useDefault")] bool? UseDefault,
    [property: JsonPropertyName("expiresAt")] long? ExpiresAt,
    [property: JsonPropertyName("heading")] string? Heading,
    [property: JsonPropertyName("message")] string? Message,
    [property: JsonPropertyName("yesLabel")] string? YesLabel,
    [property: JsonPropertyName("noLabel")] string? NoLabel,
    [property: JsonPropertyName("yesResponse")] string? YesResponse,
    [property: JsonPropertyName("noResponse")] string? NoResponse)
{
    internal static PromptEdit From(MoviePrompt m) => new(m.Revision, m.Enabled, m.UseDefault, m.ExpiresAt,
        m.Heading, m.Message, m.YesLabel, m.NoLabel, m.YesResponse, m.NoResponse);

    internal bool IsValid() =>
        !string.IsNullOrWhiteSpace(Revision) && Enabled.HasValue && UseDefault.HasValue &&
        ExpiresAt is >= 0 and <= 253402300799 &&
        Heading is { Length: <= 120 } && Message is { Length: <= 1200 } &&
        YesLabel is { Length: <= 50 } && NoLabel is { Length: <= 50 } &&
        YesResponse is { Length: <= 240 } && NoResponse is { Length: <= 240 } &&
        (UseDefault.Value || !(string.IsNullOrWhiteSpace(Heading) || string.IsNullOrWhiteSpace(Message)
            || string.IsNullOrWhiteSpace(YesLabel) || string.IsNullOrWhiteSpace(NoLabel)));

    internal MoviePrompt ToPrompt(Guid id) => new()
    {
        MovieId = id, Revision = Guid.NewGuid().ToString("N"), Enabled = Enabled!.Value,
        UseDefault = UseDefault!.Value, ExpiresAt = ExpiresAt!.Value,
        Heading = Heading!.Trim(), Message = Message!.Trim(), YesLabel = YesLabel!.Trim(),
        NoLabel = NoLabel!.Trim(), YesResponse = YesResponse!.Trim(), NoResponse = NoResponse!.Trim()
    };
}

public sealed record MasterEdit([property: JsonPropertyName("enabled")] bool? Enabled);

public sealed record DefaultEdit(
    [property: JsonPropertyName("defaultEnabled")] bool? DefaultEnabled,
    [property: JsonPropertyName("scope")] string? Scope,
    [property: JsonPropertyName("heading")] string? Heading,
    [property: JsonPropertyName("message")] string? Message,
    [property: JsonPropertyName("yesLabel")] string? YesLabel,
    [property: JsonPropertyName("noLabel")] string? NoLabel,
    [property: JsonPropertyName("yesResponse")] string? YesResponse,
    [property: JsonPropertyName("noResponse")] string? NoResponse)
{
    internal bool IsValid() =>
        DefaultEnabled.HasValue &&
        Scope is "SelectedMovies" or "MoviesAndEpisodes" or "Movies" or "Episodes" or "AllVideos" &&
        Heading is { Length: <= 120 } && Message is { Length: <= 1200 } &&
        YesLabel is { Length: <= 50 } && NoLabel is { Length: <= 50 } &&
        YesResponse is { Length: <= 240 } && NoResponse is { Length: <= 240 } &&
        (!DefaultEnabled.Value || !string.IsNullOrWhiteSpace(Message));
}
