### Exercise 4: Refresh Token Rotation & Theft Detection

> [!NOTE]
> **Step 1: Create RefreshToken Entity & Run Database Migrations**
> Create the entity file at `TmsApi.Domain.Entities/RefreshToken.cs`:
> ```csharp
> namespace TmsApi.Domain.Entities;
> 
> public class RefreshToken
> {
>     public int Id { get; set; }
>     public string Token { get; set; } = string.Empty;
>     public string UserId { get; set; } = string.Empty;
>     public DateTime ExpiresAt { get; set; }
>     public bool IsUsed { get; set; }
>     public bool IsRevoked { get; set; }
> }
> 
> ```
> 
> 
> Next, add the `DbSet` to `TmsDbContext.cs`:
> ```csharp
> public DbSet<RefreshToken> RefreshTokens { get; set; }
> 
> ```
> 
> 
> Execute the Entity Framework migration commands in your terminal:
> ```bash
> dotnet ef migrations add AddRefreshTokens --project TmsApi.Infrastructure/TmsApi.Infrastructure.csproj --startup-project TmsApi.Api/TmsApi.Api.csproj
> 
> dotnet ef database update --project TmsApi.Infrastructure/TmsApi.Infrastructure.csproj --startup-project TmsApi.Api/TmsApi.Api.csproj
> 
> ```
> 
> 

> [!NOTE]
> **Step 2: Update AuthController with Token Generation & Rotation**
> Open `Controllers/AuthController.cs` in your Web API project. Update it to inject `TmsDbContext` and `TokenService`, and add the `POST /api/auth/refresh` endpoint with theft detection logic:
> ```csharp
> namespace TmsApi.Api.Controllers;
> 
> [ApiController]
> [Route("api/[controller]")]
> public class AuthController : ControllerBase
> {
>     private readonly UserManager<TmsUser> _userManager;
>     private readonly RoleManager<IdentityRole> _roleManager;
>     private readonly TmsDbContext _context;
>     private readonly TokenService _tokenService;
> 
>     public AuthController(
>         UserManager<TmsUser> userManager,
>         RoleManager<IdentityRole> roleManager,
>         TmsDbContext context,
>         TokenService tokenService)
>     {
>         _userManager = userManager;
>         _roleManager = roleManager;
>         _context = context;
>         _tokenService = tokenService;
>     }
> 
>     [HttpPost("login")]
>     public async Task<IActionResult> Login([FromBody] LoginRequest request)
>     {
>         var user = await _userManager.FindByEmailAsync(request.Email);
>         if (user == null) return Unauthorized(new { detail = "Invalid credentials." });
> 
>         if (await _userManager.IsLockedOutAsync(user))
>         {
>             return StatusCode(423, new { detail = "Account locked due to multiple failed login attempts." });
>         }
> 
>         var validPassword = await _userManager.CheckPasswordAsync(user, request.Password);
>         if (!validPassword)
>         {
>             await _userManager.AccessFailedAsync(user);
>             return Unauthorized(new { detail = "Invalid credentials." });
>         }
> 
>         await _userManager.ResetAccessFailedCountAsync(user);
>         var roles = await _userManager.GetRolesAsync(user);
>         var accessToken = _tokenService.GenerateJwt(user, roles);
> 
>         // Issue initial Refresh Token
>         var refreshToken = new RefreshToken
>         {
>             Token = Guid.NewGuid().ToString("N"),
>             UserId = user.Id,
>             ExpiresAt = DateTime.UtcNow.AddDays(7),
>             IsUsed = false,
>             IsRevoked = false
>         };
> 
>         _context.RefreshTokens.Add(refreshToken);
>         await _context.SaveChangesAsync();
> 
>         return Ok(new
>         {
>             accessToken,
>             refreshToken = refreshToken.Token
>         });
>     }
> 
>     public record RefreshRequest(string RefreshToken);
> 
>     [HttpPost("refresh")]
>     public async Task<IActionResult> Refresh([FromBody] RefreshRequest request)
>     {
>         var storedToken = await _context.RefreshTokens
>             .FirstOrDefaultAsync(rt => rt.Token == request.RefreshToken);
> 
>         if (storedToken == null)
>         {
>             return Unauthorized(new { detail = "Invalid refresh token." });
>         }
> 
>         // Theft Detection: If an ALREADY-USED token is submitted, revoke ALL tokens for this user!
>         if (storedToken.IsUsed)
>         {
>             var userTokens = await _context.RefreshTokens
>                 .Where(rt => rt.UserId == storedToken.UserId)
>                 .ToListAsync();
> 
>             foreach (var t in userTokens)
>             {
>                 t.IsRevoked = true;
>             }
> 
>             await _context.SaveChangesAsync();
>             return Unauthorized(new { detail = "Token theft detected. All user sessions revoked." });
>         }
> 
>         if (storedToken.IsRevoked || storedToken.ExpiresAt < DateTime.UtcNow)
>         {
>             return Unauthorized(new { detail = "Refresh token expired or revoked." });
>         }
> 
>         // Mark current token as used
>         storedToken.IsUsed = true;
> 
>         // Issue brand-new Refresh Token pair
>         var newRefreshToken = new RefreshToken
>         {
>             Token = Guid.NewGuid().ToString("N"),
>             UserId = storedToken.UserId,
>             ExpiresAt = DateTime.UtcNow.AddDays(7),
>             IsUsed = false,
>             IsRevoked = false
>         };
> 
>         _context.RefreshTokens.Add(newRefreshToken);
>         await _context.SaveChangesAsync();
> 
>         var user = await _userManager.FindByIdAsync(storedToken.UserId);
>         var roles = await _userManager.GetRolesAsync(user!);
>         var newAccessToken = _tokenService.GenerateJwt(user!, roles);
> 
>         return Ok(new
>         {
>             accessToken = newAccessToken,
>             refreshToken = newRefreshToken.Token
>         });
>     }
> }
> 
> ```
> 
> 

> [!NOTE]
> **Client Integration & Verification Checklist**
> *Client Integration Note (Token Migration from M10):* Unlike M10’s cookie-only transport where the browser implicitly received `Set-Cookie`, `POST /api/auth/login` and `POST /api/auth/refresh` now return `{ accessToken, refreshToken }` explicitly in the JSON response payload. In Session 3 (Exercise 6), we update Angular’s `AuthService` to hold `accessToken` in memory and configure `jwtInterceptor` to attach it as `Authorization: Bearer <token>` to outgoing API requests.
> **Verification Checkpoint (Session 2):**
> 1. **Login & Claims Inspection:** Send `POST /api/auth/login`. Confirm the response returns both `accessToken` and `refreshToken`. Copy `accessToken` to [jwt.ms](https://jwt.ms) and verify the claims: `sub`, `email`, `role`, and `exp` (15 min).
> 2. **Refresh Token Rotation Check:** Send `POST /api/auth/refresh` with `refreshToken`. Confirm a *new* `accessToken` and *new* `refreshToken` are returned.
> 3. **Theft Revocation Test:** Resend the old (now used) refresh token to `POST /api/auth/refresh`. Confirm you receive a `401 Unauthorized` response (“Token theft detected. All user sessions revoked.”), and verify in your database that all `RefreshTokens` for that user have `IsRevoked = 