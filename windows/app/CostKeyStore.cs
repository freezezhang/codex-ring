using System;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;

namespace CodexRing;

interface ICostKeyStore
{
    bool Configured { get; }
    string? Read();
    void Write(byte[] plain);
    void Delete();
}

// Called from the worker queue. Never put key material in the preferences object.
sealed class CostKeyStore : ICostKeyStore
{
    public bool Configured
    {
        get
        {
            using var k = Registry.CurrentUser.OpenSubKey(Preferences.Key);
            return k?.GetValue("CostsKey") is byte[] { Length: > 0 };
        }
    }

    public string? Read()
    {
        using var k = Registry.CurrentUser.OpenSubKey(Preferences.Key);
        if (k?.GetValue("CostsKey") is not byte[] cipher) return null;
        byte[] plain = ProtectedData.Unprotect(cipher,null,DataProtectionScope.CurrentUser);
        try { return Encoding.UTF8.GetString(plain); }
        finally { CryptographicOperations.ZeroMemory(plain); }
    }

    public void Write(byte[] plain)
    {
        using var k = Registry.CurrentUser.CreateSubKey(Preferences.Key);
        k.SetValue("CostsKey",ProtectedData.Protect(plain,null,DataProtectionScope.CurrentUser));
    }

    public void Delete()
    {
        using var k = Registry.CurrentUser.CreateSubKey(Preferences.Key);
        k.DeleteValue("CostsKey",false);
    }
}
