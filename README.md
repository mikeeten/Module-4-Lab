### Exercise 1: The Mechanics of Password Hashing

**Context:** Storing plain-text passwords or unsalted cryptographic hashes (such as raw MD5 or SHA256) inside storage tables presents severe systemic security vulnerabilities. Modern secure architectures utilize algorithms like BCrypt, which automatically apply a unique random salt and an adjustable cost work factor to slow down brute-force and rainbow-table dictionary compilation attacks.

> [!NOTE]
> **Step 1: Install BCrypt Package**
> 
> Open a terminal inside your root project directory and install the optimized BCrypt package dependency to your infrastructure module layer:
> ```bash
> dotnet add TmsApi.Infrastructure/TmsApi.Infrastructure.csproj package BCrypt.Net-Next
> ```

> [!NOTE]
> **Step 2: Create Cryptography Service**
> 
> Create a verification utility file at `TmsApi.Infrastructure/Services/CryptoDemoService.cs`:
> ```csharp
> namespace TmsApi.Infrastructure.Services;
> 
> public class CryptoDemoService
> {
>     public string HashUserPassword(string plainText)
>     {
>         // BCrypt automatically generates a unique random salt and prepends it straight into the output string.
>         // workFactor: 12 triggers 2^12 key expansion hashing iterations to restrict dictionary attacks.
>         return BCrypt.Net.BCrypt.HashPassword(plainText, workFactor: 12);
>     }
> 
>     public bool VerifyUserPassword(string plainText, string hashedDbPassword)
>     {
>         return BCrypt.Net.BCrypt.Verify(plainText, hashedDbPassword);
>     }
> }
> ```

> [!NOTE]
> **Step 3: Test and Observe Salt Uniqueness**
> 
> Inspect the core mechanism via an endpoint or a temporary unit test script method to observe why unique random hashes matter:
> ```csharp
> var service = new CryptoDemoService();
> string hash1 = service.HashUserPassword("Password123!");
> string hash2 = service.HashUserPassword("Password123!");
> 
> // hash1 and hash2 evaluate as completely different text strings because of unique random salts!
> Console.WriteLine(\$"Hash 1: {hash1}");
> Console.WriteLine(\$"Hash 2: {hash2}");
> 
> // Both verify successfully to true against the exact same plain text payload:
> bool match1 = service.VerifyUserPassword("Password123!", hash1); // returns true
> bool match2 = service.VerifyUserPassword("Password123!", hash2); // returns true
> ```
> 
> > [!CAUTION]
> > **Production Cryptography Decision Rule:** Never design or implement custom password hashing algorithms inside production codebases. From Exercise 2 onward, you will delegate security state management entirely to the native `UserManager` and security providers mapped inside the ASP.NET Core Identity engine.

---

### Exercise 2: ASP.NET Core Identity Setup & AuthController

**Context:** Enterprise identity tracking requires extensible database schemas capable of handling normalized authentication profiles, locked states, multi-factor tokens, and descriptive identity properties under a unified tracking pipeline.

> [!NOTE]
> **Step 1: Extend IdentityUser Entities**
> 
> Create your custom user entity schema extending the native base class at `TmsApi.Domain/Entities/TmsUser.cs`:
> ```csharp
> using Microsoft.AspNetCore.Identity;
> 
> namespace TmsApi.Domain.Entities;
> 
> public class TmsUser : IdentityUser
> {
>     public string FirstName { get; set; } = string.Empty;
>     public string LastName { get; set; } = string.Empty;
>     public string? Department { get; set; }
> }
> ```
> [!NOTE]
> **Step 2: Update DbContext Representation**
> 
> Open `TmsApi.Infrastructure/Persistence/TmsDbContext.cs`. Alter your application context definition to inherit from `IdentityDbContext<TmsUser>` to hook in the default authentication tables:
> ```csharp
> using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
> using Microsoft.EntityFrameworkCore;
> using TmsApi.Domain.Entities;
> 
> namespace TmsApi.Infrastructure.Persistence;
> 
> public class TmsDbContext : IdentityDbContext<TmsUser>
> {
>     public TmsDbContext(DbContextOptions<TmsDbContext> options) : base(options) { }
> }
> ```

> [!NOTE]
> **Step 3: Configure Identity Services in Program.cs**
> 
> Open `Program.cs` and replace your raw security configurations with hardier enterprise-grade password and lockout lifecycle guidelines:
> ```csharp
> builder.Services.AddIdentityCore<TmsUser>(options =>
> {
>     // Enterprise Password Policy
>     options.Password.RequiredLength = 12;
>     options.Password.RequireUppercase = true;
>     options.Password.RequireDigit = true;
>     options.Password.RequireNonAlphanumeric = true;
> 
>     // Brute-Force Lockout Protection
>     options.Lockout.MaxFailedAccessAttempts = 5;
>     options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
>     options.Lockout.AllowedForNewUsers = true;
> })
> .AddRoles()
> .AddEntityFrameworkStores<TmsDbContext>();
> ```

> [!NOTE]
> **Step 4: Replace the Demo AuthController with Identity Infrastructure**
> 
> Swap out the temporary mock data endpoints with a robust implementation driven by the native `UserManager` and `RoleManager` workflow engines. 
> 
> Update `TmsApi.Api/Controllers/AuthController.cs`:
> ```csharp
> using Microsoft.AspNetCore.Identity;
> using Microsoft.AspNetCore.Mvc;
> using TmsApi.Domain.Entities;
> 
> namespace TmsApi.Api.Controllers;
> 
> [ApiController]
> [Route("api/[controller]")]
> public class AuthController(
>     UserManager<TmsUser> userManager,
>     RoleManager roleManager) : ControllerBase
> {
>     public record RegisterRequest(string Email, string Password, string FirstName, string LastName, string Role);
>     public record LoginRequest(string Email, string Password);
> 
>     [HttpPost("register")]
>     public async Task<IActionResult> Register([FromBody] RegisterRequest request)
>     {
>         var existingUser = await userManager.FindByEmailAsync(request.Email);
>         if (existingUser != null)
>         {
>             // Prevent account enumeration by returning a generic success signal response
>             return Ok(new { message = "Registration request received." });
>         }
> 
>         var user = new TmsUser
>         {
>             UserName = request.Email,
>             Email = request.Email,
>             FirstName = request.FirstName,
>             LastName = request.LastName
>         };
> 
>         var result = await userManager.CreateAsync(user, request.Password);
>         if (!result.Succeeded)
>         {
>             var errors = result.Errors.Select(e => e.Description);
>             return BadRequest(new { errors });
>         }
> 
>         // Ensure requested security role exists
>         if (!await roleManager.RoleExistsAsync(request.Role))
>         {
>             await roleManager.CreateAsync(new IdentityRole(request.Role));
>         }
> 
>         await userManager.AddToRoleAsync(user, request.Role);
>         return Ok(new { message = "Registration successful." });
>     }
> 
>     [HttpPost("login")]
>     public async Task<IActionResult> Login([FromBody] LoginRequest request)
>     {
>         var user = await userManager.FindByEmailAsync(request.Email);
>         if (user == null)
>         {
>             return Unauthorized(new { detail = "Invalid credentials." });
>         }
> 
>         if (await userManager.IsLockedOutAsync(user))
>         {
>             return StatusCode(423, new { detail = "Account locked due to multiple failed login attempts. Try again in 15 minutes." });
>         }
> 
>         var validPassword = await userManager.CheckPasswordAsync(user, request.Password);
>         if (!validPassword)
>         {
>             await userManager.AccessFailedAsync(user);
>             return Unauthorized(new { detail = "Invalid credentials." });
>         }
> 
>         // Reset failed attempt counter tracking on successful authentication completion
>         await userManager.ResetAccessFailedCountAsync(user);
> 
>         return Ok(new
>         {
>             userId = user.Id,
>             email = user.Email,
>             firstName = user.FirstName,
>             lastName = user.LastName
>         });
>     }
> }
> ```
> *Security Best Practice Applied:* In the registration route, we implement account enumeration protection. If a malicious client tests email addresses, the app returns a neutral message rather than explicitly indicating whether the account exists.

> [!NOTE]
> **Step 5: Run Database Migration**
> 
> Execute these migration commands inside your project root to provision the core relational security schemas:
> ```bash
> dotnet ef migrations add AddIdentitySupport --project TmsApi.Infrastructure/TmsApi.Infrastructure.csproj --startup-project TmsApi.Api/TmsApi.Api.csproj
> 
> dotnet ef database update --project TmsApi.Infrastructure/TmsApi.Infrastructure.csproj --startup-project TmsApi.Api/TmsApi.Api.csproj
> ```
> *Expected Verification Result:* Your target database catalog will generate seven standard relational architecture tables (`AspNetUsers`, `AspNetRoles`, `AspNetUserClaims`, etc.) matching the core identity provider layout specifications.
