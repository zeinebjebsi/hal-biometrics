using System;
using System.Collections.Generic;

namespace HAL.Api.Models
{
    /// <summary>
    /// Static admin user store. Replace with a database-backed store for production use.
    /// </summary>
    public static class AdminUsers
    {
        // username -> BCrypt hash (or plain for now; replace with hashed passwords in production)
        private static readonly Dictionary<string, string> _users =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                { "admin", "admin123" }
            };

        /// <summary>
        /// Returns true if the username/password combination is valid.
        /// </summary>
        public static bool Validate(string username, string password)
        {
            if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
                return false;

            return _users.TryGetValue(username, out var stored) &&
                   string.Equals(stored, password, StringComparison.Ordinal);
        }
    }
}
