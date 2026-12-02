using System.Text.Json;

using Zyggy.Core.Envelope;
using Zyggy.Core.Tenancy;

namespace Zyggy.Core.Supervision;

/// <summary>
/// What keeps a memory run free of outside context (deliverable 48, Behavior §1 "Context", Q12): an empty folder of its own under the node
/// directory, and a fail-closed check of the user-level Claude folder, which refuses only for a <c>CLAUDE.md</c>, a hook in user
/// settings, or a plugin installed or enabled at user scope. Other content of that folder is not judged (the owner's narrowing, Q12).
/// </summary>
internal static class MemoryRunContext
{
    /// <summary>The refusal line when the user-level Claude folder is not isolated.</summary>
    public const string NotIsolated = "memory run context not isolated";

    private const string ConfigDirVariable = "CLAUDE_CONFIG_DIR";

    /// <summary>The user-level Claude folder the model process will read: <c>CLAUDE_CONFIG_DIR</c> of its environment, else the user's <c>.claude</c>.</summary>
    /// <param name="modelEnvironment">The environment additions of the model process; the process environment is read after them.</param>
    public static string UserClaudeDirectory(IReadOnlyDictionary<string, string> modelEnvironment)
    {
        ArgumentNullException.ThrowIfNull(modelEnvironment);
        if (modelEnvironment.TryGetValue(ConfigDirVariable, out string? named) && !string.IsNullOrEmpty(named))
        {
            return named;
        }

        return Environment.GetEnvironmentVariable(ConfigDirVariable) is { Length: > 0 } set
            ? set
            : Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude");
    }

    /// <summary>Whether a memory run may start with this user-level Claude folder (Q12); any shape the check cannot judge is not isolated.</summary>
    /// <param name="userClaudeDirectory">The folder; one that does not exist holds nothing.</param>
    public static bool IsIsolated(string userClaudeDirectory)
    {
        if (File.Exists(Path.Join(userClaudeDirectory, "CLAUDE.md")))
        {
            return false;
        }

        try
        {
            return SettingsIsolated(Path.Join(userClaudeDirectory, "settings.json"))
                && InstallsIsolated(Path.Join(userClaudeDirectory, "plugins", "installed_plugins.json"));
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Creates the run's folder under the node directory, emptied of anything an earlier run left.</summary>
    /// <param name="nodeDir">The node directory.</param>
    /// <param name="tenant">The tenant.</param>
    /// <param name="question">The question the run answers.</param>
    /// <returns>The empty folder.</returns>
    public static string PrepareFolder(string nodeDir, TenantId tenant, EnvelopeId question)
    {
        ArgumentNullException.ThrowIfNull(tenant);
        ArgumentNullException.ThrowIfNull(question);
        string folder = Path.Join(nodeDir, "memory-runs", tenant.Value, question.Value);
        RemoveFolder(folder);
        Directory.CreateDirectory(folder);
        return folder;
    }

    /// <summary>Removes the run's folder after the run; a folder that is gone already is fine.</summary>
    /// <param name="folder">The folder <see cref="PrepareFolder"/> returned.</param>
    public static void RemoveFolder(string folder)
    {
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    // settings.json: a top-level object; hooks an object with no key; enabledPlugins an object of booleans, none true.
    private static bool SettingsIsolated(string path)
    {
        if (!File.Exists(path))
        {
            return true;
        }

        using JsonDocument document = JsonDocument.Parse(File.ReadAllBytes(path));
        JsonElement root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        if (root.TryGetProperty("hooks", out JsonElement hooks) && (hooks.ValueKind != JsonValueKind.Object || hooks.EnumerateObject().Any()))
        {
            return false;
        }

        return !root.TryGetProperty("enabledPlugins", out JsonElement enabled)
            || (enabled.ValueKind == JsonValueKind.Object && enabled.EnumerateObject().All(p => p.Value.ValueKind == JsonValueKind.False));
    }

    // plugins/installed_plugins.json, version 2: plugins an object of arrays of install objects, each with a string scope project or local.
    private static bool InstallsIsolated(string path)
    {
        if (!File.Exists(path))
        {
            return true;
        }

        using JsonDocument document = JsonDocument.Parse(File.ReadAllBytes(path));
        JsonElement root = document.RootElement;
        return root.ValueKind == JsonValueKind.Object
            && root.TryGetProperty("version", out JsonElement version) && version.ValueKind == JsonValueKind.Number && version.TryGetInt32(out int number) && number == 2
            && root.TryGetProperty("plugins", out JsonElement plugins) && plugins.ValueKind == JsonValueKind.Object
            && plugins.EnumerateObject().All(plugin => plugin.Value.ValueKind == JsonValueKind.Array && plugin.Value.EnumerateArray().All(ProjectBound));
    }

    private static bool ProjectBound(JsonElement install) =>
        install.ValueKind == JsonValueKind.Object
        && install.TryGetProperty("scope", out JsonElement scope)
        && scope.ValueKind == JsonValueKind.String
        && scope.GetString() is "project" or "local";
}
