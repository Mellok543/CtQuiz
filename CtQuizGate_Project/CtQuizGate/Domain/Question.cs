using System.Text.Json.Serialization;

namespace CtQuizGate.Domain;

public class Question
{
    [JsonPropertyName("Text")] public string Text { get; set; } = "";
    [JsonPropertyName("Answers")] public List<string> Answers { get; set; } = new();
    [JsonPropertyName("CorrectIndex")] public int CorrectIndex { get; set; } = 0;
}
