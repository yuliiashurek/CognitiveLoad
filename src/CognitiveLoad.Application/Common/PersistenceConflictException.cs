namespace CognitiveLoad.Application.Common;

public sealed class PersistenceConflictException(Exception inner) : Exception(
	"The operation conflicts with the current persisted state.", inner);
