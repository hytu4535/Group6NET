namespace PetManagementSystem.ViewModels;

public sealed class PetLiveDetectionListViewModel
{
    public int FrameWidth { get; init; }

    public int FrameHeight { get; init; }

    public IReadOnlyList<PetLiveDetectionItemViewModel> Detections { get; init; } = [];
}

public sealed class PetLiveDetectionItemViewModel
{
    public int Index { get; init; }

    public int X { get; init; }

    public int Y { get; init; }

    public int Width { get; init; }

    public int Height { get; init; }

    public double Confidence { get; init; }

    public string RecognitionStatus { get; init; } = string.Empty;

    public IReadOnlyList<PetRecognitionCandidateViewModel> Candidates { get; init; } = [];
}
