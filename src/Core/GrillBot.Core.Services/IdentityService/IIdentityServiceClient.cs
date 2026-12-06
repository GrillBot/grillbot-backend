using GrillBot.Core.Services.Common;
using GrillBot.Core.Services.Common.Attributes;

namespace GrillBot.Core.Services.IdentityService;

/// <summary>
/// Health and diagnostics of IdentityService, the same as every other service exposes. Tokens are issued through <see cref="IIdentityTokenClient"/>.
/// </summary>
[Service("IdentityService")]
public interface IIdentityServiceClient : IServiceClient;
