using Jellyfin.Plugin.PreShowPrompt.Configuration;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.PreShowPrompt;

public sealed class Plugin : BasePlugin<PluginConfiguration>, IHasWebPages
{
    public Plugin(IApplicationPaths paths, IXmlSerializer serializer) : base(paths, serializer)
    {
        Instance = this;
    }

    internal static Plugin? Instance { get; private set; }
    public override Guid Id => Guid.Parse("49dcc85c-da58-4aba-abdd-4349b7896074");
    public override string Name => "Pre-Show Prompt";
    public override string Description => "Ask a customizable question before playing a movie or episode.";

    private readonly object _settingsLock = new();

    // A dashboard tab may predate changes made on a different movie page.
    public override void UpdateConfiguration(BasePluginConfiguration configuration)
    {
        lock (_settingsLock)
        {
            var next = (PluginConfiguration)configuration;
            next.SelectedMovieIds = Configuration.SelectedMovieIds ?? [];
            next.MoviePrompts = Configuration.MoviePrompts ?? [];
            Commit(next);
        }
    }

    // Each dashboard control writes only its own part of the configuration.
    internal void SetMaster(bool enabled)
    {
        lock (_settingsLock)
        {
            var next = Configuration.Copy();
            next.Enabled = enabled;
            Commit(next);
        }
    }

    internal void SetDefault(DefaultEdit edit)
    {
        lock (_settingsLock)
        {
            var next = Configuration.Copy();
            next.DefaultEnabled = edit.DefaultEnabled!.Value;
            next.Scope = edit.Scope!;
            next.Heading = edit.Heading!.Trim();
            next.Message = edit.Message!.Trim();
            next.YesLabel = edit.YesLabel!.Trim();
            next.NoLabel = edit.NoLabel!.Trim();
            next.YesResponse = edit.YesResponse!.Trim();
            next.NoResponse = edit.NoResponse!.Trim();
            Commit(next);
        }
    }

    // Movie edits and membership changes never write through an old copy of the form.
    internal bool TrySetMovie(Guid id, bool selected, string? revision, MoviePrompt? prompt = null)
    {
        lock (_settingsLock)
        {
            var next = Configuration.Copy();
            if (revision is not null && next.RevisionFor(id) != revision) return false;
            var ids = (next.SelectedMovieIds ?? []).ToHashSet();
            var changed = selected ? ids.Add(id) : ids.Remove(id);
            if (!changed && prompt is null) return true;
            next.SelectedMovieIds = ids.ToArray();
            var otherMovies = (next.MoviePrompts ?? []).Where(m => m.MovieId != id);
            next.MoviePrompts = prompt is null ? otherMovies.ToArray() : otherMovies.Append(prompt).ToArray();
            Commit(next);
            return true;
        }
    }

    private void Commit(PluginConfiguration next)
    {
        SaveConfiguration(next);
        Configuration = next;
        ConfigurationChanged?.Invoke(this, next);
    }

    public override void SaveConfiguration(PluginConfiguration config)
    {
        lock (_settingsLock)
        {
            var target = ConfigurationFilePath;
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            var temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                XmlSerializer.SerializeToFile(config, temp);
                if (File.Exists(target))
                {
                    if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(temp, File.GetUnixFileMode(target));
                    File.Replace(temp, target, null);
                }
                else
                {
                    if (!OperatingSystem.IsWindows())
                        File.SetUnixFileMode(temp, UnixFileMode.UserRead | UnixFileMode.UserWrite);
                    File.Move(temp, target);
                }
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
    }

    public IEnumerable<PluginPageInfo> GetPages() =>
    [
        new PluginPageInfo
        {
            Name = "PreShowPrompt",
            DisplayName = Name,
            EnableInMainMenu = true,
            MenuIcon = "question_answer",
            EmbeddedResourcePath = "Jellyfin.Plugin.PreShowPrompt.Configuration.configPage.html"
        }
    ];
}

public sealed class PluginServiceRegistrator : IPluginServiceRegistrator
{
    public void RegisterServices(IServiceCollection services, IServerApplicationHost host)
    {
        services.AddScoped<PromptController>();
        services.AddTransient<IStartupFilter, Web.BootstrapFilter>();
    }
}
