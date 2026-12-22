namespace CognitiveLoad.Application.Sessions;

public interface IAnonymousCodeGenerator
{
	/// <summary>
	/// Генерує анонімний код учасника.
	/// </summary>
	string Generate();
}
