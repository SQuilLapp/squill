using System.Text.Json.Serialization;

namespace Squill.Platform.Lifecycle;

/// <summary>What survives between runs about the installation: a version string and a licence fingerprint, never a secret.</summary>
/// <param name="LastRunVersion">SemVer 2 version of the build that ran last.</param>
/// <param name="IbmLicenceSha256">Hex SHA-256 of the IBM clidriver licence text the user accepted, or <see langword="null"/> when none was accepted yet.</param>
public sealed record InstallState(string LastRunVersion, string? IbmLicenceSha256 = null);

/// <summary>Source-generated JSON metadata for <see cref="InstallState"/>.</summary>
[JsonSourceGenerationOptions(WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(InstallState))]
public sealed partial class InstallStateJsonContext : JsonSerializerContext;
