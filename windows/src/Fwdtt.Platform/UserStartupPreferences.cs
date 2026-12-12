using System.Security.Cryptography;
using Fwdtt.Core;

namespace Fwdtt.Platform;

public static class UserStartupPreferences
{
    public static StartupPreferencesStore CreateStore() => new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Fwdtt", "startup.dat"), new Protection());
    private sealed class Protection : IProfileProtection
    {
        private static readonly byte[] Entropy = "Fwdtt.Startup.v1"u8.ToArray();
        public byte[] Protect(byte[] plaintext) => ProtectedData.Protect(plaintext, Entropy, DataProtectionScope.CurrentUser);
        public byte[] Unprotect(byte[] ciphertext) => ProtectedData.Unprotect(ciphertext, Entropy, DataProtectionScope.CurrentUser);
    }
}
