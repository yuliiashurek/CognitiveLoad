// archived native agent, браузерний модуль працює окремо
// using System.Text.Json;
// using System.Security.Cryptography;
//
// namespace CognitiveLoad.TrackingAgent.Tests.Models;
//
// public sealed class ModelManifestTests
// {
//     [Fact]
//     public void ManifestPinsSourcesLicensesChecksumsAndTensorContract()
//     {
//         var repositoryRoot = FindRepositoryRoot();
//         var manifestPath = Path.Combine(
//             repositoryRoot,
//             "src",
//             "CognitiveLoad.TrackingAgent",
//             "models",
//             "manifest.json");
//         using var document = JsonDocument.Parse(File.ReadAllText(manifestPath));
//         var artifacts = document.RootElement.GetProperty("artifacts").EnumerateArray().ToArray();
//
//         Assert.Equal(3, artifacts.Length);
//         Assert.All(artifacts, artifact =>
//         {
//             Assert.False(string.IsNullOrWhiteSpace(artifact.GetProperty("modelId").GetString()));
//             Assert.Matches("^[a-f0-9]{64}$", artifact.GetProperty("sha256").GetString()!);
//             Assert.False(string.IsNullOrWhiteSpace(artifact.GetProperty("downloadUrl").GetString()));
//             Assert.False(string.IsNullOrWhiteSpace(artifact.GetProperty("codeLicense").GetString()));
//             Assert.False(string.IsNullOrWhiteSpace(artifact.GetProperty("weightsLicense").GetString()));
//         });
//
//         var gaze = artifacts.Single(artifact =>
//             artifact.TryGetProperty("status", out var status) && status.GetString() == "selected CPU baseline");
//         Assert.Equal("input", gaze.GetProperty("inputTensor").GetProperty("name").GetString());
//         Assert.Equal(2, gaze.GetProperty("outputTensors").GetArrayLength());
//
//         foreach (var artifact in artifacts)
//         {
//             var modelPath = Path.Combine(
//                 repositoryRoot,
//                 "src",
//                 "CognitiveLoad.TrackingAgent",
//                 "models",
//                 artifact.GetProperty("fileName").GetString()!);
//             if (!File.Exists(modelPath))
//             {
//                 continue;
//             }
//
//             using var stream = File.OpenRead(modelPath);
//             var actual = Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
//             Assert.Equal(artifact.GetProperty("sha256").GetString(), actual);
//         }
//     }
//
//     private static string FindRepositoryRoot()
//     {
//         var directory = new DirectoryInfo(AppContext.BaseDirectory);
//         while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "CognitiveLoad.sln")))
//         {
//             directory = directory.Parent;
//         }
//
//         return directory?.FullName ?? throw new DirectoryNotFoundException("Repository root was not found.");
//     }
// }
