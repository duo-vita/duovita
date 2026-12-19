using System.Security.Cryptography;
using System.Text;

namespace DuoVita.Application;

/// <summary>
/// Canonical request fingerprints for idempotent replays. A stored response is replayed only when the
/// same participant sends a request with the same fingerprint; a different request under the same key
/// is rejected instead of returning the earlier result.
/// </summary>
public static class IdempotencyFingerprint
{
    /// <summary>Server-generated purchase ids differ per attempt, so they are deliberately not part of the fingerprint.</summary>
    public static string ForPropose(string itemId, int quantity, string? note, string actor) =>
        Compute($"propose\n{itemId}\n{quantity}\n{Normalize(note)}\n{actor}");

    public static string ForConfirm(Guid purchaseId, string actor) =>
        Compute($"confirm\n{purchaseId:D}\n{actor}");

    private static string Normalize(string? note) => note?.Trim() ?? string.Empty;

    private static string Compute(string canonical) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)))[..32].ToLowerInvariant();
}
