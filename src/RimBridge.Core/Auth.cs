using System;
using System.Security.Cryptography;

namespace RimBridge.Core
{
    public static class Auth
    {
        public static string GenerateToken()
        {
            var bytes = new byte[24];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(bytes);
            return Convert.ToBase64String(bytes).Replace('+', '-').Replace('/', '_').TrimEnd('=');
        }

        /// <summary>Accepts "Bearer &lt;token&gt;". Constant-time compare.</summary>
        public static bool Check(string authorizationHeader, string token)
        {
            if (string.IsNullOrEmpty(token) || string.IsNullOrEmpty(authorizationHeader)) return false;
            const string prefix = "Bearer ";
            if (!authorizationHeader.StartsWith(prefix, StringComparison.Ordinal)) return false;
            string given = authorizationHeader.Substring(prefix.Length).Trim();
            if (given.Length != token.Length) return false;
            int diff = 0;
            for (int i = 0; i < given.Length; i++) diff |= given[i] ^ token[i];
            return diff == 0;
        }
    }
}
