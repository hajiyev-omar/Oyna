using System.Security.Cryptography;
using System.Text;

namespace Bookings.Domain;

/// <summary>Payload hash for idempotency. Instants are normalised to UTC, so the same moment sent with another offset is the same request.</summary>
internal static class HoldRequestHash
{
    public static byte[] Compute(Guid fieldId, DateTimeOffset startsAt, DateTimeOffset endsAt) =>
        SHA256.HashData(Encoding.UTF8.GetBytes(
            $"hold|{fieldId:N}|{startsAt.UtcDateTime.Ticks}|{endsAt.UtcDateTime.Ticks}"));
}
