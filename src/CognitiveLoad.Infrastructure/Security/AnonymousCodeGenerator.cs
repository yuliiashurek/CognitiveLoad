using System.Security.Cryptography;
using CognitiveLoad.Application.Sessions;

namespace CognitiveLoad.Infrastructure.Security;

internal sealed class AnonymousCodeGenerator : IAnonymousCodeGenerator
{

	#region Публічні методи

	/// <summary>
	/// Генерує анонімний код учасника.
	/// </summary>
	public string Generate()
	{
		return $"P-{Convert.ToHexString(RandomNumberGenerator.GetBytes(6))}";
	}

	#endregion
}
