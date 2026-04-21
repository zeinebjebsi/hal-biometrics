using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Http;
using System.Web.Http.Filters;

namespace HAL.Api.Infrastructure
{
    /// <summary>
    /// Web API authentication filter that validates the Bearer JWT token on every request.
    /// Registers globally in Startup.cs so all controllers can use [Authorize].
    /// </summary>
    public class JwtAuthenticationFilter : IAuthenticationFilter
    {
        public bool AllowMultiple => false;

        public Task AuthenticateAsync(HttpAuthenticationContext context, CancellationToken cancellationToken)
        {
            var token = ExtractBearerToken(context.Request.Headers.Authorization);
            if (token != null)
            {
                var principal = JwtHelper.ValidateToken(token);
                if (principal != null)
                {
                    context.Principal = principal;
                    Thread.CurrentPrincipal = principal;
                    if (System.Web.HttpContext.Current != null)
                        System.Web.HttpContext.Current.User = principal;
                }
            }
            return Task.FromResult(0);
        }

        public Task ChallengeAsync(HttpAuthenticationChallengeContext context, CancellationToken cancellationToken)
        {
            // Add WWW-Authenticate header on 401 responses
            var result = context.Result;
            context.Result = new AddChallengeOnUnauthorizedResult(result, context.Request);
            return Task.FromResult(0);
        }

        private static string ExtractBearerToken(AuthenticationHeaderValue header)
        {
            if (header == null || !string.Equals(header.Scheme, "Bearer", System.StringComparison.OrdinalIgnoreCase))
                return null;
            return header.Parameter;
        }

        // ─────────────────────────────────────────────────────────────────────────
        private sealed class AddChallengeOnUnauthorizedResult : IHttpActionResult
        {
            private readonly IHttpActionResult _inner;
            private readonly HttpRequestMessage _request;

            public AddChallengeOnUnauthorizedResult(IHttpActionResult inner, HttpRequestMessage request)
            {
                _inner = inner;
                _request = request;
            }

            public async Task<HttpResponseMessage> ExecuteAsync(CancellationToken cancellationToken)
            {
                var response = await _inner.ExecuteAsync(cancellationToken);
                if (response.StatusCode == HttpStatusCode.Unauthorized)
                {
                    response.Headers.WwwAuthenticate.Add(
                        new AuthenticationHeaderValue("Bearer", "realm=\"HAL API\""));
                }
                return response;
            }
        }
    }
}
