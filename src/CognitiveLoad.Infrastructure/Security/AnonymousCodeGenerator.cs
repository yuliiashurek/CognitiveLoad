using System.Security.Cryptography;
using CognitiveLoad.Application.Sessions;

namespace CognitiveLoad.Infrastructure.Security;

internal sealed class AnonymousCodeGenerator : IAnonymousCodeGenerator
{
    public string Generate() => $"P-{Convert.ToHexString(RandomNumberGenerator.GetBytes(6))}";
}
