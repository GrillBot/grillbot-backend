using GrillBot.Contracts.UserManagement.Responses;
using GrillBot.Services.Common.Infrastructure.Api.OpenApi.Attributes;
using Microsoft.AspNetCore.Mvc;
using UserManagementService.Actions.Birthday;
using ControllerBase = GrillBot.Core.Infrastructure.Actions.ControllerBase;

namespace UserManagementService.Controllers;

[Route("api/birthday")]
public class BirthdayController(IServiceProvider serviceProvider) : ControllerBase(serviceProvider)
{
    [HttpGet("today")]
    [SwaggerRequireAuthorization]
    [ProducesResponseType<List<TodayBirthdayUser>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public Task<IActionResult> GetTodayBirthdaysAsync()
        => ProcessAsync<GetTodayBirthdaysAction>();
}
