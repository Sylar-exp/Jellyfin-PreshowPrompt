using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.PreShowPrompt.Configuration;

public sealed class PluginConfiguration : BasePluginConfiguration
{
    // EDIT HERE for fresh installs. Saved dashboard values take precedence.
    public bool Enabled { get; set; } = true;
    // A 1.2 XML file has wording but no DefaultEnabled element. Keep that
    // default active on upgrade. A fresh configuration has no wording.
    private bool? _defaultEnabled;
    public bool DefaultEnabled
    {
        get => _defaultEnabled ?? !string.IsNullOrWhiteSpace(Message);
        set => _defaultEnabled = value;
    }

    public string Scope { get; set; } = "SelectedMovies";
    public string Heading { get; set; } = "";
    public string Message { get; set; } = "";
    public string YesLabel { get; set; } = "";
    public string NoLabel { get; set; } = "";

    // Optional short messages after a choice. Empty means no notification.
    public string YesResponse { get; set; } = "";
    public string NoResponse { get; set; } = "";

    // Managed separately from the editor form to protect concurrent menu changes.
    public Guid[] SelectedMovieIds { get; set; } = [];

    public MoviePrompt[] MoviePrompts { get; set; } = [];

    internal bool HasDefault => DefaultEnabled && !string.IsNullOrWhiteSpace(Message)
        && Scope is "SelectedMovies" or "MoviesAndEpisodes" or "Movies" or "Episodes" or "AllVideos";

    internal MoviePrompt? Find(Guid id) => (MoviePrompts ?? []).FirstOrDefault(x => x.MovieId == id);
    internal bool HasMovie(Guid id) => (SelectedMovieIds ?? []).Contains(id);
    internal string RevisionFor(Guid id) => Find(id)?.Revision ?? (HasMovie(id) ? "default" : "new");

    internal PluginConfiguration Copy() => (PluginConfiguration)MemberwiseClone();
}

// Each record is a complete snapshot. Empty follow-up messages intentionally mean silence.
public sealed class MoviePrompt
{
    public Guid MovieId { get; set; }
    public string Revision { get; set; } = "";
    public bool UseDefault { get; set; }
    public bool Enabled { get; set; } = true;
    public long ExpiresAt { get; set; } // Unix seconds, zero means no expiry
    public string Heading { get; set; } = "";
    public string Message { get; set; } = "";
    public string YesLabel { get; set; } = "";
    public string NoLabel { get; set; } = "";
    public string YesResponse { get; set; } = "";
    public string NoResponse { get; set; } = "";

    internal bool Expired(long now) => ExpiresAt > 0 && now >= ExpiresAt;
}
