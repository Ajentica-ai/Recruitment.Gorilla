using System.IdentityModel.Tokens.Jwt;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace Recruitment.Gorilla.API.Hubs;

/// <summary>
/// Carries upload progress to the person uploading. It has no methods on purpose: a client used to join a batch by its id,
/// which let any signed-in user watch someone else's upload (#274).
/// </summary>
[Authorize]
public class CVUploadHub : Hub;

/// <summary>
/// Which user a hub connection belongs to. The default reads NameIdentifier, which our tokens do not carry
/// (<c>MapInboundClaims = false</c>), so every connection was nobody's.
/// </summary>
public class SubjectUserIdProvider : IUserIdProvider
{
    public string? GetUserId(HubConnectionContext connection) =>
        connection.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
}
