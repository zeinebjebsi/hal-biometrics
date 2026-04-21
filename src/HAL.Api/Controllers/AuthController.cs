using System.Security.Claims;
using System.Web.Http;
using HAL.Api.Infrastructure;
using HAL.Api.Models;

namespace HAL.Api.Controllers
{
    /// <summary>
    /// Authentication endpoints — no [Authorize] required.
    /// </summary>
    [RoutePrefix("api/auth")]
    public class AuthController : ApiController
    {
        // POST api/auth/login
        [HttpPost, Route("login"), AllowAnonymous]
        public IHttpActionResult Login([FromBody] LoginRequest request)
        {
            if (request == null ||
                string.IsNullOrWhiteSpace(request.Username) ||
                string.IsNullOrWhiteSpace(request.Password))
            {
                return Ok(ApiResponse<LoginResponse>.Error("Username and password are required."));
            }

            if (!AdminUsers.Validate(request.Username, request.Password))
            {
                return Ok(ApiResponse<LoginResponse>.Error("Invalid credentials.", "INVALID_CREDENTIALS"));
            }

            var (token, expiresAt) = JwtHelper.GenerateToken(request.Username);

            return Ok(ApiResponse<LoginResponse>.Ok(new LoginResponse
            {
                Token     = token,
                Username  = request.Username,
                ExpiresAt = expiresAt
            }, "Login successful."));
        }

        // POST api/auth/logout
        [HttpPost, Route("logout"), AllowAnonymous]
        public IHttpActionResult Logout()
        {
            // Token-based auth is stateless — actual logout is handled client-side by
            // removing the token from localStorage. This endpoint is provided for
            // completeness and to allow future server-side token revocation.
            return Ok(ApiResponse.Ok("Logged out successfully."));
        }

        // GET api/auth/me
        [HttpGet, Route("me"), Authorize]
        public IHttpActionResult Me()
        {
            var identity = User?.Identity as ClaimsIdentity;
            var username = identity?.FindFirst(System.Security.Claims.ClaimTypes.Name)?.Value
                        ?? User?.Identity?.Name
                        ?? "unknown";

            return Ok(ApiResponse<object>.Ok(new { username }));
        }
    }
}
