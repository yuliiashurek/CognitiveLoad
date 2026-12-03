namespace CognitiveLoad.Contracts;

public sealed record ParticipantGroupRequest(string Name, string? Description, IReadOnlyList<Guid> ParticipantIds);
public sealed record ExperimentGroupsRequest(IReadOnlyList<Guid> GroupIds);
