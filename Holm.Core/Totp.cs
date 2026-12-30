// Modified for Holm Local by mschr703 (2026).
using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;

namespace WinNotch;

// Only one PingID external authenticator registration. Labels, usernames and next codes are never stored.
internal sealed class PingRegistration : IDisposable
{
    readonly byte[] _key;
    readonly int _digits, _period;
    readonly string _algorithm;
    bool _disposed;

    PingRegistration(byte[] key, int digits, int period, string algorithm)
        => (_key, _digits, _period, _algorithm) = (key, digits, period, algorithm);

    internal static PingRegistration? Parse(string? input, bool fromQr = false)
    {
        if (input is not { Length: > 0 and <= 4096 }) return null;
        input = input.Trim();
        string? value = input;
        string algorithm = "SHA1";
        int digits = 6, period = 30;
        if (input.StartsWith("otpauth://", StringComparison.OrdinalIgnoreCase))
        {
            if (!Uri.TryCreate(input, UriKind.Absolute, out var uri) || uri.Scheme != "otpauth"
                || uri.Host != "totp" || uri.UserInfo != "" || !uri.IsDefaultPort || uri.Fragment.Length > 0
                || uri.AbsolutePath.Length < 2 || uri.Query.Length < 2) return null;
            var parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string field in uri.Query[1..].Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                int equals = field.IndexOf('=');
                if (equals <= 0 || !parameters.TryAdd(Uri.UnescapeDataString(field[..equals]),
                    Uri.UnescapeDataString(field[(equals + 1)..]))) return null;
            }
            if (!parameters.TryGetValue("secret", out value)) return null;
            if (parameters.TryGetValue("algorithm", out var hash)) algorithm = hash.ToUpperInvariant();
            if (parameters.TryGetValue("digits", out var d) && !int.TryParse(d, out digits)) return null;
            if (parameters.TryGetValue("period", out var p) && !int.TryParse(p, out period)) return null;
            if (parameters.ContainsKey("counter")) return null;
        }
        else if (fromQr) return null;

        if (algorithm is not ("SHA1" or "SHA256" or "SHA512") || digits is not (6 or 7 or 8) ||
            period is < 15 or > 120 || value.Length > 512 || value.TrimEnd('=').Contains('=')) return null;
        string clean = NormalizeSecret(value);
        if (clean.Length < 16 || DecodeBase32(clean) is not { } key) return null;
        if (key.Length > 128 || EncodeBase32(key) != clean)
        {
            CryptographicOperations.ZeroMemory(key);
            return null;
        }
        return new(key, digits, period, algorithm);
    }

    internal (string Code, int Remaining) Current(long? unixTime = null)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        long now = unixTime ?? DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        return (ComputeAt(_key, now / _period, _digits, _algorithm), _period - (int)(now % _period));
    }

    // One fixed version. Password-based encryption uses platform cryptographic primitives.
    // 16-byte salt | 12-byte nonce | 16-byte authentication tag | encrypted parameters and key.
    const int Offset = 44, Iterations = 600_000;
    const string Version = "ping1.";
    static ReadOnlySpan<byte> Context => "HolmLocal.PingID.v1"u8;

    internal string Protect(string password)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (password.Length is < 12 or > 256 || string.IsNullOrWhiteSpace(password))
            throw new ArgumentException("Passphrase length is invalid.");
        var plain = new byte[3 + _key.Length];
        plain[0] = (byte)_digits;
        plain[1] = (byte)_period;
        plain[2] = _algorithm switch { "SHA256" => 2, "SHA512" => 3, _ => 1 };
        _key.CopyTo(plain, 3);
        byte[] box = new byte[Offset + plain.Length];
        Span<byte> derived = stackalloc byte[32];
        try
        {
            RandomNumberGenerator.Fill(box.AsSpan(0, 28));
            Rfc2898DeriveBytes.Pbkdf2(password.AsSpan(), box.AsSpan(0, 16), derived, Iterations, HashAlgorithmName.SHA256);
            using var aes = new AesGcm(derived, 16);
            aes.Encrypt(box.AsSpan(16, 12), plain, box.AsSpan(Offset), box.AsSpan(28, 16), Context);
            return Version + Convert.ToBase64String(box);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(derived);
            CryptographicOperations.ZeroMemory(plain);
        }
    }

    internal static PingRegistration? Unlock(string? registration, string password)
    {
        if (registration is not { Length: > 0 and <= 320 } || !registration.StartsWith(Version, StringComparison.Ordinal)
            || password.Length is < 12 or > 256) return null;
        Span<byte> box = stackalloc byte[Offset + 131];
        if (!Convert.TryFromBase64String(registration[Version.Length..], box, out int size) || size < Offset + 13) return null;
        Span<byte> derived = stackalloc byte[32], plain = stackalloc byte[size - Offset];
        try
        {
            Rfc2898DeriveBytes.Pbkdf2(password.AsSpan(), box[..16], derived, Iterations, HashAlgorithmName.SHA256);
            using var aes = new AesGcm(derived, 16);
            aes.Decrypt(box.Slice(16, 12), box[Offset..size], box.Slice(28, 16), plain, Context);
            if (plain[0] is not (6 or 7 or 8) || plain[1] is < 15 or > 120 || plain[2] is < 1 or > 3) return null;
            return new(plain[3..].ToArray(), plain[0], plain[1], plain[2] switch { 2 => "SHA256", 3 => "SHA512", _ => "SHA1" });
        }
        catch (CryptographicException) { return null; }
        finally
        {
            CryptographicOperations.ZeroMemory(derived);
            CryptographicOperations.ZeroMemory(plain);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        CryptographicOperations.ZeroMemory(_key);
    }

    const string Base32Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    /// <summary>The secret in capitals without spaces, hyphens or padding, or "" when it holds anything but Base32.</summary>
    static string NormalizeSecret(string? secret)
    {
        if (string.IsNullOrWhiteSpace(secret)) return "";
        var sb = new StringBuilder(secret.Length);
        foreach (char c in secret)
        {
            if (char.IsWhiteSpace(c) || c == '-' || c == '=') continue;
            char u = char.ToUpperInvariant(c);
            if (Base32Alphabet.IndexOf(u) < 0) return "";
            sb.Append(u);
        }
        return sb.ToString();
    }

    static byte[]? DecodeBase32(string? secret)
    {
        string clean = NormalizeSecret(secret);
        if (clean.Length < 8) return null;
        int outLen = clean.Length * 5 / 8;
        if (outLen <= 0) return null;
        var output = new byte[outLen];
        int buffer = 0, bits = 0, idx = 0;
        foreach (char c in clean)
        {
            int val = Base32Alphabet.IndexOf(c);
            if (val < 0) return null;
            buffer = (buffer << 5) | val;
            bits += 5;
            if (bits >= 8)
            {
                bits -= 8;
                if (idx < output.Length) output[idx++] = (byte)((buffer >> bits) & 0xFF);
                buffer &= (1 << bits) - 1;
            }
        }
        return output;
    }

    public static string EncodeBase32(ReadOnlySpan<byte> data)
    {
        if (data.Length == 0) return "";
        var sb = new StringBuilder((data.Length * 8 + 4) / 5);
        int buffer = 0, bits = 0;
        foreach (byte b in data)
        {
            buffer = (buffer << 8) | b;
            bits += 8;
            while (bits >= 5)
            {
                bits -= 5;
                sb.Append(Base32Alphabet[(buffer >> bits) & 31]);
            }
            buffer &= (1 << bits) - 1;
        }
        if (bits > 0) sb.Append(Base32Alphabet[(buffer << (5 - bits)) & 31]);
        return sb.ToString();
    }

    static string ComputeAt(byte[] key, long counter, int digits, string algo)
    {
        Span<byte> msg = stackalloc byte[8];
        for (int i = 7; i >= 0; i--)
        {
            msg[i] = (byte)(counter & 0xFF);
            counter >>= 8;
        }

        byte[] hash = algo switch
        {
            "SHA256" => HMACSHA256.HashData(key, msg),
            "SHA512" => HMACSHA512.HashData(key, msg),
            _ => HMACSHA1.HashData(key, msg),
        };

        int offset = hash[^1] & 0x0F;
        int binary = ((hash[offset] & 0x7F) << 24)
                   | ((hash[offset + 1] & 0xFF) << 16)
                   | ((hash[offset + 2] & 0xFF) << 8)
                   | (hash[offset + 3] & 0xFF);

        int mod = digits switch { 7 => 10_000_000, 8 => 100_000_000, _ => 1_000_000 };
        return (binary % mod).ToString().PadLeft(digits, '0');
    }

    /// <summary>"123 456" for six digits, "1234 5678" for eight.</summary>
    public static string Format(string code)
    {
        if (code.Length == 6) return code[..3] + " " + code[3..];
        if (code.Length == 8) return code[..4] + " " + code[4..];
        return code;
    }
}
