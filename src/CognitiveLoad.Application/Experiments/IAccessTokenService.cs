namespace CognitiveLoad.Application.Experiments;

public interface IAccessTokenService
{
    string Generate();

    byte[] Hash(string rawToken);
}
