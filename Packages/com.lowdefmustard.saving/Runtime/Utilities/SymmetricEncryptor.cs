using System;
using System.Security.Cryptography;
using System.Text;

namespace LowDefMustard.Saving
{
    public static class SymmetricEncryptor
    {
        // Const Tunables
        private const string _code = "Doyoueverfeellikeaplasticbag";
        private const int _blockSize = 16; // AES block size (bytes)

        #region PublicMethods
        public static string EncryptString(string toEncrypt)
        {
            byte[] key = GetKey(_code);

            using Aes aes = Aes.Create();
            aes.Padding = PaddingMode.PKCS7; // [default] ~ TryDecryptToString's manual padding check depends on this
            using ICryptoTransform encryptor = aes.CreateEncryptor(key, key);

            byte[] plainText = Encoding.UTF8.GetBytes(toEncrypt);
            byte[] encryptedText = encryptor.TransformFinalBlock(plainText, 0, plainText.Length);

            return Convert.ToBase64String(encryptedText);
        }

        public static bool TryDecryptToString(string encodedString, out string decrypted)
        {
            decrypted = null;
            if (!TryDecodeBase64(encodedString, out byte[] encryptedBytes, out int encryptedLength)) { return false; }
            if (!IsWholeBlocks(encryptedLength)) { return false; }

            byte[] decryptedBytes = DecryptWithoutPadding(encryptedBytes, encryptedLength);
            if (!TryGetUnpaddedLength(decryptedBytes, out int unpaddedLength)) { return false; }

            decrypted = Encoding.UTF8.GetString(decryptedBytes, 0, unpaddedLength); // Note:  invalid UTF-8 doesn't throw ~ JSON parse would reject it after
            return true;
        }
        #endregion

        #region PrivateMethods
        private static bool TryDecodeBase64(string encodedString, out byte[] bytes, out int length)
        {
            bytes = null;
            length = 0;
            if (string.IsNullOrEmpty(encodedString)) { return false; }

            // TryFromBase64String writes into a buffer ~ 3 bytes per 4 chars is the most it can decode to
            bytes = new byte[encodedString.Length * 3 / 4];
            return Convert.TryFromBase64String(encodedString, bytes, out length);
        }

        private static bool IsWholeBlocks(int length) => length > 0 && length % _blockSize == 0; // Decrypting a partial block throws, padded or not

        private static byte[] DecryptWithoutPadding(byte[] encryptedBytes, int length)
        {
            // No padding mode ~ whole blocks always decrypt (garbage in -> garbage out), manual padding check via TryGetUnpaddedLength
            byte[] key = GetKey(_code);
            using Aes aes = Aes.Create();
            aes.Padding = PaddingMode.None;
            using ICryptoTransform decryptor = aes.CreateDecryptor(key, key);
            return decryptor.TransformFinalBlock(encryptedBytes, 0, length);
        }

        private static bool TryGetUnpaddedLength(byte[] decryptedBytes, out int unpaddedLength)
        {
            // PKCS7:  the last byte n is 1-16, and the last n bytes all equal n
            unpaddedLength = 0;
            int padding = decryptedBytes[^1];
            if (padding is < 1 or > _blockSize) { return false; }
            for (int i = decryptedBytes.Length - padding; i < decryptedBytes.Length; i++)
            {
                if (decryptedBytes[i] != padding) { return false; }
            }

            unpaddedLength = decryptedBytes.Length - padding;
            return true;
        }

        private static byte[] GetKey(string code)
        {
            byte[] keyBytes = Encoding.UTF8.GetBytes(code);
            using MD5 md5 = MD5.Create();
            return md5.ComputeHash(keyBytes);
        }
        #endregion
    }
}
