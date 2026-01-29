using System.Text.Json.Serialization;
using CounterStrikeSharp.API.Core;
using CtQuizGate.Domain;

namespace CtQuizGate.Config;

public class CtQuizConfig : BasePluginConfig
{
    [JsonPropertyName("ChatPrefix")] public string ChatPrefix { get; set; } = "[CT-TEST]";
    [JsonPropertyName("QuestionsPerTest")] public int QuestionsPerTest { get; set; } = 4;
    [JsonPropertyName("FailCooldownMinutes")] public int FailCooldownMinutes { get; set; } = 30;

    // Hardening: disable autobalance/limitteams via cvars on load/mapstart
    [JsonPropertyName("EnforceCvars")] public bool EnforceCvars { get; set; } = true;

    // Balance: 1 CT per X T (default 3 => 1:3)
    [JsonPropertyName("TPerCt")] public int TPerCt { get; set; } = 3;

    [JsonPropertyName("Questions")] public List<Question> Questions { get; set; } = new();
}
