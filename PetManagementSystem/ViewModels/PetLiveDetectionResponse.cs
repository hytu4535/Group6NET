using System.Text.Json.Serialization;

namespace PetManagementSystem.ViewModels;

public sealed class PetLiveDetectionResponse
{
    [JsonPropertyName("width")]
    public int Width { get; set; }

    [JsonPropertyName("height")]
    public int Height { get; set; }

    [JsonPropertyName("detections")]
    public List<PetLiveDetection> Detections { get; set; } = [];
}

public sealed class PetLiveDetection
{
    [JsonPropertyName("bbox")]
    public PetBoundingBox BoundingBox { get; set; } = new();

    [JsonPropertyName("confidence")]
    public double Confidence { get; set; }

    [JsonPropertyName("status")]
    public string Status { get; set; } = string.Empty;

    [JsonPropertyName("candidates")]
    public List<PetRecognitionCandidate> Candidates { get; set; } = [];
}

public sealed class PetBoundingBox
{
    [JsonPropertyName("x")]
    public int X { get; set; }

    [JsonPropertyName("y")]
    public int Y { get; set; }

    [JsonPropertyName("width")]
    public int Width { get; set; }

    [JsonPropertyName("height")]
    public int Height { get; set; }
}
