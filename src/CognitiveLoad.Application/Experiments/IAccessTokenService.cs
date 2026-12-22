namespace CognitiveLoad.Application.Experiments;

public interface IAccessTokenService
{
	/// <summary>
	/// Генерує анонімний код учасника.
	/// </summary>
	string Generate();
	/// <summary>
	/// Обчислює хеш переданих даних.
	/// </summary>
	byte[] Hash(string rawToken);
}
