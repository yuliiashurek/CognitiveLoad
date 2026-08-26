using System.Security.Cryptography;
using System.Text;
using CognitiveLoad.Application.Experiments;

namespace CognitiveLoad.Infrastructure.Security;

internal sealed class AccessTokenService : IAccessTokenService
{
    private const int TokenByteLength = 32;

    public string Generate()
    {
        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(TokenByteLength));
        return token.TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    public byte[] Hash(string rawToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rawToken);
        return SHA256.HashData(Encoding.UTF8.GetBytes(rawToken));
    }
}
