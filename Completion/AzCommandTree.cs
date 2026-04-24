using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SpectreDraft.Completion;

public sealed class AzParameter
{
    [JsonPropertyName("name")]        public string Name { get; init; } = "";
    [JsonPropertyName("aliases")]     public List<string> Aliases { get; init; } = new();
    [JsonPropertyName("takesValue")]  public bool TakesValue { get; init; }
    [JsonPropertyName("valueChoices")]public List<string>? ValueChoices { get; init; }
    [JsonPropertyName("summary")]     public string? Summary { get; init; }

    public IEnumerable<string> AllNames()
    {
        yield return Name;
        foreach (var a in Aliases) yield return a;
    }
}

public sealed class AzNode
{
    [JsonPropertyName("name")]       public string Name { get; init; } = "";
    [JsonPropertyName("summary")]    public string? Summary { get; init; }
    [JsonPropertyName("children")]   public List<AzNode> Children { get; init; } = new();
    [JsonPropertyName("parameters")] public List<AzParameter> Parameters { get; init; } = new();
    [JsonPropertyName("globalParameters")] public List<AzParameter> GlobalParameters { get; init; } = new();

    public AzNode? FindChild(string name) =>
        Children.FirstOrDefault(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
}

public static class AzCommandTree
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static AzNode LoadEmbedded()
    {
        var asm = Assembly.GetExecutingAssembly();
        var resName = asm.GetManifestResourceNames()
            .FirstOrDefault(n => n.EndsWith("az-command-tree.json", StringComparison.OrdinalIgnoreCase));
        if (resName is null)
        {
            // Fallback: try loading from disk (useful during development)
            var path = Path.Combine(AppContext.BaseDirectory, "Completion", "az-command-tree.json");
            if (!File.Exists(path))
                path = Path.Combine(AppContext.BaseDirectory, "az-command-tree.json");
            if (File.Exists(path))
                return JsonSerializer.Deserialize<AzNode>(File.ReadAllText(path), Options)
                       ?? throw new InvalidOperationException("Empty tree.");
            throw new InvalidOperationException("az-command-tree.json not found.");
        }

        using var stream = asm.GetManifestResourceStream(resName)!;
        return JsonSerializer.Deserialize<AzNode>(stream, Options)
               ?? throw new InvalidOperationException("Failed to deserialize az command tree.");
    }
}

