using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using PrescriptionManagement.Application.Abstractions;

namespace PrescriptionManagement.Infrastructure.Security;

public sealed class SystemClock : IClock
{
    public DateTime UtcNow => DateTime.UtcNow;
}

public sealed class CryptoIdGenerator : IIdGenerator
{
    public string NewId(string prefix)
    {
        Span<byte> bytes = stackalloc byte[12];
        RandomNumberGenerator.Fill(bytes);
        return $"{prefix}_{Convert.ToHexString(bytes)}";
    }

    public (string RawToken, byte[] Digest) GenerateSessionTicket()
    {
        var raw = RandomNumberGenerator.GetBytes(32);
        var token = Convert.ToBase64String(raw)
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');
        return (token, HashTicket(token));
    }

    public byte[] HashTicket(string rawToken) =>
        SHA256.HashData(Encoding.UTF8.GetBytes(rawToken));
}

public sealed class Pbkdf2PasswordHasher : IPasswordHasher
{
    private const int SaltSize = 16;
    private const int KeySize = 32;
    private const int Iterations = 100_000;

    public string Hash(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var key = Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, KeySize);
        return $"PBKDF2-SHA256${Iterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(key)}";
    }

    public bool Verify(string password, string passwordHash)
    {
        var parts = passwordHash.Split('$');
        if (parts.Length != 4 || parts[0] != "PBKDF2-SHA256" || !int.TryParse(parts[1], out var iterations))
        {
            return false;
        }

        byte[] salt;
        byte[] expectedKey;
        try
        {
            salt = Convert.FromBase64String(parts[2]);
            expectedKey = Convert.FromBase64String(parts[3]);
        }
        catch (FormatException)
        {
            return false;
        }

        var actualKey = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, expectedKey.Length);
        return CryptographicOperations.FixedTimeEquals(actualKey, expectedKey);
    }
}

/// <summary>
/// KAN-4 Decision 2: 5 attempts per staff ID in any rolling 60-second window across initial matches and rechecks.
/// </summary>
public sealed class SlidingWindowCustomerMatchThrottle : ICustomerMatchThrottle
{
    private const int MaxAttempts = 5;
    private static readonly TimeSpan Window = TimeSpan.FromSeconds(60);

    private readonly ConcurrentDictionary<string, Queue<DateTime>> _attempts = new(StringComparer.Ordinal);

    public (bool Allowed, int RetryAfterSeconds) TryConsume(string staffId, DateTime utcNow)
    {
        var queue = _attempts.GetOrAdd(staffId, _ => new Queue<DateTime>());
        lock (queue)
        {
            var cutoff = utcNow - Window;
            while (queue.Count > 0 && queue.Peek() <= cutoff)
            {
                queue.Dequeue();
            }

            if (queue.Count >= MaxAttempts)
            {
                var oldest = queue.Peek();
                var waitSeconds = (int)Math.Ceiling((oldest.Add(Window) - utcNow).TotalSeconds);
                return (false, Math.Max(1, waitSeconds));
            }

            queue.Enqueue(utcNow);
            return (true, 0);
        }
    }
}
