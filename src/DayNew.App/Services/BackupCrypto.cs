using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace DayNew.Services;

/// <summary>
/// 跨端通用备份加密核（与 Android :core-sync/BackupPackageCodec.kt 逐字节对齐）：
/// PBKDF2-HMAC-SHA256（UTF-8 口令，200,000 次迭代，16B Salt）+ AES-256-GCM（12B Nonce，16B Tag，AAD="daynew-backup-v2"）。
/// payload.enc 二进制布局：ciphertext || 16-byte tag。
/// </summary>
public static class BackupCrypto
{
    public const string KdfAlgorithm = "PBKDF2-HMAC-SHA256";
    public const string CipherAlgorithm = "AES-256-GCM";
    public const int DefaultIterations = 200_000;
    public const int SaltBytes = 16;
    public const int NonceBytes = 12;
    public const int TagBytes = 16;
    public const int KeyBytes = 32;
    public const int MinPasswordLength = 8;

    private static readonly byte[] AssociatedData = Encoding.UTF8.GetBytes("daynew-backup-v2");

    public static void ValidatePasswordForExport(string? password)
    {
        if (string.IsNullOrEmpty(password) || password.Length < MinPasswordLength)
            throw new ArgumentException($"导出包含云备份数据时必须设置至少 {MinPasswordLength} 位密码", nameof(password));
    }

    public static byte[] DeriveKey(string password, byte[] salt, int iterations = DefaultIterations)
    {
        if (salt.Length < 8)
            throw new ArgumentException("Salt 长度过短", nameof(salt));
        if (iterations < 1)
            throw new ArgumentOutOfRangeException(nameof(iterations));

        var passwordBytes = Encoding.UTF8.GetBytes(password);
        try
        {
            return Rfc2898DeriveBytes.Pbkdf2(passwordBytes, salt, iterations, HashAlgorithmName.SHA256, KeyBytes);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(passwordBytes);
        }
    }

    public static byte[] Encrypt(byte[] plaintext, string password, out BackupEncryptionDto meta)
    {
        ValidatePasswordForExport(password);
        var salt = RandomNumberGenerator.GetBytes(SaltBytes);
        var nonce = RandomNumberGenerator.GetBytes(NonceBytes);
        return EncryptWithParams(plaintext, password, salt, nonce, DefaultIterations, out meta);
    }

    public static byte[] EncryptWithParams(
        byte[] plaintext,
        string password,
        byte[] salt,
        byte[] nonce,
        int iterations,
        out BackupEncryptionDto meta)
    {
        var key = DeriveKey(password, salt, iterations);
        try
        {
            var output = new byte[plaintext.Length + TagBytes];
            var ciphertext = output.AsSpan(0, plaintext.Length);
            var tag = output.AsSpan(plaintext.Length, TagBytes);

            using var aes = new AesGcm(key, TagBytes);
            aes.Encrypt(nonce, plaintext, ciphertext, tag, AssociatedData);

            meta = new BackupEncryptionDto
            {
                Kdf = KdfAlgorithm,
                Iterations = iterations,
                SaltBase64 = Convert.ToBase64String(salt),
                Cipher = CipherAlgorithm,
                NonceBase64 = Convert.ToBase64String(nonce),
                TagBytes = TagBytes
            };
            return output;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    public static byte[] Decrypt(byte[] cipherWithTag, string password, BackupEncryptionDto meta)
    {
        if (string.IsNullOrEmpty(password))
            throw new InvalidOperationException("请输入备份包密码");

        if (!string.Equals(meta.Kdf, KdfAlgorithm, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"不支持的密钥派生算法：{meta.Kdf}");

        if (!string.Equals(meta.Cipher, CipherAlgorithm, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"不支持的加密算法：{meta.Cipher}");

        if (meta.Iterations is < 1 or > 5_000_000)
            throw new InvalidDataException("加密迭代参数异常");

        if (meta.TagBytes != TagBytes)
            throw new InvalidDataException($"不支持的认证标签长度：{meta.TagBytes}");

        byte[] salt;
        byte[] nonce;
        try
        {
            salt = Convert.FromBase64String(meta.SaltBase64);
            nonce = Convert.FromBase64String(meta.NonceBase64);
        }
        catch (FormatException ex)
        {
            throw new InvalidDataException("加密参数格式损坏", ex);
        }

        if (salt.Length < 8 || nonce.Length != NonceBytes || cipherWithTag.Length < TagBytes)
            throw new InvalidDataException("加密载荷长度异常或已损坏");

        var key = DeriveKey(password, salt, meta.Iterations);
        try
        {
            var plainLen = cipherWithTag.Length - TagBytes;
            var ciphertext = cipherWithTag.AsSpan(0, plainLen);
            var tag = cipherWithTag.AsSpan(plainLen, TagBytes);
            var plaintext = new byte[plainLen];

            using var aes = new AesGcm(key, TagBytes);
            aes.Decrypt(nonce, ciphertext, tag, plaintext, AssociatedData);
            return plaintext;
        }
        catch (CryptographicException ex)
        {
            throw new InvalidDataException("密码错误或备份包已损坏", ex);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    public static string Sha256Hex(byte[] data)
        => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
}
