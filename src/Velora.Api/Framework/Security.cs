using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Velora.Api.App.Models;
using Velora.Api.Framework.Database;

namespace Velora.Api.Framework;

public sealed class HashManager
{
    private const int Iterations = 100_000;

    public string Make(string plain)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var dk = Rfc2898DeriveBytes.Pbkdf2(plain, salt, Iterations, HashAlgorithmName.SHA256, 32);
        return $"pbkdf2${Iterations}${Convert.ToHexString(salt)}${Convert.ToHexString(dk)}";
    }

    public bool Check(string plain, string encoded)
    {
        var parts = encoded.Split('$');
        if (parts.Length != 4 || parts[0] != "pbkdf2" || !int.TryParse(parts[1], out var iter))
            return false;

        var salt = Convert.FromHexString(parts[2]);
        var expected = Convert.FromHexString(parts[3]);
        var actual = Rfc2898DeriveBytes.Pbkdf2(plain, salt, iter, HashAlgorithmName.SHA256, expected.Length);
        return CryptographicOperations.FixedTimeEquals(actual, expected);
    }
}

public sealed class Encrypter
{
    private readonly byte[] _key;

    public Encrypter(string rawKey)
    {
        var cleaned = rawKey.StartsWith("base64:", StringComparison.Ordinal) ? rawKey[7..] : rawKey;
        byte[]? decoded = null;
        try { decoded = Convert.FromBase64String(cleaned); } catch { /* fallback to sha256 */ }
        _key = decoded is { Length: 32 } ? decoded : SHA256.HashData(Encoding.UTF8.GetBytes(rawKey));
    }

    public string Encrypt(string plaintext)
    {
        var nonce = RandomNumberGenerator.GetBytes(12);
        var plainBytes = Encoding.UTF8.GetBytes(plaintext);
        var cipherBytes = new byte[plainBytes.Length];
        var tag = new byte[16];

        using var aes = new AesGcm(_key, 16);
        aes.Encrypt(nonce, plainBytes, cipherBytes, tag);

        var combined = new byte[12 + 16 + cipherBytes.Length];
        Buffer.BlockCopy(nonce, 0, combined, 0, 12);
        Buffer.BlockCopy(tag, 0, combined, 12, 16);
        Buffer.BlockCopy(cipherBytes, 0, combined, 28, cipherBytes.Length);
        return Convert.ToBase64String(combined);
    }

    public string Decrypt(string payload)
    {
        var combined = Convert.FromBase64String(payload);
        var nonce = combined[..12];
        var tag = combined[12..28];
        var cipherBytes = combined[28..];
        var plainBytes = new byte[cipherBytes.Length];

        using var aes = new AesGcm(_key, 16);
        aes.Decrypt(nonce, cipherBytes, tag, plainBytes);
        return Encoding.UTF8.GetString(plainBytes);
    }
}

public sealed class Gate
{
    private readonly ConcurrentDictionary<string, Func<User?, object?, bool>> _policies = new();

    public void Policy<TResource>(string ability, Func<User?, TResource?, bool> handler) where TResource : class
    {
        var key = $"{typeof(TResource).Name}:{ability}";
        _policies[key] = (u, target) => handler(u, target as TResource);
    }

    public bool Allows<TResource>(User? user, string ability, TResource target) where TResource : class
    {
        var key = $"{typeof(TResource).Name}:{ability}";
        return _policies.TryGetValue(key, out var fn) && fn(user, target);
    }
}

public sealed class AuthManager
{
    private readonly byte[] _jwtSecret;
    private readonly HashManager _hash;

    public AuthManager(string appKey, HashManager hash)
    {
        _jwtSecret = SHA256.HashData(Encoding.UTF8.GetBytes(appKey));
        _hash = hash;
    }

    public async Task<User?> AttemptAsync(VeloraDbContext db, string email, string password, CancellationToken ct = default)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email, ct);
        if (user is null || !_hash.Check(password, user.PasswordHash)) return null;
        return user;
    }

    public async Task<string> IssueTokenAsync(VeloraDbContext db, User user, string name = "api-token", CancellationToken ct = default)
    {
        var plain = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(plain))).ToLowerInvariant();

        var pat = new PersonalAccessToken
        {
            UserId = user.Id,
            Name = name,
            TokenHash = hash,
            Abilities = "[\"*\"]",
            CreatedAt = DateTimeOffset.UtcNow
        };
        db.PersonalAccessTokens.Add(pat);
        await db.SaveChangesAsync(ct);
        return $"{pat.Id}|{plain}";
    }

    public async Task<User?> VerifyTokenAsync(VeloraDbContext db, string? bearer, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(bearer)) return null;
        var token = bearer.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
            ? bearer[7..].Trim()
            : bearer.Trim();

        if (token.Contains('|'))
        {
            var parts = token.Split('|', 2);
            if (!int.TryParse(parts[0], out var id)) return null;
            var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(parts[1]))).ToLowerInvariant();
            var pat = await db.PersonalAccessTokens
                .Include(p => p.User)
                .FirstOrDefaultAsync(p => p.Id == id && p.TokenHash == hash, ct);
            return pat?.User;
        }

        var sub = VerifyJwt(token);
        return sub is int uid ? await db.Users.FirstOrDefaultAsync(u => u.Id == uid, ct) : null;
    }

    public string IssueJwt(User user, TimeSpan ttl)
    {
        var hdr = Base64UrlEncode(Encoding.UTF8.GetBytes("{\"alg\":\"HS256\",\"typ\":\"JWT\"}"));
        var exp = DateTimeOffset.UtcNow.Add(ttl).ToUnixTimeSeconds();
        var payloadJson = JsonSerializer.Serialize(new { sub = user.Id, exp });
        var payload = Base64UrlEncode(Encoding.UTF8.GetBytes(payloadJson));
        var unsigned = $"{hdr}.{payload}";
        using var hmac = new HMACSHA256(_jwtSecret);
        var sig = Base64UrlEncode(hmac.ComputeHash(Encoding.UTF8.GetBytes(unsigned)));
        return $"{unsigned}.{sig}";
    }

    public int? VerifyJwt(string token)
    {
        var parts = token.Split('.');
        if (parts.Length != 3) return null;
        using var hmac = new HMACSHA256(_jwtSecret);
        var expected = hmac.ComputeHash(Encoding.UTF8.GetBytes($"{parts[0]}.{parts[1]}"));
        var got = Base64UrlDecode(parts[2]);
        if (!CryptographicOperations.FixedTimeEquals(expected, got)) return null;

        using var doc = JsonDocument.Parse(Base64UrlDecode(parts[1]));
        var root = doc.RootElement;
        if (root.TryGetProperty("exp", out var expEl) && expEl.GetInt64() < DateTimeOffset.UtcNow.ToUnixTimeSeconds())
            return null;
        return root.TryGetProperty("sub", out var subEl) ? subEl.GetInt32() : null;
    }

    private static string Base64UrlEncode(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] Base64UrlDecode(string input)
    {
        var padded = input.Replace('-', '+').Replace('_', '/');
        switch (padded.Length % 4)
        {
            case 2: padded += "=="; break;
            case 3: padded += "="; break;
        }
        return Convert.FromBase64String(padded);
    }
}
