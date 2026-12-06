using GrillBot.Services.Common.Infrastructure.Api.OpenApi.Attributes;
using Microsoft.AspNetCore.Mvc;
using UserManagementService.Actions;
using GrillBot.Contracts.UserManagement.Responses;
using ControllerBase = GrillBot.Core.Infrastructure.Actions.ControllerBase;

namespace UserManagementService.Controllers;

[Route("api/user")]
public class UserController(IServiceProvider serviceProvider) : ControllerBase(serviceProvider)
{
    [HttpGet("{userId}")]
    [SwaggerRequireAuthorization]
    [ProducesResponseType<UserInfo>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IActionResult> GetUserInfoAsync(ulong userId)
        => ProcessAsync<GetUserInfoAction>(userId);
}
