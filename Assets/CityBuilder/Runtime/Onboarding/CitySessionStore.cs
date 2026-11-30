using System;
using System.IO;
using System.Text;
using System.Runtime.InteropServices;
using UnityEngine;

namespace CityBuilder
{
    /// <summary>Persist only the refresh token: Windows DPAPI / Android Keystore AES-GCM.</summary>
    public static class CitySessionStore
    {
        private const string Alias = "Wildo.Supabase.Session.v1";
        private static string FilePath => Path.Combine(Application.persistentDataPath, "CityBuilder", "session.dat");

        public static bool Save(string token)
        {
            try
            {
                string encrypted = Protect(token, false);
                if (string.IsNullOrEmpty(encrypted)) { Clear(); return false; }
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                File.WriteAllText(FilePath, encrypted);
                return true;
            }
            catch (Exception) { Clear(); return false; }
        }

        public static string Load()
        {
            try { return File.Exists(FilePath) ? Protect(File.ReadAllText(FilePath), true) : null; }
            catch (Exception) { Clear(); return null; }
        }

        public static void Clear()
        {
            try { if (File.Exists(FilePath)) File.Delete(FilePath); }
            catch (Exception) { Debug.LogWarning("[CityBuilder] Could not remove the local session file."); }
        }

        private static string Protect(string value, bool decrypt)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            using (var stores = new AndroidJavaClass("java.security.KeyStore"))
            using (var store = stores.CallStatic<AndroidJavaObject>("getInstance", "AndroidKeyStore"))
            {
                store.Call("load", (object)null);
                if (!store.Call<bool>("containsAlias", Alias))
                {
                    if (decrypt) return null;
                    using (var generators = new AndroidJavaClass("javax.crypto.KeyGenerator"))
                    using (var generator = generators.CallStatic<AndroidJavaObject>("getInstance", "AES", "AndroidKeyStore"))
                    using (var builder = new AndroidJavaObject("android.security.keystore.KeyGenParameterSpec$Builder", Alias, 3))
                    {
                        builder.Call<AndroidJavaObject>("setBlockModes", (object)new string[] { "GCM" }).Dispose();
                        builder.Call<AndroidJavaObject>("setEncryptionPaddings", (object)new string[] { "NoPadding" }).Dispose();
                        using (var spec = builder.Call<AndroidJavaObject>("build")) generator.Call("init", spec);
                        generator.Call<AndroidJavaObject>("generateKey").Dispose();
                    }
                }
                using (var key = store.Call<AndroidJavaObject>("getKey", Alias, null))
                using (var ciphers = new AndroidJavaClass("javax.crypto.Cipher"))
                using (var cipher = ciphers.CallStatic<AndroidJavaObject>("getInstance", "AES/GCM/NoPadding"))
                {
                    if (decrypt)
                    {
                        var parts = value.Split(':');
                        if (parts.Length != 3 || parts[0] != "android") return null;
                        using (var spec = new AndroidJavaObject("javax.crypto.spec.GCMParameterSpec", 128, Convert.FromBase64String(parts[1])))
                            cipher.Call("init", 2, key, spec);
                        return Encoding.UTF8.GetString(cipher.Call<byte[]>("doFinal", Convert.FromBase64String(parts[2])));
                    }
                    cipher.Call("init", 1, key);
                    var encrypted = cipher.Call<byte[]>("doFinal", Encoding.UTF8.GetBytes(value));
                    return "android:" + Convert.ToBase64String(cipher.Call<byte[]>("getIV")) + ":" + Convert.ToBase64String(encrypted);
                }
            }
#elif UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
            if (decrypt && !value.StartsWith("win:", StringComparison.Ordinal)) return null;
            byte[] bytes = decrypt ? Convert.FromBase64String(value.Substring(4)) : Encoding.UTF8.GetBytes(value);
            var input = new Blob { length = bytes.Length, data = Marshal.AllocHGlobal(bytes.Length) };
            var output = new Blob();
            try
            {
                Marshal.Copy(bytes, 0, input.data, bytes.Length);
                bool ok = decrypt
                    ? CryptUnprotectData(ref input, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, out output)
                    : CryptProtectData(ref input, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, out output);
                if (!ok) return null;
                var result = new byte[output.length];
                Marshal.Copy(output.data, result, 0, result.Length);
                return decrypt ? Encoding.UTF8.GetString(result) : "win:" + Convert.ToBase64String(result);
            }
            finally
            {
                Marshal.FreeHGlobal(input.data);
                if (output.data != IntPtr.Zero) LocalFree(output.data);
            }
#else
            // Unsupported secure storage platforms keep the session in memory only.
            return null;
#endif
        }

#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
        [StructLayout(LayoutKind.Sequential)] private struct Blob { public int length; public IntPtr data; }
        [DllImport("crypt32.dll", SetLastError = true)]
        private static extern bool CryptProtectData(ref Blob input, IntPtr description, IntPtr entropy, IntPtr reserved, IntPtr prompt, uint flags, out Blob output);
        [DllImport("crypt32.dll", SetLastError = true)]
        private static extern bool CryptUnprotectData(ref Blob input, IntPtr description, IntPtr entropy, IntPtr reserved, IntPtr prompt, uint flags, out Blob output);
        [DllImport("kernel32.dll")] private static extern IntPtr LocalFree(IntPtr memory);
#endif
    }
}
