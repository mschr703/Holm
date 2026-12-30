using System;
using System.Text;
using System.Text.Json;

namespace WinNotch.Tests;

public sealed class PingRegistrationTests
{
    // Public, non-account test values from RFC 6238, Appendix B.
    const string TestInput = "12345678901234567890";
    static string Synthetic => PingRegistration.EncodeBase32(Encoding.ASCII.GetBytes(TestInput));

    [Theory]
    [InlineData("SHA1", 20, "94287082")]
    [InlineData("SHA256", 32, "46119246")]
    [InlineData("SHA512", 64, "90693936")]
    public void Reads_the_supported_external_authenticator_format(string algorithm, int bytes, string expected)
    {
        string material = string.Concat(TestInput, TestInput, TestInput, TestInput)[..bytes];
        string encoded = PingRegistration.EncodeBase32(Encoding.ASCII.GetBytes(material));
        using var entry = PingRegistration.Parse(
            $"otpauth://totp/Example?secret={encoded}&issuer=Example&algorithm={algorithm}&digits=8&period=30", fromQr: true);
        Assert.NotNull(entry);
        Assert.Equal((expected, 1), entry.Current(59));
    }

    [Fact]
    public void Password_protects_the_registration_and_unlocks_the_same_totp()
    {
        const string example = "sample-passphrase-for-test-only";
        using var entry = PingRegistration.Parse(Synthetic);
        Assert.NotNull(entry);
        string wrapped = entry.Protect(example);
        string settings = JsonSerializer.Serialize(new AppSettings { EncryptedPing = wrapped });
        Assert.DoesNotContain(Synthetic, settings);
        Assert.DoesNotContain(example, settings);
        Assert.NotEqual(wrapped, entry.Protect(example));
        using var copy = PingRegistration.Unlock(wrapped, example);
        Assert.NotNull(copy);
        Assert.Equal(entry.Current(59), copy.Current(59));
        Assert.Null(PingRegistration.Unlock(wrapped, "another-test-phrase"));
        entry.Dispose();
        Assert.Throws<ObjectDisposedException>(() => entry.Current(59));
    }

    [Theory]
    [InlineData("pingid://pair")]
    [InlineData("https://example.invalid/")]
    [InlineData("otpauth://hotp/item?secret=")]
    [InlineData("otpauth://totp/item?counter=5&secret=")]
    [InlineData("otpauth://totp/item?digits=4&secret=")]
    [InlineData("otpauth://totp/item?algorithm=unknown&secret=")]
    [InlineData("otpauth://totp/item?period=0&secret=")]
    [InlineData("otpauth://totp/item?secret=&secret=")]
    public void Rejects_wrong_enrollment_types_and_invalid_fields(string prefix)
        => Assert.Null(PingRegistration.Parse(prefix + Synthetic, fromQr: true));

    [Fact]
    public void Rejects_raw_qr_payloads_and_short_input()
    {
        Assert.Null(PingRegistration.Parse(Synthetic, fromQr: true));
        Assert.Null(PingRegistration.Parse("123456"));
        Assert.Null(PingRegistration.Parse(new string('A', 6000)));
    }
}
