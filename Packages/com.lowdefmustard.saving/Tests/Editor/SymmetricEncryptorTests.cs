using System;
using NUnit.Framework;

namespace LowDefMustard.Saving.Tests.Editor
{
    public class SymmetricEncryptorTests
    {
        // Tested:
        //  - EncryptString -> TryDecryptToString round trip is lossless (basic, empty, block-aligned ~ a full padding block, JSON-like + Unicode);  the encrypted string differs from the input
        //  - TryDecryptToString - false (null output) on:  null / empty input, invalid base64, a length that isn't whole AES blocks, bad PKCS7 padding (last byte out of range;  padding bytes that don't match)
        // Not Tested:
        //  - Strength as a security scheme - SymmetricEncryptor is obfuscation, not security-grade
        // Notes:
        //  - Bad padding is built from an encryption cut to its first block ~ a 16-byte plaintext's first block decrypts back to that plaintext, so its last bytes set the 'padding'

        #region Helpers
        private static string Decrypt(string encrypted)
        {
            Assert.IsTrue(SymmetricEncryptor.TryDecryptToString(encrypted, out string decrypted));
            return decrypted;
        }

        private static string EncryptFirstBlockOnly(string sixteenBytePlainText)
        {
            byte[] encrypted = Convert.FromBase64String(SymmetricEncryptor.EncryptString(sixteenBytePlainText));
            return Convert.ToBase64String(encrypted, 0, 16);
        }
        #endregion

        #region RoundTrip
        [Test]
        public void RoundTrip_BasicString_ReturnsOriginal()
        {
            string original = "hello save file";
            Assert.AreEqual(original, Decrypt(SymmetricEncryptor.EncryptString(original)));
        }

        [Test]
        public void RoundTrip_EmptyString_ReturnsOriginal()
        {
            string original = "";
            Assert.AreEqual(original, Decrypt(SymmetricEncryptor.EncryptString(original)));
        }

        [Test]
        public void RoundTrip_BlockAlignedString_AddsFullPaddingBlockAndReturnsOriginal()
        {
            string original = "0123456789abcdef"; // Exactly one AES block (16 bytes)
            string encrypted = SymmetricEncryptor.EncryptString(original);

            Assert.AreEqual(32, Convert.FromBase64String(encrypted).Length, "PKCS7 adds a full block of padding to block-aligned data");
            Assert.AreEqual(original, Decrypt(encrypted));
        }

        [Test]
        public void RoundTrip_JsonLikePayloadWithUnicode_ReturnsOriginal()
        {
            string original = "{\"name\":\"Græme\",\"level\":12,\"emoji\":\"🎮\"}";
            Assert.AreEqual(original, Decrypt(SymmetricEncryptor.EncryptString(original)));
        }

        [Test]
        public void EncryptString_ProducesDifferentOutputThanInput()
        {
            string original = "hello save file";
            string encrypted = SymmetricEncryptor.EncryptString(original);

            Assert.AreNotEqual(original, encrypted);
        }
        #endregion

        #region TryDecryptToString
        [TestCase(null)]
        [TestCase("")]
        [TestCase("!!! not base64 !!!")]
        [TestCase("AAAAAAA=")] // Valid base64, 5 bytes ~ not whole AES blocks
        public void TryDecryptToString_NotDecryptable_ReturnsFalse(string encoded)
        {
            Assert.IsFalse(SymmetricEncryptor.TryDecryptToString(encoded, out string decrypted));
            Assert.IsNull(decrypted);
        }

        [Test]
        public void TryDecryptToString_PaddingByteZero_ReturnsFalse()
        {
            string encoded = EncryptFirstBlockOnly("0123456789abcde\0");

            Assert.IsFalse(SymmetricEncryptor.TryDecryptToString(encoded, out string decrypted));
            Assert.IsNull(decrypted);
        }

        [Test]
        public void TryDecryptToString_PaddingBytesMismatch_ReturnsFalse()
        {
            string encoded = EncryptFirstBlockOnly("0123456789a\u0001\u0005\u0005\u0005\u0005"); // Says 5 bytes of padding, but the 5th-last byte is 1

            Assert.IsFalse(SymmetricEncryptor.TryDecryptToString(encoded, out string decrypted));
            Assert.IsNull(decrypted);
        }

        [Test]
        public void TryDecryptToString_ValidHandBuiltPadding_StripsIt()
        {
            string encoded = EncryptFirstBlockOnly("0123456789abc\u0003\u0003\u0003"); // Control:  the same build with valid padding decrypts

            Assert.AreEqual("0123456789abc", Decrypt(encoded));
        }
        #endregion
    }
}
