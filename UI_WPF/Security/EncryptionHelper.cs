using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace UI_WPF.Security
{
    public static class EncryptionHelper
    {
        private static readonly byte[] Salt = new byte[] { 0x49, 0x76, 0x61, 0x6e, 0x20, 0x4d, 0x65, 0x64, 0x76, 0x65, 0x64, 0x65, 0x76 };
        private static readonly byte[] Magic = Encoding.ASCII.GetBytes("PID1");
        private const byte FormatVersion = 1;
        private const int NonceSize = 12;
        private const int TagSize = 16;
        private static readonly byte[] KeyEntropy = Encoding.UTF8.GetBytes("PhotoID_Pro_Key_v1");
        private static readonly byte[] KeyExportMagic = Encoding.ASCII.GetBytes("PIDK");
        private const byte KeyExportVersion = 1;
        private const int KeyExportIterations = 100000;
        private const int KeyExportSaltSize = 16;
        private static readonly string KeyPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "PhotoID_Pro",
            "key.bin");

        public static string KeyFilePath => KeyPath;

        public static bool IsKeyAvailable()
        {
            return File.Exists(KeyPath);
        }

        public static void EncryptFile(string inputFile, string outputFile, string password)
        {
            EncryptFileV2(inputFile, outputFile);
        }

        public static byte[] DecryptFileToMemory(string inputFile, string password)
        {
            if (TryDecryptFileV2(inputFile, out var plaintext))
            {
                return plaintext;
            }

            return LegacyDecryptFileToMemory(inputFile, password);
        }

        private static void EncryptFileV2(string inputFile, string outputFile)
        {
            byte[] plaintext = File.ReadAllBytes(inputFile);
            byte[] key = GetOrCreateKey();
            byte[] nonce = RandomNumberGenerator.GetBytes(NonceSize);
            byte[] ciphertext = new byte[plaintext.Length];
            byte[] tag = new byte[TagSize];

            using (var aes = new AesGcm(key, TagSize))
            {
                aes.Encrypt(nonce, plaintext, ciphertext, tag);
            }

            using (var fs = new FileStream(outputFile, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var bw = new BinaryWriter(fs, Encoding.UTF8, leaveOpen: false))
            {
                bw.Write(Magic);
                bw.Write(FormatVersion);
                bw.Write((byte)NonceSize);
                bw.Write((byte)TagSize);
                bw.Write(plaintext.Length);
                bw.Write(nonce);
                bw.Write(tag);
                bw.Write(ciphertext);
            }

            CryptographicOperations.ZeroMemory(plaintext);
        }

        private static bool TryDecryptFileV2(string inputFile, out byte[] plaintext)
        {
            plaintext = Array.Empty<byte>();

            using var fs = new FileStream(inputFile, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (fs.Length < Magic.Length + 1 + 1 + 1 + 4)
            {
                return false;
            }

            using var br = new BinaryReader(fs, Encoding.UTF8, leaveOpen: true);
            var magic = br.ReadBytes(Magic.Length);
            if (magic.Length != Magic.Length || !magic.SequenceEqual(Magic))
            {
                return false;
            }

            var version = br.ReadByte();
            if (version != FormatVersion)
            {
                return false;
            }

            int nonceLen = br.ReadByte();
            int tagLen = br.ReadByte();
            int plainLen = br.ReadInt32();

            if (nonceLen <= 0 || nonceLen > 32 || tagLen < 12 || tagLen > 16 || plainLen < 0)
            {
                return false;
            }

            long remaining = fs.Length - fs.Position;
            if (remaining < nonceLen + tagLen + plainLen)
            {
                return false;
            }

            var nonce = br.ReadBytes(nonceLen);
            var tag = br.ReadBytes(tagLen);
            var ciphertext = br.ReadBytes(plainLen);

            byte[] key = GetOrCreateKey();
            plaintext = new byte[plainLen];

            using (var aes = new AesGcm(key, tagLen))
            {
                aes.Decrypt(nonce, ciphertext, tag, plaintext);
            }

            return true;
        }

        private static byte[] GetOrCreateKey()
        {
            var dir = Path.GetDirectoryName(KeyPath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            if (File.Exists(KeyPath))
            {
                var protectedKey = File.ReadAllBytes(KeyPath);
                return ProtectedData.Unprotect(protectedKey, KeyEntropy, DataProtectionScope.CurrentUser);
            }

            byte[] key = RandomNumberGenerator.GetBytes(32);
            var blob = ProtectedData.Protect(key, KeyEntropy, DataProtectionScope.CurrentUser);
            File.WriteAllBytes(KeyPath, blob);
            return key;
        }

        public static void ExportKey(string outputFile, string password)
        {
            if (string.IsNullOrWhiteSpace(password))
            {
                throw new ArgumentException("Password is required.", nameof(password));
            }

            byte[] key = GetOrCreateKey();
            byte[] salt = RandomNumberGenerator.GetBytes(KeyExportSaltSize);
            byte[] nonce = RandomNumberGenerator.GetBytes(NonceSize);
            byte[] wrapped = new byte[key.Length];
            byte[] tag = new byte[TagSize];

            using (var kdf = new Rfc2898DeriveBytes(password, salt, KeyExportIterations, HashAlgorithmName.SHA256))
            using (var aes = new AesGcm(kdf.GetBytes(32), TagSize))
            {
                aes.Encrypt(nonce, key, wrapped, tag);
            }

            using (var fs = new FileStream(outputFile, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var bw = new BinaryWriter(fs, Encoding.UTF8, leaveOpen: false))
            {
                bw.Write(KeyExportMagic);
                bw.Write(KeyExportVersion);
                bw.Write(KeyExportIterations);
                bw.Write((byte)KeyExportSaltSize);
                bw.Write((byte)NonceSize);
                bw.Write((byte)TagSize);
                bw.Write((byte)key.Length);
                bw.Write(salt);
                bw.Write(nonce);
                bw.Write(tag);
                bw.Write(wrapped);
            }
        }

        public static void ImportKey(string inputFile, string password, bool overwriteExisting = false)
        {
            if (string.IsNullOrWhiteSpace(password))
            {
                throw new ArgumentException("Password is required.", nameof(password));
            }

            if (File.Exists(KeyPath) && !overwriteExisting)
            {
                throw new InvalidOperationException("Key already exists. Set overwriteExisting to true to replace it.");
            }

            using var fs = new FileStream(inputFile, FileMode.Open, FileAccess.Read, FileShare.Read);
            using var br = new BinaryReader(fs, Encoding.UTF8, leaveOpen: false);

            var magic = br.ReadBytes(KeyExportMagic.Length);
            if (magic.Length != KeyExportMagic.Length || !magic.SequenceEqual(KeyExportMagic))
            {
                throw new InvalidDataException("Invalid key file.");
            }

            var version = br.ReadByte();
            if (version != KeyExportVersion)
            {
                throw new InvalidDataException("Unsupported key file version.");
            }

            int iterations = br.ReadInt32();
            int saltLen = br.ReadByte();
            int nonceLen = br.ReadByte();
            int tagLen = br.ReadByte();
            int keyLen = br.ReadByte();

            if (saltLen <= 0 || nonceLen <= 0 || tagLen < 12 || keyLen <= 0)
            {
                throw new InvalidDataException("Corrupted key file.");
            }

            var salt = br.ReadBytes(saltLen);
            var nonce = br.ReadBytes(nonceLen);
            var tag = br.ReadBytes(tagLen);
            var wrapped = br.ReadBytes(keyLen);

            byte[] key = new byte[keyLen];
            using (var kdf = new Rfc2898DeriveBytes(password, salt, iterations, HashAlgorithmName.SHA256))
            using (var aes = new AesGcm(kdf.GetBytes(32), tagLen))
            {
                aes.Decrypt(nonce, wrapped, tag, key);
            }

            var dir = Path.GetDirectoryName(KeyPath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var blob = ProtectedData.Protect(key, KeyEntropy, DataProtectionScope.CurrentUser);
            File.WriteAllBytes(KeyPath, blob);
            CryptographicOperations.ZeroMemory(key);
        }

        private static byte[] LegacyDecryptFileToMemory(string inputFile, string password)
        {
            using (Aes aes = Aes.Create())
            {
                var pdb = new Rfc2898DeriveBytes(password, Salt, 10000, HashAlgorithmName.SHA256);
                aes.Key = pdb.GetBytes(32);
                aes.IV = pdb.GetBytes(16);

                using (FileStream fsInput = new FileStream(inputFile, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (CryptoStream cs = new CryptoStream(fsInput, aes.CreateDecryptor(), CryptoStreamMode.Read))
                using (MemoryStream ms = new MemoryStream())
                {
                    cs.CopyTo(ms);
                    return ms.ToArray();
                }
            }
        }
    }
}
