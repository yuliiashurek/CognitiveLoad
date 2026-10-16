namespace CognitiveLoad.Domain.Metrics;

[Flags]
public enum MetricQualityFlag : long
{
    None = 0,
    ZeroMeaningfulActions = 1L << 0,
    MissingOrInvalidReferenceActionCount = 1L << 1,
    MissingOrInvalidReferenceMousePathLength = 1L << 2,
    ActualActionsBelowReference = 1L << 3,
    NoLogicalStateVisits = 1L << 4,
    InvalidDuration = 1L << 5,
    FocusLostDuringTask = 1L << 6,
    LargeOutOfAppDuration = 1L << 7,
    InsufficientGazeData = 1L << 8,
    InvalidGazeData = 1L << 9,
    InvalidMouseCoordinates = 1L << 10,
    TechnicalFailure = 1L << 11,
    InsufficientMouseData = 1L << 12,
    MissingMouseViewportMetadata = 1L << 13,
    AutomaticResultInference = 1L << 14,
    DiscontinuousMouseData = 1L << 15,
    LegacyMeasurementProtocol = 1L << 16,
    DiscontinuousGazeData = 1L << 17,
    LowFrequencyGazeEstimate = 1L << 18,
    LowGazeCoverage = 1L << 19,
    IncompleteScreenObservation = 1L << 20
}

public enum ErrorSeverity : short
{
    Minor = 1,
    Major = 2,
    Critical = 3
}

public enum InactivityIntervalType : short
{
    InAppInactivity = 1,
    OutOfApp = 2,
    TechnicalDelay = 3
}
