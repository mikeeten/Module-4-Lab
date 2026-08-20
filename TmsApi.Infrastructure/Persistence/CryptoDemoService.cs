using BCrypt.Net;

namespace TmsApi.Infrastructure.Persistence
{
    public class CryptoDemoService
    {
        // Hash a plain-text password with a unique salt and work factor
        public string HashUserPassword(string plainText)
        {
            // workFactor = 12 → 2^12 key expansion iterations
            return BCrypt.Net.BCrypt.HashPassword(plainText, workFactor: 12);
        }

        // Verify plain-text password against stored hash
        public bool VerifyUserPassword(string plainText, string hashedDbPassword)
        {
            return BCrypt.Net.BCrypt.Verify(plainText, hashedDbPassword);
        }
    }
}
