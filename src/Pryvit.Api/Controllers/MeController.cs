using Microsoft.AspNetCore.Mvc;

namespace Pryvit.Api.Controllers;

// No [Authorize] needed: the fallback policy in Program.cs protects it.
[ApiController]
[Route("me")]
public class MeController : ControllerBase
{
    [HttpGet]
    public IActionResult Get() => Ok(new
    {
        Name = User.FindFirst("name")?.Value,
        ObjectId = User.FindFirst("oid")?.Value,
    });
}
