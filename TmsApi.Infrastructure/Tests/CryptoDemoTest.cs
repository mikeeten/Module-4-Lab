using System;
using TmsApi.Infrastructure.Persistence;

namespace TmsApi.Infrastructure.Tests
{
    public class CryptoDemoTest
    {
        public static void Run()
        {
            var service = new CryptoDemoService();

            string hash1 = service.HashUserPassword("Password123!");
            string hash2 = service.HashUserPassword("Password123!");

            Console.WriteLine($"Hash 1: {hash1}");
            Console.WriteLine($"Hash 2: {hash2}");

            // Both hashes are different due to unique random salts
            Console.WriteLine($"Hashes equal? {hash1 == hash2}");

            // Both still verify correctly against the same plain text
            bool match1 = service.VerifyUserPassword("Password123!", hash1);
            bool match2 = service.VerifyUserPassword("Password123!", hash2);

            Console.WriteLine($"Match 1: {match1}");
            Console.WriteLine($"Match 2: {match2}");
        }
    }
}
