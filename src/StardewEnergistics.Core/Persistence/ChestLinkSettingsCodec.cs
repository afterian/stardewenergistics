using System.Text.Json;
using StardewEnergistics.Core.Storage;

namespace StardewEnergistics.Core.Persistence;

/// <summary>Stores a Chest Link's settings as a short JSON string (kept in the chest's modData).</summary>
public static class ChestLinkSettingsCodec
{
    private sealed class Dto
    {
        public int V { get; set; } = 1;
        public string Mode { get; set; } = nameof(ChestMode.Storage);
        public List<RuleDto> F { get; set; } = new();
    }

    private sealed class RuleDto
    {
        public string Id { get; set; } = "";
        public int N { get; set; }
    }

    public static string Encode(ChestLinkSettings s) => JsonSerializer.Serialize(new Dto
    {
        Mode = s.Mode.ToString(),
        F = s.Filter.Select(f => new RuleDto { Id = f.QualifiedId, N = f.Amount }).ToList(),
    });

    /// <summary>Reads settings; missing or unreadable data gives a plain Storage chest (how Chest Links worked before settings).</summary>
    public static ChestLinkSettings Decode(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return ChestLinkSettings.New;
        Dto? dto;
        try
        {
            dto = JsonSerializer.Deserialize<Dto>(json);
        }
        catch (JsonException)
        {
            return ChestLinkSettings.New;
        }
        if (dto == null)
            return ChestLinkSettings.New;

        var filter = (dto.F ?? new List<RuleDto>())
            .Where(r => !string.IsNullOrEmpty(r.Id))
            .GroupBy(r => r.Id).Select(g => g.First())
            .Take(ChestLinkSettings.MaxFilter)
            .Select(r => new ChestFilterRule(r.Id, Math.Clamp(r.N, 0, ChestLinkSettings.MaxAmount)))
            .ToList();
        return new ChestLinkSettings(Enum.TryParse<ChestMode>(dto.Mode, out var m) && Enum.IsDefined(m) ? m : ChestMode.Storage, filter);
    }
}
