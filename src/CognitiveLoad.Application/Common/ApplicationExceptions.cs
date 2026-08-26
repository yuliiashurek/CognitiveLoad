namespace CognitiveLoad.Application.Common;

public sealed class ResourceNotFoundException(string message) : Exception(message);

public sealed class PublicAccessUnavailableException(string message) : Exception(message);
